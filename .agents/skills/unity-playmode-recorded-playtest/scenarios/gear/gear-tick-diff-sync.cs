// 歯車の回転表示が、歯車の複製（tick差分・網の作り直しの全量）から届くことを実プレイで確かめる（ADR 0109。画面用のブロック状態は open-screen-block-state）
// 下調べ: 配置は placement-guided-tutorials の 風車(0,32,0)→木のシャフト(3,32,2)East。風車の反対側のコネクタ(原点+(0,0,2)で-x)へ鉄の歯車(-1,32,2)を噛ませる（gearDrive×gearTeeth は接続可）
// 対照の網は 風車(10,32,0)＋鉄の歯車(9,32,2)。燃料は石炭（12秒/個）を燃料枠へ RunOnServer で入れる。画面は uitk-block-special-panels の Open（南面の手前に着地→Alt照準→F）で開く
// Verify in real play that gear rotation display comes from the gear replica (tick diffs and rebuild full states) (ADR 0109; screen-only block state is in open-screen-block-state).
// Survey: layout from placement-guided-tutorials plus an iron gear on the windmill's other connector; a separate windmill plus gear is the control network; screens open like uitk-block-special-panels.
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Client.Game.InGame.Block;
using Client.Game.InGame.BlockSystem.StateProcessor;
using Client.Game.InGame.Context;
using Client.Game.InGame.GearNetwork;
using Client.Game.InGame.Train.Unit;
using Client.Game.InGame.UI.UIState;
using Client.Playtest;
using Client.Playtest.Input;
using Client.Playtest.Operations;
using Client.Ui.Foundation.Root;
using Client.Ui.State.Text;
using Cysharp.Threading.Tasks;
using Game.Block.Blocks.Gear;
using Game.Block.Interface;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using VContainer;

