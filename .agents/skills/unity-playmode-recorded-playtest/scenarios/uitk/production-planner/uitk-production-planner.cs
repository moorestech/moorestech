// 生産計画: レシピビューアから開く→箱を動かす→ここで止める→4つのタブ→右ドラッグは閉じない→右短押しとEscでインベントリへ
// Production planner: open from the recipe viewer -> move a box -> stop here -> four tabs -> right drag keeps it open -> right short press and Esc return to the inventory
// run-scenario.sh ./moorestech_client <このファイル> で流す
// Run with run-scenario.sh ./moorestech_client <this file>
using System.Linq;
using Client.Game.InGame.Context;
using Client.Ui.Foundation.Root;
using Cysharp.Threading.Tasks;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Game.InGame.UI.UIState;
using Client.Playtest;
using Client.Playtest.Input;
using Client.Playtest.Operations;
using Client.Playtest.Operations.Ui;
using Client.Playtest.Overlay;
using Game.Context;
using Game.UnlockState;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using VContainer;

// 計画の目標にする品目（開始時に解放済み）と、それを作る機械・レシピ（ピン 09e983db のマスタでは開始時に未解放なのでサーバーで解放する）
// Target item (unlocked at start) and the machine and recipe that make it (locked at start in the 09e983db master, so unlock them server-side)
const string TargetItemName = "砕いた石材";
const string CrusherBlockName = "原始的な粉砕機";
var crushRecipeGuid = System.Guid.Parse("38a31836-436b-4b09-9c36-912eff32d861");

