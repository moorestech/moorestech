// 画面用のブロック状態（機械の状態・進捗、回転生成機の充電）が、画面を開いている間だけ届くことを実プレイで確かめる（ADR 0109。gear-tick-diff-sync の後半）
// 下調べ: 風車(0,32,0)→木のシャフト(3,32,2)East→原始的な粉砕機(4,32,2) は placement-guided-tutorials の配置。石炭を燃料枠へ、レシピと材料は tier9-2-modules の書き方（解放→SetSelectedRecipe→InsertItem）
// 粉砕機のレシピは 石→砕いた石材（3秒）。回転生成機へはガソリンエンジン発電機から ElectricWireSystemUtil.TryConnectBothSides で給電する（tier9-2-modules の PowerAll）
// Verify in real play that screen-only block state (machine state and progress, electric-to-gear charge) arrives only while the screen is open (ADR 0109; second half of gear-tick-diff-sync).
// Survey: layout from placement-guided-tutorials; coal into the fuel slots; recipe and materials follow tier9-2-modules; the generator is wired like tier9-2-modules PowerAll.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Client.Game.InGame.Context;
using Client.Game.InGame.GearNetwork;
using Client.Game.InGame.Train.Unit;
using Client.Game.InGame.UI.UIState;
using Client.Playtest;
using Client.Playtest.Input;
using Client.Playtest.Operations;
using Client.Ui.Foundation.Root;
using Core.Inventory;
using Core.Master;
using Core.Update;
using Cysharp.Threading.Tasks;
using Game.Block.Blocks.ElectricToGear;
using Game.Block.Blocks.Gear;
using Game.Block.Blocks.Machine.Inventory;
using Game.Block.Blocks.PowerGenerator;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Block.Interface.State;
using Game.Context;
using Game.EnergySystem;
using Game.Fluid;
using Game.UnlockState;
using MessagePack;
using Server.Protocol.PacketResponse.Util.ElectricWire.Connection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using VContainer;

