using Game.Context;
// 出荷マスタで発射台を UI から建造・発射し、上昇中（Launching）の間ずっと出力口の計算データが0で、上昇し終えて待機に戻ったときに1便ぶん（20個）が入ることを確かめる（ADR 0111）
// On the shipped master, build and launch the pad from the UI and confirm the outputs hold no compute data throughout the ascent (Launching), and one launch's worth (20) lands when the ascent ends and the pad returns to idle (ADR 0111)
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.Map.MapObject;
using Client.Game.InGame.UI.UIState;
using Client.Playtest;
using Client.Playtest.Core;
using Client.Playtest.Input;
using Client.Playtest.Operations;
using Client.Playtest.Operations.Ui;
using Core.Master;
using Core.Update;
using Cysharp.Threading.Tasks;
using Game.Block.Blocks.PowerGenerator;
using Game.Block.Blocks.RocketLaunchPad;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Block.Interface.State;
using Game.EnergySystem;
using Game.Fluid;
using Game.Research;
using Mooresmaster.Model.BlocksModule;
using Server.Protocol.PacketResponse.Util.ElectricWire.Connection;
using UnityEngine;
using UnityEngine.InputSystem;

var rocketResearch = Guid.Parse("01a167cf-af9d-7f31-817c-3069b4f6e499"); // ロケット技術（P2 の research.json）
var padPos = new Vector3Int(0, 32, 0);
return PlaytestRunner.Run("tier9-4d-rocket-arrival-after-ascent", new PlaytestRunOptions { Record = true }, async p =>
{
    await p.SetupFlatGround();
    await p.SkipOpeningSkitIfPlaying();
    await p.Until(() => p.CurrentUiState == UIStateEnum.GameScreen && Camera.main != null, 15f, "GameScreen とメインカメラに戻った");
    // 地形が台の手前に湧いて照準と画面を塞ぐので、地形の表示と生成を止める（tier9-4 と同じ）
    // Terrain spawns in front of the pad and blocks aim and view, so stop its display and spawning (same as tier9-4)
    UnityEngine.Object.FindFirstObjectByType<MapObjectGameObjectDatastore>().SetActive(false);
    await PlaytestUiOps.PrepareBackgroundInputAndWaitEnabled(p);
    p.WarpPlayer(new Vector3(5f, 32.5f, -14f));
    await p.RunOnServer("ロケット技術を前提ごと完了扱いにする", () => ServerContext.GetService<IResearchDataStore>().LoadResearchData(new ResearchSaveJsonObject { CompletedResearchGuids = WithPrerequisites(new[] { rocketResearch }).Select(g => g.ToString()).ToList() }));
    await p.WaitForResearch(new[] { rocketResearch }, Array.Empty<Guid>(), 15f, "ロケット技術が完了扱いになった");

    // 発射台と発電機を置き、広範囲電柱で給電する（tier9-4 と同じ配置）
    // Place the pad and a generator and power the pad through a wide-range pole (same layout as tier9-4)
    p.Note("発射台と発電機を置いて配線し、1便ぶんの資材と ICチップLv1 を積む");
    var pad = await p.PlaceBlockDirect("ロケット発射台", padPos, BlockDirection.North);
    var generator = await p.PlaceBlockDirect("ガソリンエンジン発電機", new Vector3Int(-20, 32, -20), BlockDirection.North);
    var pole = (await p.PlaceBlockDirect("広範囲電柱", new Vector3Int(-3, 32, -3), BlockDirection.North)).GetComponent<IElectricWireConnector>();
    var processor = pad.GetComponent<RocketLaunchPadProcessorComponent>();
    var param = (RocketLaunchPadBlockParam)pad.BlockMasterElement.BlockParam;
    var free = new ConnectionLineRecord(Guid.Parse("872372d5-2998-4fb7-826c-593ceeafcfb2"), Array.Empty<ConnectToolMaterialCost>());
    var wired = new List<bool>();
    await p.RunOnServer("発電機 → 電柱 → 発射台を配線する", () =>
    {
        wired.Add(ElectricWireSystemUtil.TryConnectBothSides(generator.GetComponent<IElectricWireConnector>(), pole, free));
        wired.Add(ElectricWireSystemUtil.TryConnectBothSides(pole, pad.GetComponent<IElectricWireConnector>(), free));
    });
    p.Assert(wired.Count == 2 && wired.All(w => w), "発電機 → 電柱 → 発射台を配線した");
    await Refuel();

    // 一覧から ICチップLv1 を選び、1便ぶんを積んで建造の合図待ちにする
    // Pick IC chip Lv1 from the list and load one launch to wait for the build command
    var payloadId = PlaytestItemOps.ResolveItemId("ICチップLv1");
    var countPerLaunch = param.LaunchPayloads.Single(payload => payload.PayloadItemGuid == MasterHolder.ItemMaster.GetItemMaster(payloadId).ItemGuid).CountPerLaunch;
    var padObject = await p.WaitBlockGameObject(padPos);
    await p.Until(() => !padObject.IsPlayingPlaceAnimation, 30f, "発射台の設置演出が終わった");
    await OpenPad();
    await p.UntilUiElement($"rocket-launch-pad-cargo-row-{payloadId.AsPrimitive()}", 10f);
    await p.ClickUi($"rocket-launch-pad-cargo-row-{payloadId.AsPrimitive()}");
    await p.Until(() => ReadState().SelectedCargoItemId == payloadId, 10f, "サーバーが ICチップLv1 を選んだ状態になった");
    await p.RunOnServer("1便ぶんの資材（マスタの launchMaterials）と ICチップLv1 を積む", () =>
    {
        var inventory = pad.GetComponent<IOpenableBlockInventoryComponent>();
        foreach (var material in param.LaunchMaterials) inventory.InsertItem(MasterHolder.ItemMaster.GetItemId(material.ItemGuid), material.Count);
        inventory.InsertItem(payloadId, countPerLaunch);
    });
    await p.Until(() => Phase() == RocketLaunchPadPhase.AwaitingBuildCommand, 10f, "建造の合図待ちになった");
    var computeDataId = PlaytestItemOps.ResolveItemId("計算データ");
    var expected = (await p.ReadArrivalOutputs(payloadId, countPerLaunch)).Where(s => s.Id == computeDataId).Sum(s => s.Count);
    p.Assert(expected == 20, $"ICチップLv1 1便の到着成果は計算データ20個（{expected} 個）");

    // 建造ボタンを押し、建造は実時間で待つ
    // Press build and await the build in real time
    p.Note($"建造ボタンを押し、建造 {param.BuildSeconds} 秒を早送りせずに待つ");
    await p.UntilUiElement("rocket-launch-pad-build", 10f);
    await p.ClickUi("rocket-launch-pad-build");
    await p.Until(() => Phase() == RocketLaunchPadPhase.Building, 5f, "建造が始まった");
    await WaitPhaseRefueling(RocketLaunchPadPhase.AwaitingLaunchCommand, param.BuildSeconds + 60f, "建造が実時間で終わり発射の合図待ちになった");
    await p.UntilUiElement("rocket-launch-pad-launch", 10f);

    // 発射ボタンを押し、Launching に入った最初の tick 末尾で出力口を読む（パネルは開いたまま撮る）
    // Press launch and read the outputs at the end of the first Launching tick (shoot with the panel still open)
    p.Note($"発射ボタンを押し、上昇 {param.LaunchSeconds} 秒の間の出力口の計算データを数え続ける");
    await p.ClickUi("rocket-launch-pad-launch");
    var samples = new List<(RocketLaunchPadPhase Phase, float Progress, int Count, ulong Tick)>();
    var deadline = Time.realtimeSinceStartup + param.LaunchSeconds + 30f;
    while (Time.realtimeSinceStartup < deadline && (samples.Count == 0 || samples[^1].Phase != RocketLaunchPadPhase.Launching)) { samples.Add(await Snapshot()); await UniTask.Yield(); }
    await p.Until(() => samples[^1].Phase == RocketLaunchPadPhase.Launching, 0f, "上昇が始まった");
    var first = samples[^1];
    var launchStartRealtime = Time.realtimeSinceStartup;
    p.Assert(first.Count == 0 && first.Progress < 0.1f, $"Launching に入った直後の出力口の計算データは0（進捗 {first.Progress:F3}・{first.Count} 個・tick {first.Tick}）");
    await p.Screenshot("01-launch-start-output-empty");

    // パネルを閉じて台を見上げ、上昇し終えるまで tick 末尾の値を取り続ける
    // Close the panel, look up at the pad, and keep sampling at tick ends until the ascent ends
    await p.ClickUi("block-inventory-close");
    await p.WaitUiState(UIStateEnum.GameScreen, 10f);
    p.WarpPlayer(new Vector3(5f, 32.5f, -22f));
    for (var frame = 0; frame < 40; frame++) { SemanticInput.MouseDragBy(new Vector2(0f, 4f)); await UniTask.Yield(); }
    for (var midShot = false; Time.realtimeSinceStartup < deadline && samples[^1].Phase == RocketLaunchPadPhase.Launching;)
    {
        await UniTask.Delay(200);
        samples.Add(await Snapshot());
        if (midShot || samples[^1].Phase != RocketLaunchPadPhase.Launching || samples[^1].Progress < 0.5f) continue;
        midShot = true;
        p.Note($"上昇の半ば: 進捗 {samples[^1].Progress:F3}・出力口の計算データ {samples[^1].Count} 個");
        await p.Screenshot("02-mid-ascent");
    }
    var ascentRealSeconds = Time.realtimeSinceStartup - launchStartRealtime;

    // 上昇中の全標本で0、最後の上昇中標本は上昇の終盤、上昇の次の標本で待機に戻り20個が入っている
    // Every ascent sample holds 0, the last one is near the end of the ascent, and the next sample is idle with 20
    var launching = samples.Where(s => s.Phase == RocketLaunchPadPhase.Launching).ToList();
    var mid = launching.OrderBy(s => Mathf.Abs(s.Progress - 0.5f)).First();
    var last = launching[^1];
    var after = samples[^1];
    p.Assert(20 <= launching.Count, $"上昇中の標本を十分に取った（{launching.Count} 個・tick {first.Tick}〜{last.Tick}）");
    p.Assert(mid.Count == 0 && 0.4f <= mid.Progress && mid.Progress <= 0.6f, $"上昇の半ばも出力口の計算データは0（進捗 {mid.Progress:F3}・{mid.Count} 個・tick {mid.Tick}）");
    p.Assert(launching.Max(s => s.Count) == 0, $"上昇中の全標本で出力口の計算データは0（最大 {launching.Max(s => s.Count)} 個）");
    p.Assert(0.9f <= last.Progress && last.Count == 0, $"最後の上昇中標本は終盤で0のまま（進捗 {last.Progress:F3}・{last.Count} 個・tick {last.Tick}）");
    p.Assert(after.Phase == RocketLaunchPadPhase.Idle && after.Count == expected, $"上昇し終えた次の標本で待機に戻り計算データ {expected} 個が入った（段階 {after.Phase}・{after.Count} 個・tick {after.Tick}・上昇の実時間 {ascentRealSeconds:F1} 秒）");
    p.Note($"判定: 上昇中 {launching.Count} 標本の最大 {launching.Max(s => s.Count)} 個 → 待機で {after.Count} 個（上昇 {last.Tick - first.Tick + 1} tick 以上・実時間 {ascentRealSeconds:F1} 秒）");

    // 台を開き、出力口に入った計算データを撮る
    // Open the pad and capture the compute data in the output slots
    await OpenPad();
    await p.UntilUiElement("rocket-launch-pad-output-slots", 10f);
    await p.Screenshot("03-arrived-output");

    #region Internal

    IEnumerable<Guid> WithPrerequisites(IEnumerable<Guid> targets)
    {
        var (done, pending) = (new HashSet<Guid>(), new Stack<Guid>(targets));
        while (pending.TryPop(out var guid))
            if (done.Add(guid)) foreach (var prev in MasterHolder.ResearchMaster.GetResearch(guid).PrevResearchNodeGuids) pending.Push(prev);
        return done;
    }

    // 本番の状態配信と同じ観測口で状態を読む（tier9-4 と同じ）
    // Read the state through the production state contract (same as tier9-4)
    RocketLaunchPadStateDetail ReadState() => MessagePack.MessagePackSerializer.Deserialize<RocketLaunchPadStateDetail>(processor.GetBlockStateDetails().Single(d => d.Key == RocketLaunchPadStateDetail.BlockStateDetailKey).Value);
    RocketLaunchPadPhase Phase() => ReadState().Phase;

    // 段階・進捗・出力口の計算データ・tick を同じ tick 末尾でまとめて読み、段階と個数が tick をまたがないようにする
    // Read phase, progress, output compute data and tick together at one tick end so phase and count never straddle ticks
    async UniTask<(RocketLaunchPadPhase, float, int, ulong)> Snapshot()
    {
        (RocketLaunchPadPhase, float, int, ulong) snapshot = default;
        await PlaytestServerThreadAction.RunAsync(p.CancellationToken, "発射台の段階と出力口を読む", () =>
        {
            var state = ReadState();
            snapshot = (state.Phase, state.Progress, pad.GetComponent<IOpenableBlockInventoryComponent>().InventoryItems.Where(s => s.Id == computeDataId).Sum(s => s.Count), GameUpdater.CurrentTick);
        });
        return snapshot;
    }

    async UniTask Refuel() => await p.RunOnServer("発電機を満タンまで給油する", () => generator.GetComponent<VanillaElectricGeneratorComponent>().AddLiquid(new FluidStack(100000, MasterHolder.FluidMaster.GetFluidId(new Guid("019eded2-7454-76da-8943-84c4e7a59179"))), default));

    async UniTask WaitPhaseRefueling(RocketLaunchPadPhase phase, float timeoutSeconds, string label)
    {
        var limit = Time.realtimeSinceStartup + timeoutSeconds;
        for (var second = 0; Phase() != phase && Time.realtimeSinceStartup < limit; second++)
        {
            if (second % 10 == 0) await Refuel();
            await UniTask.Delay(1000);
        }
        await p.Until(() => Phase() == phase, 0f, label);
    }

    async UniTask OpenPad()
    {
        // 台の南面の1m手前に着地し、Alt のカーソル照準で南面を狙って開く（tier9-4 と同じ）
        // Land 1 m south of the pad's south face and open it by aiming at the face with the Alt cursor (same as tier9-4)
        p.WarpPlayer(new Vector3(padPos.x + 5f, 32.5f, padPos.z - 1f));
        await p.Until(() => Mathf.Abs(p.PlayerPosition.y - 32f) < 0.05f, 5f, "地面(y=32.0)に着地した");
        SemanticInput.KeyDown(Key.LeftAlt);
        await p.AimAt(new Vector3(padPos.x + 5f, 33f, padPos.z));
        await p.PressInteract();
        await p.WaitUiState(UIStateEnum.SubInventory, 10f);
        SemanticInput.KeyUp(Key.LeftAlt);
        await p.UntilUiElement("block-inventory-close", 10f);
    }

    #endregion
});
