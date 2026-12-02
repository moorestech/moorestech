using System.Collections.Generic;
using System.Threading;
using Client.Common;
using Client.Game.Common;
using Client.Game.InGame.BlockSystem.PlaceSystem.Blueprint;
using Client.Game.InGame.Context;
using Client.Game.InGame.Environment.Terrain;
using Client.Game.InGame.GraphicsQuality.Appliers;
using Client.Game.InGame.Construction;
using Client.Game.InGame.Hotbar;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.MachineUpgrade;
using Client.Game.InGame.Map.Outcrop;
using Client.Game.InGame.Map.MapObject;
using Client.Game.InGame.Player;
using Client.Game.InGame.Presenter.Player;
using Client.Game.InGame.UI.Challenge;
using Client.Network.API;
using Core.Master;
using Cysharp.Threading.Tasks;
using Game.Context;
using VContainer;

namespace Client.Starter.Initialization
{
    public class MainGameInitializationFinalizer
    {
        private readonly ServerConnectionResult _serverResult;
        private readonly string _localMasterDirectory;
        private readonly bool _collectsPlaytestRecords;

        public MainGameInitializationFinalizer(ServerConnectionResult serverResult, string localMasterDirectory, bool collectsPlaytestRecords)
        {
            _serverResult = serverResult;
            _localMasterDirectory = localMasterDirectory;
            _collectsPlaytestRecords = collectsPlaytestRecords;
        }

        // 出展モードの言語ゲートは人の応答を上限なく待つため、Play終了・アプリ終了のキャンセルを最後まで渡す
        // Event mode's language gate waits for a human answer without a bound, so the play-exit / quit cancellation is threaded all the way down
        public async UniTask RunAsync(CancellationToken exitToken)
        {
            await FinalizeAsync(exitToken);
            GameInitializedEvent.FireGameInitialized();
        }