var (windmillPos, gearPos, shaftPos) = (new Vector3Int(0, 32, 0), new Vector3Int(-1, 32, 2), new Vector3Int(3, 32, 2));
var (controlWindmillPos, controlGearPos, viewPos) = (new Vector3Int(10, 32, 0), new Vector3Int(9, 32, 2), new Vector3(1.5f, 33.5f, -4f));
var coalGuid = System.Guid.Parse("f882df45-5651-4aec-b871-a9f885a5f75f");
return PlaytestRunner.Run("gear-tick-diff-sync", new PlaytestRunOptions { Record = true, ScenarioTimeoutSeconds = 300f }, async p =>
{
    // 同期系のエラーログを数え、最後に0件を主張する
    // Count sync-related error logs and assert zero at the end
    var watchedErrors = new List<string>();
    void CollectErrors(string condition, string stackTrace, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception) return;
        if (new[] { "[GearNetwork]", "[GearNetworkSync]", "[TrainSynchronization]", "[BlockState]" }.Any(condition.Contains)) lock (watchedErrors) watchedErrors.Add(condition);
    }
    Application.logMessageReceivedThreaded += CollectErrors;
    InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
    InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
    SemanticInput.EnsureDevices();
    foreach (var device in new InputDevice[] { Keyboard.current, Mouse.current }) InputSystem.EnableDevice(device);
    await p.SetupDebugEnvironment(new PlaytestEnvironmentConfig { SpawnPosition = viewPos });
    await p.SkipOpeningSkitIfPlaying();
    await p.Until(() => p.CurrentUiState == UIStateEnum.GameScreen && Camera.main != null, 15f, "GameScreen");
    p.HideMapObjects();

    // 1. 対照の網と主の網（風車・シャフト・歯車）を置いて燃料を入れ、歯車が複製で回り表示へ同じ値が届くのを待つ
    // 1. Place the control and main networks, fuel them, and wait until the gear turns in the replica and the display gets the same value
    p.Note("場面1: 離れた対照の網と、風車・シャフト・鉄の歯車の網を置いて石炭を入れる");
    var controlGear = await PlaceAndFuelNetwork(controlWindmillPos, controlGearPos);
    await p.PlaceBlockDirect("木のシャフト", shaftPos, BlockDirection.East);
    await p.WaitSeconds(0.5f);
    var gear = await PlaceAndFuelNetwork(windmillPos, gearPos);
    var gearProcessor = gear.GetComponentInChildren<GearStateChangeProcessor>(true);
    await p.Until(() => Rpm(gear) > 0f && Mathf.Approximately(gearProcessor.DebugCurrentGearRotation.CurrentRpm, Rpm(gear)), 15f, "場面1: 歯車が複製で回り、回転表示へ同じ回転数が届く");
    p.Note($"[GEAR] replica rpm={Rpm(gear):F2} display rpm={gearProcessor.DebugCurrentGearRotation.CurrentRpm:F2}");
    await p.Screenshot("01-gears-turning");

    // 2. 回転する Transform の角度が実際に進む。動画で目に見えるよう、毎フレームの角度の差を足して半回転するまで見る
    // 2. The rotating Transform's angle actually advances; sum per-frame angle deltas until half a turn so the video shows it
    p.Note("場面2: 鉄の歯車の見た目が半回転するまで見る");
    var rotating = gearProcessor.RotationInfos.First(info => info?.RotationTransform != null).RotationTransform;
    var (lastRotation, turnedDegrees) = (rotating.localRotation, 0f);
    await p.Until(() => { turnedDegrees += Quaternion.Angle(lastRotation, rotating.localRotation); lastRotation = rotating.localRotation; return turnedDegrees >= 180f; }, 20f, "場面2: 歯車の見た目の角度が半回転ぶん進む");

    // 3. 発電機を撤去すると止まって見え、対照の網はその間ずっと回り続けて見える
    // 3. Removing the generator shows a stop, while the control network keeps turning throughout
    var controlProcessor = controlGear.GetComponentInChildren<GearStateChangeProcessor>(true);
    var (controlMinDisplayRpm, controlMinReplicaRpm, watchingControl) = (float.MaxValue, float.MaxValue, true);
    var controlWatch = WatchControl();
    p.Note("場面3: 主の網の風車を撤去する");
    p.Assert(await p.RemoveBlock(windmillPos), "場面3: 風車を撤去した");
    await p.Until(() => Cache().TryReadNetwork(gear.BlockInstanceId, out var info) && info.StopReason == GearNetworkStopReason.NoGenerator && gearProcessor.DebugCurrentGearRotation.CurrentRpm == 0f, 15f, "場面3: 網は発電機なしで止まり、回転表示も0になる");
    await p.Screenshot("03-generator-removed");

    // 4. 発電機を置き直すと再び回る。対照の歯車は撤去から置き直しまで一度も0にならない
    // 4. Re-placing the generator turns the gear again; the control gear never reads 0 from removal to re-placement
    p.Note("場面4: 風車を置き直して石炭を入れる");
    await PlaceAndFuelNetwork(windmillPos, gearPos);
    await p.Until(() => Rpm(gear) > 0f && Mathf.Approximately(gearProcessor.DebugCurrentGearRotation.CurrentRpm, Rpm(gear)), 15f, "場面4: 置き直した後また回り、回転表示へ届く");
    watchingControl = false;
    await controlWatch;
    p.Note($"[CONTROL] 撤去〜置き直しの間の対照の歯車 最小 display rpm={controlMinDisplayRpm:F2} replica rpm={controlMinReplicaRpm:F2}");
    p.Assert(controlMinDisplayRpm > 0f && controlMinReplicaRpm > 0f, "場面3-4: 網を作り直した tick にも、関係の無い対照の歯車は止まって見えない");

    // 5. 歯車の画面を開き、回転数の行が複製の値と同じ・歯車網の区画が出ている
    // 5. Open the gear screen; the rpm row matches the replica and the gear network section shows
    p.Note("場面5: 鉄の歯車の画面を開く");
    await Open(gearPos, 1, 1, "gear-section");
    await p.Until(() => Text("gear-rpm").Contains(UiNumberFormat.Fixed(Rpm(gear), 1)) && Shown("gear-network-section") && Text("gear-network-summary").Length > 0, 10f, "場面5: 回転数の行が複製の値を表示し、歯車網の区画が出る");
    p.Note($"[UI] gear-rpm='{Text("gear-rpm")}' gear-torque='{Text("gear-torque")}' summary='{Text("gear-network-summary")}' replica={Rpm(gear):F2}");
    await p.Screenshot("05-gear-screen");
    await Close();

    // 10. 同期が止まっていない・同期系のエラーログが無い
    // 10. Synchronization is not halted and no sync-related error logs appeared
    var tickState = ClientDIContext.DIContainer.DIContainerResolver.Resolve<TrainUnitTickState>();
    var permanentlyWaiting = (bool)typeof(TrainUnitTickState).GetProperty("IsPermanentlyWaiting", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tickState);
    p.Assert(!permanentlyWaiting, "場面10: 同期が恒久停止していない");
    Application.logMessageReceivedThreaded -= CollectErrors;
    lock (watchedErrors) p.Assert(watchedErrors.Count == 0, $"場面10: 同期系のエラーログ0件 ({watchedErrors.Count}: {string.Join(" | ", watchedErrors.Take(3))})");
    p.WarpPlayer(viewPos);
    await p.Screenshot("10-final");

    #region Internal
    GearNetworkClientCache Cache() => ClientDIContext.DIContainer.DIContainerResolver.Resolve<GearNetworkClientCache>();
    float Rpm(BlockGameObject view) => Cache().TryReadGear(view.BlockInstanceId, out var reading) ? reading.CurrentRpm : -1f;
    VisualElement Find(string testid) => GameUiRoot.Instance.GetRootElement().Q<VisualElement>(testid);
    string Text(string testid) => (Find(testid) as TextElement)?.text ?? "";
    bool Shown(string testid)
    {
        var element = Find(testid);
        if (element == null || element.panel == null) return false;
        for (var e = element; e != null; e = e.parent) if (e.resolvedStyle.display == DisplayStyle.None) return false;
        return true;
    }
    async UniTask<BlockGameObject> PlaceAndFuelNetwork(Vector3Int windmill, Vector3Int gearOrigin)
    {
        // 風車を置いて石炭を入れ、歯車が無ければ置いて、同じ網に入るのを待つ
        // Place the windmill and add coal, place the gear if missing, then wait until both share a network
        var windmillBlock = await p.PlaceBlockDirect("燃料式風車", windmill, BlockDirection.North);
        // 設置演出の途中で撤去すると演出後の VFX 再有効化が破棄済みの VisualEffect を触る（既存の不具合）ので、演出の終わりを待つ
        // Removing mid place-animation makes the post-animation VFX re-enable touch a destroyed VisualEffect (an existing bug), so wait for it to finish
        var windmillView = await p.WaitBlockGameObject(windmill);
        await p.Until(() => !windmillView.IsPlayingPlaceAnimation, 30f, "風車の設置演出が終わる");
        await p.RunOnServer("風車へ石炭を入れる", () => windmillBlock.GetComponent<FuelGearGeneratorItemComponent>().InsertItem(ServerContext.ItemStackFactory.Create(coalGuid, 30)));
        if (p.GetBlock(gearOrigin) == null) await p.PlaceBlockDirect("鉄の歯車", gearOrigin, BlockDirection.North);
        var gearView = await p.WaitBlockGameObject(gearOrigin);
        await p.WaitForConnectedGears(windmillBlock, p.GetBlock(gearOrigin), 15f, $"風車{windmill}と歯車{gearOrigin}が同じ網");
        return gearView;
    }
    async UniTask WatchControl()
    {
        // 毎フレーム対照の歯車の表示と複製の回転数の最小を取る
        // Track the minimum display and replica rpm of the control gear every frame
        while (watchingControl)
        {
            controlMinDisplayRpm = Mathf.Min(controlMinDisplayRpm, controlProcessor.DebugCurrentGearRotation.CurrentRpm);
            controlMinReplicaRpm = Mathf.Min(controlMinReplicaRpm, Rpm(controlGear));
            await UniTask.Yield();
        }
    }
    async UniTask Open(Vector3Int origin, int width, int depth, string bodyTestId)
    {
        // 南面の手前に着地し、Alt のカーソル照準で南面を狙って F で開く（前例 uitk-block-special-panels）
        // Land just south of the face and press F while aiming at it with the Alt cursor (precedent uitk-block-special-panels)
        var center = origin.x + width / 2f;
        p.WarpPlayer(new Vector3(center, 32.5f, origin.z - 0.7f));
        await p.Until(() => Mathf.Abs(p.PlayerPosition.y - 32f) < 0.05f, 5f, "ブロックの前に着地");
        SemanticInput.KeyDown(Key.LeftAlt);
        await p.AimAt(new Vector3(center, origin.y + 0.4f, origin.z + Mathf.Min(depth / 2f, 1.5f)));
        await p.PressInteract();
        await p.WaitUiState(UIStateEnum.SubInventory, 10f);
        SemanticInput.KeyUp(Key.LeftAlt);
        await p.Until(() => Shown(bodyTestId), 15f, $"{bodyTestId} が出る");
    }
    async UniTask Close()
    {
        await p.ClickUi("block-inventory-close");
        await p.WaitUiState(UIStateEnum.GameScreen, 10f);
    }
    #endregion
});