var (windmillPos, shaftPos, machinePos, viewPos) = (new Vector3Int(0, 32, 0), new Vector3Int(3, 32, 2), new Vector3Int(4, 32, 2), new Vector3(5f, 33.5f, -9f));
var (coalGuid, stoneGuid, crushedStoneGuid, crushRecipeGuid) = (Guid.Parse("f882df45-5651-4aec-b871-a9f885a5f75f"), Guid.Parse("44aaddd6-e3c0-4131-a159-9140d3e2e33b"), Guid.Parse("60daab46-bce2-4d09-b895-d872bef3f9c3"), Guid.Parse("38a31836-436b-4b09-9c36-912eff32d861"));
return PlaytestRunner.Run("open-screen-block-state", new PlaytestRunOptions { Record = true, ScenarioTimeoutSeconds = 300f }, async p =>
{
    // 同期系のエラーログを数え、最後に0件を主張する
    // Count sync-related error logs and assert zero at the end
    var watchedErrors = new List<string>();
    void CollectErrors(string condition, string stackTrace, LogType type)
    {
        if ((type == LogType.Error || type == LogType.Exception) && new[] { "[GearNetwork]", "[GearNetworkSync]", "[TrainSynchronization]", "[BlockState]" }.Any(condition.Contains)) lock (watchedErrors) watchedErrors.Add(condition);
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
    p.Note("準備: 風車とシャフトを置いて石炭を入れる");
    var windmillBlock = await p.PlaceBlockDirect("燃料式風車", windmillPos, BlockDirection.North);
    await p.WaitBlockGameObject(windmillPos);
    await p.RunOnServer("風車へ石炭を入れる", () => windmillBlock.GetComponent<FuelGearGeneratorItemComponent>().InsertItem(ServerContext.ItemStackFactory.Create(coalGuid, 30)));
    await p.PlaceBlockDirect("木のシャフト", shaftPos, BlockDirection.East);
    await p.WaitSeconds(0.5f);

    // 6. 待機中のまま変わらない機械を置いた直後に開く。開く前は画面用の状態を持たず、開くと現在値が届き区画と歯車駆動の表示が出る
    // 6. Open an idle machine right after placing it: no screen state before opening, then the current value arrives with the section and gear-driven display
    p.Note("場面6: 粉砕機をシャフトの先へ置き、レシピも材料も無い待機中のまま開く");
    var machineBlock = await p.PlaceBlockDirect("原始的な粉砕機", machinePos, BlockDirection.North);
    var machine = await p.WaitBlockGameObject(machinePos);
    await p.WaitForConnectedGears(windmillBlock, machineBlock, 15f, "場面6: 粉砕機が風車の歯車網に入る");
    var placedTick = GameUpdater.CurrentTick;
    await p.Until(() => GameUpdater.CurrentTick >= placedTick + 10, 10f, "場面6: 置いてから10tick進む（初回の全項目が届く余裕）");
    p.Assert(Common() == null && Progress() == null, "場面6: 開く前は機械の画面用の状態がクライアントに無い");
    await Open(machinePos, 3, 3, "block-inventory");
    await p.Until(() => Common() != null && Shown("machine-section"), 10f, "場面6: 開いた時点の現在値が届き、機械の区画が出る");
    var powerRate = Find("machine-power-rate");
    p.Note($"[UI] state='{Text("machine-state-label")}' rate='{Text("machine-power-rate")}' classes={string.Join(",", powerRate?.GetClasses() ?? Enumerable.Empty<string>())} gearNet={Shown("gear-network-section")} elecNet={Shown("electric-network-section")} common={Common().CurrentStateType}");
    p.Assert(powerRate != null && !powerRate.ClassListContains("lack-highlight-text--insufficient") && Shown("gear-network-section") && !Shown("electric-network-section"), "場面6: 置いた直後に開いても歯車駆動として表示される（電力網の区画にならない）");
    await p.Screenshot("06-idle-machine-open");

    // 7. 画面を開いたままレシピを選び材料を入れると、進捗が毎tick届いて進む
    // 7. Select a recipe and insert materials with the screen open; progress arrives every tick and advances
    p.Note("場面7: 画面を開いたまま、石→砕いた石材のレシピを選び石を入れる");
    var overflow = new OpenableInventoryItemDataStoreService((_, _) => { }, ServerContext.ItemStackFactory, 10);
    var selection = MachineRecipeSelectionResult.Success;
    await p.RunOnServer("粉砕機のレシピを解放して選ぶ", () =>
    {
        ServerContext.GetService<IGameUnlockStateDataController>().UnlockMachineRecipe(crushRecipeGuid);
        selection = machineBlock.GetComponent<IMachineRecipeSelectorComponent>().SetSelectedRecipe(MasterHolder.MachineRecipesMaster.GetRecipeElement(crushRecipeGuid), overflow);
    });
    p.Assert(selection == MachineRecipeSelectionResult.Success, $"場面7: レシピを選べた ({selection})");
    await p.RunOnServer("石を30個入れる", () => machineBlock.GetComponent<VanillaMachineBlockInventoryComponent>().InsertItem(ServerContext.ItemStackFactory.Create(stoneGuid, 30)));
    await p.Until(() => Progress() != null && Progress().ProcessingRate > 0f, 15f, "場面7: 進捗が0より大きくなる");
    var (firstRate, firstFill) = (Progress().ProcessingRate, FillWidth());
    await p.Until(() => Progress().ProcessingRate > firstRate && FillWidth() != firstFill && !Find("machine-progress-arrow").ClassListContains("progress-arrow-glyph--idle"), 10f, "場面7: 進捗が時間とともに増え、進捗バーが動く");
    p.Note($"[MACHINE] rate {firstRate:F3}->{Progress().ProcessingRate:F3} fill {firstFill}->{FillWidth()}");
    await p.Screenshot("07-machine-processing");

    // 8. 閉じると画面用の項目が消え、加工が続いていても 20tick の間ずっと戻らない
    // 8. Closing drops the screen-only items, and they stay absent for 20 ticks even though processing continues
    p.Note("場面8: 画面を閉じ、加工が続く20tickの間クライアントに状態が戻らないかを見る");
    await Close();
    await p.Until(() => Common() == null && Progress() == null, 5f, "場面8: 閉じると画面用の項目が消える");
    var (closedTick, outputAtClose, reappeared) = (GameUpdater.CurrentTick, OutputCount(), false);
    await p.Until(() => { reappeared |= Common() != null || Progress() != null; return GameUpdater.CurrentTick >= closedTick + 20; }, 15f, "場面8: 閉じてから20tick進む");
    p.Assert(!reappeared, "場面8: 閉じた後に届いた分を保持へ戻していない");

    // 9. もう一度開くと現在値が届き、進捗は閉じていた間の続きから出る
    // 9. Reopening delivers the current value and progress continues from where it was while closed
    p.Note("場面9: もう一度開く");
    await Open(machinePos, 3, 3, "block-inventory");
    await p.Until(() => Common() != null && Progress() != null && Shown("machine-section"), 10f, "場面9: 開き直すと現在値が届き区画が出る");
    p.Note($"[MACHINE] reopen rate={Progress().ProcessingRate:F3} recipe={Progress().MachineRecipeGuid} output {outputAtClose}->{OutputCount()}");
    p.Assert(OutputCount() > outputAtClose && Progress().MachineRecipeGuid == crushRecipeGuid.ToString(), "場面9: 閉じていた間もサーバーで加工が進み、続きの値で表示される");
    await p.Screenshot("09-machine-reopened");
    await Close();

    // 11. 満電力の回転生成機を開き、充電率の表示を記録する（0のまま出るという報告の観測。直さないので記録だけ）
    // 11. Open an electric-to-gear generator on full power and record its charge display (observing a report that it stays 0; record only)
    p.Note("場面11: ガソリン発電機から電線で回転生成機へ給電し、開いて充電率の表示を記録する");
    var (engine, e2g) = (await p.PlaceBlockDirect("ガソリンエンジン発電機", new Vector3Int(-22, 32, -22), BlockDirection.North), await p.PlaceBlockDirect("回転生成機", new Vector3Int(-10, 32, -14), BlockDirection.North));
    var e2gView = await p.WaitBlockGameObject(new Vector3Int(-10, 32, -14));
    var wired = false;
    await p.RunOnServer("給油して電線で繋ぐ", () =>
    {
        engine.GetComponent<VanillaElectricGeneratorComponent>().AddLiquid(new FluidStack(2000, MasterHolder.FluidMaster.GetFluidId(Guid.Parse("019eded2-7454-76da-8943-84c4e7a59179"))), default);
        wired = ElectricWireSystemUtil.TryConnectBothSides(engine.GetComponent<IElectricWireConnector>(), e2g.GetComponent<IElectricWireConnector>(), new ConnectionLineRecord(Guid.Parse("872372d5-2998-4fb7-826c-593ceeafcfb2"), Array.Empty<ConnectToolMaterialCost>()));
    });
    p.Assert(wired, "場面11: 発電機と回転生成機を電線で繋いだ");
    await Open(e2g.BlockPositionInfo.OriginalPos, 4, 4, "electric-to-gear-view");
    var (e2gTick, minShown, maxShown, gauges) = (GameUpdater.CurrentTick, float.MaxValue, float.MinValue, new HashSet<string>());
    await p.Until(() =>
    {
        var shown = e2gView.GetStateDetail<ElectricToGearGeneratorBlockStateDetail>(ElectricToGearGeneratorBlockStateDetail.BlockStateDetailKey);
        if (shown != null) (minShown, maxShown) = (Mathf.Min(minShown, shown.ElectricFulfillmentRate), Mathf.Max(maxShown, shown.ElectricFulfillmentRate));
        gauges.Add($"{Find("electric-to-gear-fulfillment").Q<VisualElement>(className: "gauge-bar__fill").style.width.value.value:F0}%");
        return GameUpdater.CurrentTick >= e2gTick + 100;
    }, 30f, "場面11: 開いたまま100tick見る");
    var server = MessagePackSerializer.Deserialize<ElectricToGearGeneratorBlockStateDetail>(e2g.GetComponent<ElectricToGearGeneratorComponent>().GetBlockStateDetails()[0].Value);
    var e2gRpm = ClientDIContext.DIContainer.DIContainerResolver.Resolve<GearNetworkClientCache>().TryReadGear(e2gView.BlockInstanceId, out var e2gReading) ? e2gReading.CurrentRpm : -1f;
    p.Note($"[E2G] server rate={server.ElectricFulfillmentRate:F3} consumed={server.ConsumedElectricPower:F1} battery={server.BatteryRemaining:F1} rpm={e2gRpm:F1} / client rate min={minShown:F3} max={maxShown:F3} / ゲージ={string.Join(" | ", gauges)}");
    await p.Screenshot("11-e2g-full-power");
    await Close();

    // 10. 同期が止まっていない・同期系のエラーログが無い
    // 10. Synchronization is not halted and no sync-related error logs appeared
    var tickState = ClientDIContext.DIContainer.DIContainerResolver.Resolve<TrainUnitTickState>();
    p.Assert(!(bool)typeof(TrainUnitTickState).GetProperty("IsPermanentlyWaiting", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(tickState), "場面10: 同期が恒久停止していない");
    Application.logMessageReceivedThreaded -= CollectErrors;
    lock (watchedErrors) p.Assert(watchedErrors.Count == 0, $"場面10: 同期系のエラーログ0件 ({watchedErrors.Count}: {string.Join(" | ", watchedErrors.Take(3))})");

    #region Internal
    CommonMachineBlockStateDetail Common() => machine.GetStateDetail<CommonMachineBlockStateDetail>(CommonMachineBlockStateDetail.BlockStateDetailKey);
    MachineBlockStateDetail Progress() => machine.GetStateDetail<MachineBlockStateDetail>(MachineBlockStateDetail.BlockStateDetailKey);
    VisualElement Find(string testid) => GameUiRoot.Instance.GetRootElement().Q<VisualElement>(testid);
    string Text(string testid) => (Find(testid) as TextElement)?.text ?? "";
    float FillWidth() => Find("machine-progress-arrow").Q<VisualElement>(className: "progress-arrow-glyph__fill-clip").style.width.value.value;
    int OutputCount()
    {
        var inventory = machineBlock.GetComponent<VanillaMachineBlockInventoryComponent>();
        var crushedId = MasterHolder.ItemMaster.GetItemId(crushedStoneGuid);
        return Enumerable.Range(0, inventory.GetSlotSize()).Select(inventory.GetItem).Where(s => s.Id == crushedId).Sum(s => s.Count);
    }
    bool Shown(string testid)
    {
        var element = Find(testid);
        if (element == null || element.panel == null) return false;
        for (var e = element; e != null; e = e.parent) if (e.resolvedStyle.display == DisplayStyle.None) return false;
        return true;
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