var options = new PlaytestRunOptions { Record = true };
return PlaytestRunner.Run("uitk-production-planner", options, async p =>
{
    await p.Until(() => 0f < Time.timeScale, 10f, "Recorderの初回フレーム取得でtimeScaleが戻る");

    // Runner が復元を担う入力設定の下で、注入キーの受理・解放を結果へ残す
    // Verify key delivery and release under the input settings owned and restored by the runner
    var inputState = $"focus={Application.isFocused}, background={InputSystem.settings.backgroundBehavior}, keyboard={Keyboard.current.enabled}, mouse={Mouse.current.enabled}";
    SemanticInput.KeyDown(Key.F12);
    await UniTask.DelayFrame(3);
    var keyReached = Keyboard.current.f12Key.isPressed;
    SemanticInput.KeyUp(Key.F12);
    await UniTask.DelayFrame(3);
    if (!keyReached || Keyboard.current.f12Key.isPressed || !Keyboard.current.enabled || !Mouse.current.enabled)
        throw new System.InvalidOperationException($"プレイテストの注入入力が成立しない: {inputState}");
    p.Note($"注入入力確認: {inputState}");
    await p.SetupDebugEnvironment(new PlaytestEnvironmentConfig());
    await p.SkipOpeningSkitUntilLeftStory();
    await p.ExitToGameScreen();
    p.HideMapObjects();
    p.WarpPlayer(new Vector3(0f, PlaytestSetup.GroundTopY + 1.5f, 0f));
    await p.Until(() => Mathf.Abs(p.PlayerPosition.y - PlaytestSetup.GroundTopY) < 0.2f, 10f, "アバターが撮影用の足場に着地する");
    var store = ClientDIContext.DIContainer.DIContainerResolver.Resolve<ClientProductionPlanStore>();

    // 粉砕機と、石→砕いた石材のレシピを解放する（解放はクライアントへイベントで届く）
    // Unlock the crusher and the stone -> crushed stone recipe (the unlock reaches the client as an event)
    await p.UnlockBlock(CrusherBlockName);
    await p.UnlockBlock("直線歯車ベルトコンベア");
    await p.RunOnServer("粉砕のレシピを解放する", () => ServerContext.GetService<IGameUnlockStateDataController>().UnlockMachineRecipe(crushRecipeGuid));
    var clientUnlock = ClientDIContext.DIContainer.DIContainerResolver.Resolve<IGameUnlockStateData>();
    await p.Until(() => clientUnlock.MachineRecipeUnlockStateInfos.TryGetValue(crushRecipeGuid, out var info) && info.IsUnlocked, 10f, "粉砕のレシピの解放がクライアントへ届く");

    // 1. インベントリ→レシピビューアで品目を選び「生産計画に追加」
    // 1. Inventory -> pick the item in the recipe viewer -> "Add to production plan"
    p.Note("レシピビューアから生産計画を開く");
    var itemId = PlaytestItemOps.ResolveItemId(TargetItemName);
    await p.Until(TutorialVisible, 5f, "開始時のチャレンジとチュートリアルの枠が出る");
    await p.PressKey(Key.Tab);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 15f);
    await p.ClickUi($"item-list-cell-{itemId.AsPrimitive()}");
    await p.ClickUi("recipe-viewer-add-to-plan");
    await p.WaitUiState(UIStateEnum.ProductionPlanner, 10f);
    await p.Until(() => store.Plans.Value.Count == 1 && store.Plans.Value[0].Targets.Count == 1, 10f, "サーバーから計画が 1 件戻る");
    var plan = store.Plans.Value[0];
    var input = MaterialKey.Item(System.Guid.Parse("44aaddd6-e3c0-4131-a159-9140d3e2e33b"));
    var target = MaterialKey.Item(plan.Targets[0].ItemGuid);
    await p.UntilUiElement($"plan-node-{target.ToNodeKey()}", 10f);
    p.Assert(!(await PlaytestUiElementOps.FindUi("inventory-panel")).Visible, "持ち物パネルは出ない");
    p.Assert(!(await PlaytestUiElementOps.FindUi("hotbar-hud")).Visible, "ホットバーは出ない");
    await p.UntilUiElement($"plan-node-{input.ToNodeKey()}", 10f);
    p.Assert(Root().Q(className: "plan-graph__edge-label")?.childCount == 2, "矢印に毎分量とベルト本数が出る");
    p.Assert(Root().Q(className: "current-challenge-hud")?.resolvedStyle.display == DisplayStyle.None
        && Root().Q("tutorial-overlay")?.childCount == 0, "生産計画を開くとチャレンジとチュートリアルの枠が消える");
    await CaptureScreen("01-graph");

    // 2. 目標の箱を左ドラッグで右へ動かす → 位置がサーバーへ保存される
    // 2. Left-drag the target box to the right -> the position is saved on the server
    p.Note("箱をドラッグで動かす");
    await p.HoverUi($"plan-node-{target.ToNodeKey()}");
    var start = Card(target).worldBound.center;
    SemanticInput.MouseButtonDown(0);
    await UniTask.DelayFrame(3);
    await SemanticInput.MouseGlideTo(SemanticInput.CurrentMousePosition() + new Vector2(160f, 0f), 0.5f);
    await UniTask.DelayFrame(3);
    SemanticInput.MouseButtonUp(0);
    await p.WaitSeconds(0.5f);
    await p.Until(() => store.Plans.Value[0].TryGetNodePosition(ProcessKey.Standard(target), out _), 10f, "箱の位置が計画に保存される");
    p.Assert(Card(target).worldBound.center.x > start.x + 40f, "再描画後も目標の箱が右へ動いた位置に残る");
    store.Plans.Value[0].TryGetNodePosition(ProcessKey.Standard(target), out var savedPosition);
    p.Note($"箱の座標: {start} → {Card(target).worldBound.center}、保存した座標 {savedPosition}");
    await CaptureScreen("02-moved");

    // 3. 材料の箱を押して設定を開き「ここで止める」
    // 3. Tap an input box to open its settings and press "stop here"
    p.Note("材料の工程をここで止める");
    await p.ClickUi($"plan-node-{input.ToNodeKey()}");
    await p.UntilUiElement("production-planner-stop-here", 10f);
    await CaptureScreen("03-process-settings");
    await p.ClickUi("production-planner-stop-here");
    await p.Until(() => store.Plans.Value[0].GetProcessSetting(input).Endpoint == ProcessEndpoint.Supply, 10f, "工程が供給になる");
    await CaptureScreen("04-stopped");

    // 3b. 「＋目標を追加」で画面の中の品目一覧を開き、先頭の品目を目標に足す
    // 3b. Open the in-screen item list with "+ Add target" and add the first item as a target
    p.Note("画面の中の一覧から目標を足す");
    await p.ClickUi("production-planner-target-add");
    await p.Until(() => Shown(Root().Q("production-planner-target-search")), 5f, "検索欄のある品目一覧が出る");
    var pickRow = Root().Query(className: "plan-side__picker-row").ToList().FirstOrDefault(row => row.name != $"production-planner-target-pick-{plan.Targets[0].ItemGuid}");
    p.Assert(pickRow != null, "解放済みで機械か採掘で作れる品目が一覧に並ぶ");
    await CaptureScreen("04b-target-picker");
    await p.ClickUi(pickRow.name);
    var picked = System.Guid.Parse(pickRow.name.Substring("production-planner-target-pick-".Length));
    await p.Until(() => store.Plans.Value[0].Targets.Count == 2 && store.Plans.Value[0].Targets.Any(t => t.ItemGuid == picked), 10f, "選んだ品目が目標に加わる");

    // 4. 合算一覧（電力も表示）・ツリー・原料表
    // 4. Merged list (with power), tree and raw-material tabs
    p.Note("4 つのタブ");
    await p.ClickUi("production-planner-tab-merged");
    await p.Until(() => Shown(Root().Q("production-planner-merged-total")), 5f, "合算一覧が出る");
    p.Assert(!Shown(Root().Q(className: "plan-table__power")), "切替前は電力が出ない");
    await p.ClickUi("production-planner-show-power");
    await p.Until(() => Shown(Root().Q(className: "plan-table__power")), 5f, "電力が出る");
    await CaptureScreen("05-merged-with-power");
    await p.ClickUi("production-planner-tab-tree");
    await p.Until(() => Shown(Root().Q("production-planner-tree-rows")), 5f, "ツリーが出る");
    await CaptureScreen("06-tree");
    await p.ClickUi("production-planner-tab-raw");
    await p.Until(() => Shown(Root().Q("production-planner-raw-rows")), 5f, "原料表が出る");
    await CaptureScreen("07-raw");

    // 5. グラフで右ドラッグしても閉じない／右短押しでインベントリへ
    // 5. A right drag on the graph does not close it; a right short press returns to the inventory
    p.Note("右ドラッグは閉じず、右短押しで閉じる");
    await p.ClickUi("production-planner-tab-graph");
    await p.HoverUi("production-planner-viewport");
    await p.RightDrag(new Vector2(80f, 0f));
    await p.WaitSeconds(0.5f);
    p.Assert(ClientDIContext.DIContainer.DIContainerResolver.Resolve<UIStateControl>().CurrentState == UIStateEnum.ProductionPlanner, "右ドラッグでは閉じない");
    await p.RightShortClick();
    await p.WaitUiState(UIStateEnum.PlayerInventory, 10f);
    p.Assert((await PlaytestUiElementOps.FindUi("inventory-panel")).Visible, "インベントリに戻る");
    await p.Until(TutorialVisible, 5f, "右短押しで閉じると進行中のチャレンジとチュートリアルの枠が戻る");

    // 6. もう一度開き、Esc でインベントリへ（同じ品目は目標を増やさない）
    // 6. Open again and press Esc (the same item does not add another target)
    p.Note("Esc で閉じる");
    await p.ClickUi($"item-list-cell-{itemId.AsPrimitive()}");
    await p.ClickUi("recipe-viewer-add-to-plan");
    await p.WaitUiState(UIStateEnum.ProductionPlanner, 10f);
    p.Assert(store.Plans.Value[0].Targets.Count == 2, "同じ品目は目標を増やさない（3b で足した 1 件と合わせて 2 件のまま）");
    await p.PressKey(Key.Escape);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 10f);
    p.Assert((await PlaytestUiElementOps.FindUi("inventory-panel")).Visible, "インベントリに戻る");

    #region Internal

    // ツリーや合算一覧の左端を隠さないよう、静止画の撮影中だけ操作ログを外す
    // Hide the action overlay during still captures so the tree and totals remain readable
    async UniTask CaptureScreen(string name)
    {
        var overlay = Object.FindFirstObjectByType<PlaytestOverlayView>();
        overlay.enabled = false;
        try
        {
            await UniTask.DelayFrame(1);
            await p.Screenshot(name);
        }
        finally
        {
            overlay.enabled = true;
        }
    }

    VisualElement Root() => GameUiRoot.Instance.GetRootElement();

    VisualElement Card(MaterialKey material) => Root().Q($"plan-node-{material.ToNodeKey()}");

    bool Shown(VisualElement element) => element != null && element.resolvedStyle.display != DisplayStyle.None && element.worldBound.width > 0f;

    bool TutorialVisible() => Shown(Root().Q(className: "current-challenge-hud")) && Shown(Root().Q("tutorial-highlight-label"));

    #endregion
});