        private async UniTask FinalizeAsync(CancellationToken exitToken)
        {
            var starter = UnityEngine.Object.FindFirstObjectByType<MainGameStarter>();

            // DI 前に土台を 1 本立て、その上の言語ゲートの画面を受け取る。言語ゲートも DI もこの土台を使う
            // Build one foundation before DI and take the language-gate screen on it; both the gate and DI use this foundation
            var gameUiLanguageGateScreen = starter.PrepareUiBeforeDi();

            // 出展モードは言語が決まるまで開始を止める。スキットとチュートリアルが英語で走り出す前に挟む
            // Event mode holds the start until a language is chosen, ahead of skits and tutorials starting in English
            // プレイテストの同意と前回異常終了の確認はタイトルで済んでいる（ADR 0065）
            // The playtest consent and the previous-crash confirmation were settled at the title (ADR 0065)
            await EventMode.EventModeStartGate.WaitForLanguageSelectionAsync(gameUiLanguageGateScreen, exitToken);

            var resolver = starter.StartGame(_serverResult.HandshakeResponse, _serverResult.SaveGenerationWaiter, _collectsPlaytestRecords);
            new ClientDIContext(new DIContainer(resolver));

            // ホットバー初期割当はhandshakeへ同梱済み。メインインベントリと同様イベント購読開始前に適用する
            // The initial hotbar assignments ride along with the handshake; applied before event dispatch starts, same as the main inventory
            resolver.Resolve<ClientHotbarDatastore>().ApplyAssignments(_serverResult.HandshakeResponse.HotbarAssignments);

            // 残り設置数もhandshake同梱。イベント購読開始前に適用する。生intからtyped BlockIdへの変換はここ(ワイヤ境界)で行う
            // Remaining placements ride along with the handshake too; applied before event dispatch starts. Raw int → typed BlockId conversion happens here, at the wire boundary
            var remainingPlacementCounts = new Dictionary<BlockId, int>();
            foreach (var count in _serverResult.HandshakeResponse.RemainingPlacementCounts)
            {
                remainingPlacementCounts[new BlockId(count.WalletBlockId)] = count.RemainingCount;
            }
            resolver.Resolve<ClientRemainingPlacementCountDatastore>().ApplyAll(remainingPlacementCounts);

            // 機械の強化系（スロット上限・製作上限）もhandshake同梱。イベント購読開始前に適用する
            // The machine-upgrade state (slot limit, craft cap) rides along with the handshake; applied before event dispatch starts
            resolver.Resolve<IClientModuleSlotStackLimitMutation>().Apply(_serverResult.HandshakeResponse.ModuleSlotStackLevel);
            var craftCapDatastore = resolver.Resolve<IClientLevelInheritanceCraftCapMutation>();
            foreach (var craftCap in _serverResult.HandshakeResponse.LevelInheritanceCraftCaps) craftCapDatastore.Apply(craftCap.FamilyBaseItemGuid, craftCap.Level);

            // BP割当の解決元をログイン時に1度満たす。ビルドメニュー入場までBP枠が未解決に見えるのを防ぐ
            // Fill the blueprint assignments' resolution source once at login so blueprint slots are not unresolved until the build menu is opened
            await resolver.Resolve<ClientBlueprintLibrary>().Refresh(default);

            // 生産計画の初期一覧に続けて、バッファされた放送を適用する
            // Apply buffered broadcasts after loading the initial production plan list
            await resolver.Resolve<ClientProductionPlanStore>().EnsureComplete(exitToken);

            // イベント適用開始を地形構築より前へ戻し、未生成個体宛イベントが捨てられる窓を地形構築時間分広げない（ADR#15）
            // Start event application before terrain build so the drop window for not-yet-spawned targets never widens by build time (ADR#15)
            (_serverResult.VanillaApi.Event as VanillaApiEvent)?.InitializeDispatch();

            // 露頭を含むワールドオブジェクトの生成前にTerrainを構築する
            // Build Terrain before instantiating world objects including outcrops
            var builtTerrain = await TerrainRuntimeBuilder.BuildAsync(_serverResult.HandshakeResponse.MapLayout, starter.EnvironmentRoot.transform, _localMasterDirectory);

            // 地形と海が揃ったので画質設定を当て始める
            // Terrain and ocean exist now, so start applying graphics quality
            new EnvironmentQualityApplier(builtTerrain.Terrains, starter.EnvironmentRoot.transform).Initialize();

            // 露頭生成はTerrain完成後に明示開始する。完了待ちは下の待機境界が一括で担う（ADR#15）
            // Outcrop instantiation starts explicitly after the terrain is ready; the wait boundary below waits for it with the rest (ADR#15)
            resolver.Resolve<OutcropGameObjectDatastore>().StartOutcropInstantiation(builtTerrain);

            await InitialEventApplyWaiter.WaitAllAsync(resolver.Resolve<IReadOnlyList<IInitialEventApplyWaitTarget>>());

            // 近傍完了後に後着生成を明示開始する
            // Explicitly start background instantiation after the near field settles
            resolver.Resolve<MapObjectGameObjectDatastore>().StartBackgroundInstantiation();

            // ピンが探す対象は近傍分だけ揃っている。遠方分の後着完了はピン側がdatastoreの完了通知を購読して待つ
            // Only the near-field share of a pin's targets exists here; the pin itself subscribes to the datastore's completion for the rest
            resolver.Resolve<ChallengeManager>().ApplyInitialTutorials();

            // 車両の生成まで終えてから自機を保存座標へ置く。乗車セーブの復帰先が未生成だと支えが無く落下する（ADR#16）
            // Place the player only after the train cars exist, since a riding save would otherwise land on nothing and fall (ADR#16)
            resolver.Resolve<PlayerSystemContainer>().StartPlayerRuntime();
            resolver.Resolve<PlayerPositionSender>().StartSending();

            starter.RestoreLoginState(_serverResult.HandshakeResponse);
        }
    }
}
