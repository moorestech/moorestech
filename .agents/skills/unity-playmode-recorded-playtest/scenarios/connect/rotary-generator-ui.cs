using Game.Context;
using System;
using System.Globalization;
using System.Linq;
using Client.Game.InGame.Block;
using Client.Game.InGame.Context;
using Client.Game.InGame.Control;
using Client.Game.InGame.GearNetwork;
using Client.Game.InGame.Interact.Selection;
using Client.Game.InGame.UI.UIState;
using Client.Localization;
using Client.Playtest;
using Client.Playtest.Input;
using Client.Playtest.Operations;
using Client.Playtest.UiElements;
using Client.Common;
using Core.Master;
using Core.Update;
using Cysharp.Threading.Tasks;
using Game.Block.Blocks.Gear;
using Game.Block.Blocks.GearToElectric;
using Game.Block.Interface;
using Game.Block.Interface.Extension;
using Game.EnergySystem;
using Game.Fluid;
using Game.Gear.Common;
using MessagePack;
using UniRx;
using UnityEngine;
using UnityEngine.InputSystem;
using VContainer;
var options = new PlaytestRunOptions { Record = true };
return PlaytestRunner.Run("rotary-generator-ui", options, async p =>
{
    var steamPos = new Vector3Int(0, 32, 0);
    var largeFirst = new Vector3Int(3, 32, 6);
    var small = new Vector3Int(3, 33, 9);
    var largeSecond = new Vector3Int(4, 32, 8);
    var generatorPos = new Vector3Int(2, 32, 11);
    var minerPos = new Vector3Int(8, 32, 11);
    // 平地と実プレイ視点を作り、開幕の入力遮断を解除する
    // Create flat ground and the gameplay view, then clear the opening input gate
    await p.SetupDebugEnvironment(new PlaytestEnvironmentConfig());
    if (p.CurrentUiState == UIStateEnum.GameScreen) p.Note("開幕スキットは再生されず、既にゲーム画面にいる");
    else await p.SkipOpeningSkit();
    InputSystem.AddDevice<Keyboard>();
    InputSystem.AddDevice<Mouse>();
    p.Note("専用仮想キーボードとマウスで実プレイ入力を送る");
    p.WarpPlayer(new Vector3(5.5f, 34f, 10.5f));
    await p.WaitSeconds(0.5f);
    p.Note("駆動源なしの回転発電機を F キーで開き、停止表示を確認する");
    var generatorBlock = await p.PlaceBlockDirect("回転発電機", generatorPos, BlockDirection.North);
    var generatorObject = await p.WaitBlockGameObject(generatorPos);
    p.Assert(generatorBlock != null && p.GetBlock(generatorPos) != null, "発電機がサーバーに設置された");
    await OpenGenerator();
    await p.UntilUiElement("gear-to-electric-section", 15f);
    p.Assert(Localize.TrySetChosenLanguage("japanese"), "録画の表示言語を日本語に設定");
    await p.Until(() => Detail().GenerationState == GearToElectricGenerationState.Stopped, 15f, "RPM不足で停止中");
    await VerifyPanel("停止中（RPM不足）", false);
    await p.Screenshot("rotary-generator-stopped");
    await p.ClickUi("block-inventory-close");
    await p.WaitUiState(UIStateEnum.GameScreen, 10f);
    // 蒸気機関から二段の20対10歯噛合で40 RPMへ増速する
    // Increase steam-engine speed to 40 RPM through two 20-to-10 tooth meshes
    p.Note("蒸気機関と二段増速歯車を直設置し、歯車網の連結を確認する");
    await p.PlaceBlockDirect("蒸気機関", steamPos, BlockDirection.North);
    await p.WaitSeconds(0.5f);
    await p.PlaceBlockDirect("大きな鉄の歯車", largeFirst, BlockDirection.East);
    await p.WaitSeconds(0.5f);
    await p.PlaceBlockDirect("鉄の歯車", small, BlockDirection.East);
    await p.WaitSeconds(0.5f);
    await p.PlaceBlockDirect("大きな鉄の歯車", largeSecond, BlockDirection.East);
    await p.WaitSeconds(0.5f);
    foreach (var position in new[] { steamPos, largeFirst, small, largeSecond })
    {
        p.Assert(p.GetBlock(position) != null, $"駆動系ブロック設置 {position}");
        await p.WaitBlockGameObject(position);
    }
    await p.WaitForConnectedGears(p.GetBlock(steamPos), generatorBlock, 15f, "発電機の歯車網確定");
    // 蒸気はシナリオ側のループで継続補給する。途中で失敗して抜けても、スコープの破棄で補給を止める
    // Keep refilling steam from a scenario-side loop; even when a failure exits early, disposing the scope stops it
    var fluid = p.GetBlock(steamPos).GetComponent<FuelGearGeneratorFluidComponent>();
    var steamId = MasterHolder.FluidMaster.GetFluidId(Guid.Parse("e2a5d2e5-3fa5-47e2-9fc0-68c8552523f8"));
    var steamSupplyActive = true;
    using var stopSteamSupply = Disposable.Create(() => steamSupplyActive = false);
    var steamSupply = RefillSteamEveryTick();
    await p.Until(() => GeneratorRpm() >= 40f && ServerDetail().GenerationState == GearToElectricGenerationState.Idle, 90f, "40 RPM以上で需要なし待機");
    p.Assert(!fluid.IsPipeDisconnected, "蒸気補給が継続している");
    // 実際のホットバーと電線ツールのクリック操作で需要を接続する
    // Connect demand with the real hotbar and wire-tool click path
    p.Note("電気採掘機を設置し、電線ツールで発電機へ結線する");
    var minerBlock = await p.PlaceBlockDirect("電気採掘機", minerPos, BlockDirection.North);
    var minerObject = await p.WaitBlockGameObject(minerPos);
    p.Assert(minerBlock != null, "電気採掘機がサーバーに設置された");
    var generatorWire = generatorBlock.GetComponent<IElectricWireConnector>();
    var minerWire = minerBlock.GetComponent<IElectricWireConnector>();
    p.Assert(!generatorWire.ContainsWireConnection(minerBlock.BlockInstanceId), "結線前は電線がない");
    await p.Hotbar.UnlockConnectTool("電線");
    await p.GiveItem("銅のワイヤー", 64);
    await p.Hotbar.AssignHotbar(0, "電線");
    // UITK の通常画面はカーソルがロックされ UI を押せないので、左 Alt で解いて枠を押す（前例 uitk-hotbar-and-bp-modal）
    // The UITK game screen locks the cursor so UI cannot be clicked; free it with left Alt and click the slot (precedent uitk-hotbar-and-bp-modal)
    SemanticInput.KeyDown(Key.LeftAlt); await UniTask.DelayFrame(3);
    await p.ClickUi("hotbar-slot-0");
    await p.WaitUiState(UIStateEnum.PlaceBlock, 10f);
    SemanticInput.KeyUp(Key.LeftAlt); await UniTask.DelayFrame(3);
    await AimAtClickCollider(generatorObject);
    p.Assert(BlockClickDetectUtil.TryGetCursorOnBlock(out var sourceTarget) && sourceTarget == generatorObject, "電線起点クリック前の実ヒットが発電機");
    await p.ClickPlace();
    await p.AimAt(new Vector3(9.5f, 34f, 12.7f));
    p.Assert(BlockClickDetectUtil.TryGetCursorOnBlock(out var destinationTarget) && destinationTarget == minerObject, "電線終点クリック前の実ヒットが採掘機");
    await p.ClickPlace();
    await p.Until(() => generatorWire.ContainsWireConnection(minerBlock.BlockInstanceId) && minerWire.ContainsWireConnection(generatorBlock.BlockInstanceId), 15f, "実操作で双方向電線接続");
    await p.Until(() => ServerDetail().GenerationState == GearToElectricGenerationState.Generating &&
                        ServerDetail().GeneratedElectricPower > 0f, 30f, "実需要へ供給して発電中");
    var activeRpmEnough = false;
    await p.RunOnServer("発電機の実RPMを読む", () =>
    {
        var gears = ServerContext.GetService<GearNetworkDatastore>();
        activeRpmEnough = gears.TryGetGearNetwork(generatorBlock.BlockInstanceId, out var activeNetwork) &&
             activeNetwork.TryResolveRotation(generatorBlock.BlockInstanceId, out var rpm, out _) &&
             rpm.AsPrimitive() >= 40f;
    });
    p.Assert(activeRpmEnough, "発電中の実RPMは最低40以上");
    await p.ExitToGameScreen();
    await OpenGenerator();
    await p.UntilUiElement("gear-to-electric-section", 15f);
    await VerifyPanel("発電中", true);
    await p.Screenshot("rotary-generator-generating");
    // 需要を除いた次の電力tickで供給量がゼロへ戻ることを確認する
    // Verify supply returns to zero on an electric tick after demand removal
    p.Note("採掘機を外し、開いたパネルが待機中と供給0へ同期することを確認する");
    p.Assert(await p.RemoveBlock(minerPos), "電力需要を撤去した");
    await p.Until(() => Detail().GenerationState == GearToElectricGenerationState.Idle &&
                        Mathf.Approximately(Detail().GeneratedElectricPower, 0f), 30f, "需要消失後のサーバー状態は待機中・供給0");
    await VerifyPanel("待機中（需要なし）", false);
    await p.Screenshot("rotary-generator-idle");
    steamSupplyActive = false;
    await steamSupply;
    #region Internal
    // 毎tick末尾に1回補給する。蒸気機関は5tick連続の未補給で切断扱いになり加速をやり直すので、間引くと負荷の高いEditorで40 RPMに届かない
    // Refill once at every tick end: the engine treats 5 unrefilled ticks as a disconnect and restarts acceleration, so throttling misses 40 RPM on a loaded Editor
    async UniTask RefillSteamEveryTick()
    {
        while (steamSupplyActive && Application.isPlaying && !fluid.IsDestroy)
        {
            await p.RunOnServer("蒸気を補給する", () => fluid.AddLiquid(new FluidStack(1d, steamId), default));
        }
    }
    GearToElectricGeneratorBlockStateDetail Detail() => generatorObject.GetStateDetail<GearToElectricGeneratorBlockStateDetail>(GearToElectricGeneratorBlockStateDetail.GearGeneratorBlockStateDetailKey);
    // 画面を閉じている間はクライアントがこの状態を持たない（画面を開いている人にだけ届く。ADR 0109）ので、閉じている間の待ちはサーバーの値を読む
    // The client holds this state only while the screen is open (ADR 0109), so waits while closed read the server value
    GearToElectricGeneratorBlockStateDetail ServerDetail() => MessagePackSerializer.Deserialize<GearToElectricGeneratorBlockStateDetail>(generatorBlock.GetComponent<GearToElectricGeneratorComponent>().GetBlockStateDetails()[0].Value);
    // 回転数・トルクは状態詳細に載らないので、歯車の複製から読む
    // Rpm and torque are not in the state detail, so read them from the gear replica
    float GeneratorRpm() => ClientDIContext.DIContainer.DIContainerResolver.Resolve<GearNetworkClientCache>().TryReadGear(generatorObject.BlockInstanceId, out var reading) ? reading.CurrentRpm : 0f;
    async UniTask AimAtClickCollider(BlockGameObject blockObject)
    {
        var collider = blockObject.GetComponentsInChildren<Collider>(true).First(c => c.name == "ClickCollider");
        var aimPoint = new Vector3(collider.bounds.center.x, collider.bounds.min.y + 0.4f, collider.bounds.center.z);
        await p.AimAt(aimPoint);
    }
    async UniTask OpenGenerator()
    {
        // 通常画面ではAltでカーソル照準を解放し、Fの実操作を通す
        // Free cursor aiming with Alt in gameplay, then use the real F interaction
        SemanticInput.KeyDown(Key.LeftAlt);
        await UniTask.DelayFrame(3);
        await AimAtClickCollider(generatorObject);
        var selector = new InteractTargetSelector();
        await p.Until(() => selector.Scan().Primary?.GameObject == generatorObject.gameObject, 10f, "F操作前の対象が回転発電機");
        var playerPosition = p.PlayerPosition;
        var rayDistance = Vector3.Distance(Camera.main.transform.position, playerPosition) + InteractOverlap.InteractDistance;
        var layerMask = LayerConst.BlockOnlyLayerMask | LayerConst.MapObjectOnlyLayerMask;
        p.Assert(BlockClickDetectUtil.TryGetFrontmostSolidHit(layerMask, rayDistance, out var hit) &&
                 Vector3.Distance(playerPosition, hit.point) < 1.8f, $"F照準ヒットは射程2mに余裕がある: hit={hit.point}, distance={Vector3.Distance(playerPosition, hit.point):F2}m");
        await p.PressInteract();
        await p.WaitUiState(UIStateEnum.SubInventory, 10f);
        SemanticInput.KeyUp(Key.LeftAlt);
        await UniTask.DelayFrame(3);
    }
    async UniTask VerifyPanel(string expectedState, bool expectPositivePower)
    {
        var testIds = new[] { "gear-to-electric-state", "gear-to-electric-supplied-power", "gear-torque", "gear-rpm", "electric-network-section", "gear-network-section" };
        var rows = new UiElementSnapshot[testIds.Length];
        // 電力網の区画は1秒ごとの問い合わせで、蒸気が途切れると加速をやり直す（約30秒）ので、回数ではなく時間で待つ
        // The electric network row polls every second and a steam gap restarts acceleration (~30 s), so wait by time, not by attempt count
        for (var deadline = Time.realtimeSinceStartup + 45f; Time.realtimeSinceStartup < deadline;)
        {
            for (var index = 0; index < testIds.Length; index++) rows[index] = await PlaytestUiElementOps.FindUi(testIds[index]);
            if (rows.All(row => row.IsFound) && rows[0].Text == expectedState &&
                rows[1].Text.Contains("最大 100") &&
                (expectedState != "待機中（需要なし）" || rows[4].Text.Contains("需要なし")) &&
                (!expectPositivePower || !rows[1].Text.Contains("供給電力 0 "))) break;
            await UniTask.Yield();
        }
        var detail = Detail();
        var current = detail.GeneratedElectricPower.ToString("F0", CultureInfo.InvariantCulture);
        p.Note($"server={detail.GenerationState}, RPM={GeneratorRpm():F1}, supplied={detail.GeneratedElectricPower:F1}; 要素={rows[0].Text} / {rows[1].Text}");
        p.Assert(rows.All(row => row.IsFound), "状態・供給電力・歯車・両ネットワークの要素の行がある");
        p.Assert(rows[0].Text == expectedState, $"要素の状態文字列: {expectedState}");
        p.Assert(detail.GenerationState.ToString() == (expectedState == "発電中" ? "Generating" : expectedState == "待機中（需要なし）" ? "Idle" : "Stopped"), "要素の状態がサーバーenumと一致");
        p.Assert(rows[1].Text == $"供給電力 {current} / 最大 100", "要素の供給量がサーバー値と一致");
        p.Assert(expectPositivePower ? detail.GeneratedElectricPower > 0f : Mathf.Approximately(detail.GeneratedElectricPower, 0f), "サーバー供給量");
        p.Assert(expectedState != "待機中（需要なし）" || rows[4].Text.Contains("需要なし"), $"待機電力網は需要なし: {rows[4].Text}");
        p.Assert(rows[0].ScreenRect.yMax > rows[1].ScreenRect.yMax && rows[1].ScreenRect.yMax > rows[2].ScreenRect.yMax && rows[2].ScreenRect.yMax > rows[3].ScreenRect.yMax &&
                 rows[3].ScreenRect.yMax > rows[4].ScreenRect.yMax && rows[4].ScreenRect.yMax > rows[5].ScreenRect.yMax, "状態→供給→歯車→電力網→歯車網の表示順");
    }
    #endregion
});
