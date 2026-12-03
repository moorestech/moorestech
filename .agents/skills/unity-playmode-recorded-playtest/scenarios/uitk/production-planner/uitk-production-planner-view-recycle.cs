// 生産計画: 0件で「生産計画を開く」→酸素タンクを目標に足す→ゼオライトの再生の箱と台数の小数→再生の箱にモジュールを付けて動かす→合算一覧・ツリー→開き直しても目標は増えず再生の位置とモジュールが残る
// Production planner: "Open production plan" with no plans -> add oxygen tanks -> zeolite regeneration box and short decimals -> set a module on and move the regeneration box -> merged list and tree -> reopening adds no target and keeps its position and module
using System;
using System.Linq;
using Client.Game.InGame.Context;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Game.InGame.UI.UIState;
using Client.Playtest;
using Client.Playtest.Input;
using Client.Playtest.Operations;
using Client.Ui.Foundation.Text;
using VContainer;
using Core.Master;
using Cysharp.Threading.Tasks;
using Game.Context;
using Game.UnlockState;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

// v8（ピン 9d349f90）の品目と機械レシピ。酸素は空気タンク＋ゼオライト2→酸素タンク＋使用済み2、再生（石炭版）は使用済み5＋石炭→ゼオライト5
// v8 (pin 9d349f90) items and machine recipes: oxygen uses air tank + 2 zeolite -> oxygen tank + 2 spent; coal regen turns 5 spent + coal into 5 zeolite
var oxygenTank = Guid.Parse("019e06db-bdad-745a-af33-fc1a063a2c5c");
var airTank = Guid.Parse("019e06db-dbb8-7524-a83d-5b895be8d70b");
var zeolite = Guid.Parse("019e06dc-7e71-755a-b346-7a6d8089d28b");
var spentZeolite = Guid.Parse("019e06dc-a179-750d-963a-222a9ca449c0");
var coal = Guid.Parse("f882df45-5651-4aec-b871-a9f885a5f75f");
var oxygenRecipe = Guid.Parse("019e06ff-d6cf-73d7-b749-3e037468b165");
var newZeoliteRecipe = Guid.Parse("019e0717-40fb-73fc-abbf-570b8e5e5995");
var regenRecipe = Guid.Parse("019e071b-b53c-747b-af55-da721506c90f");
var speedModule = Guid.Parse("01a167f3-bd9a-72ec-8b7a-cd188d0d5272");
// 開幕演出がプレイヤーを移すため、演出を終えて足場に立たせてから録画を始める
// Finish the opening sequence before placing the player on the scaffold and starting the recording
await Client.Playtest.Operations.Ui.PlaytestSkitOps.SkipOpeningSkitUntilLeftStory(4, 5f);
PlaytestSetup.SetMapObjectsVisible(false);
await PlaytestSetup.SetupDebugEnvironment(new PlaytestEnvironmentConfig());
return PlaytestRunner.Run("uitk-production-planner-view-recycle", new PlaytestRunOptions { Record = true }, async p =>
{
    await p.Until(() => 0f < Time.timeScale, 10f, "Recorderの初回フレーム取得でtimeScaleが戻る");

    SemanticInput.KeyDown(Key.F12);
    await UniTask.DelayFrame(3);
    var keyReached = Keyboard.current.f12Key.isPressed;
    SemanticInput.KeyUp(Key.F12);
    await UniTask.DelayFrame(3);
    p.Assert(keyReached && !Keyboard.current.f12Key.isPressed, "注入したキーの押下と解放が届く");
    await p.ExitToGameScreen();
    await p.Until(() => Mathf.Abs(p.PlayerPosition.y - PlaytestSetup.GroundTopY) < 0.2f, 10f, "アバターが撮影用の足場に着地する");
    // 日本語の表示を実測し、共有の言語設定への保存を避ける
    // Apply Japanese for these observations without saving to shared preferences.
    var applyLanguage = typeof(Client.Localization.Localize).GetMethod("TryApplyLanguage", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
    p.Assert((bool)applyLanguage.Invoke(null, new object[] { "japanese", Client.Localization.LanguageOrigin.Unchosen }), "録画中だけ日本語を表示する");
    var store = ClientDIContext.DIContainer.DIContainerResolver.Resolve<ClientProductionPlanStore>();

    // 酸素とゼオライトの機械・レシピ・品目を解放する（解放はクライアントへイベントで届く）
    // Unlock the oxygen and zeolite machines, recipes and items (unlocks reach the client as events)
    await p.RunOnServer("酸素とゼオライトの系列を解放する", () =>
    {
        var unlock = ServerContext.GetService<IGameUnlockStateDataController>();
        foreach (var recipe in new[] { oxygenRecipe, newZeoliteRecipe, regenRecipe })
        {
            unlock.UnlockMachineRecipe(recipe);
            unlock.UnlockBlock(MasterHolder.MachineRecipesMaster.MachineRecipes.Data.First(r => r.MachineRecipeGuid == recipe).BlockGuid);
        }
        foreach (var item in new[] { oxygenTank, airTank, zeolite, spentZeolite, coal, speedModule }) unlock.UnlockItem(MasterHolder.ItemMaster.GetItemId(item));
        unlock.UnlockItem(PlaytestItemOps.ResolveItemId("砕いた石材"));
    });
    var clientUnlock = ClientDIContext.DIContainer.DIContainerResolver.Resolve<IGameUnlockStateData>();
    await p.Until(() => clientUnlock.MachineRecipeUnlockStateInfos.TryGetValue(regenRecipe, out var info) && info.IsUnlocked, 10f, "再生レシピの解放がクライアントへ届く");
    await p.Until(() => clientUnlock.ItemUnlockStateInfos.TryGetValue(MasterHolder.ItemMaster.GetItemId(speedModule), out var info) && info.IsUnlocked, 10f, "速度モジュールの解放がクライアントへ届く");

    p.Note("品目を選ばずに生産計画を開く（0件）");
    await p.PressKey(Key.Tab);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 15f);
    await p.ClickUi("recipe-viewer-open-plan");
    await p.WaitUiState(UIStateEnum.ProductionPlanner, 10f);
    await p.Until(() => Shown("production-planner-no-plan"), 10f, "計画がないときの案内が出る");
    p.Assert(store.Plans.Value.Count == 0, "開いただけでは計画を作らない");
    await p.ScreenshotWithoutOverlay("01-empty");
    await p.PressKey(Key.Escape);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 10f);

    p.Note("酸素タンクを目標に足し、ゼオライトの再生の箱を見る");
    var itemCell = $"item-list-cell-{MasterHolder.ItemMaster.GetItemId(oxygenTank).AsPrimitive()}";
    await PlaytestUiElementOps.ScrollDownUntilUiElementIsClickable(itemCell, "item-list-scroll", 15f);
    await p.ClickUi(itemCell);
    await p.ClickUi("recipe-viewer-add-to-plan");
    await p.WaitUiState(UIStateEnum.ProductionPlanner, 10f);
    await p.Until(() => store.Plans.Value.Count == 1 && store.Plans.Value[0].Targets.Count == 1, 10f, "サーバーから計画が 1 件戻る");
    var regenProcess = ProcessKey.Regeneration(MaterialKey.Item(zeolite), regenRecipe);
    var regenKey = regenProcess.ToNodeKey();
    await ShowGraph();
    var standardKey = MaterialKey.Item(zeolite).ToNodeKey();
    var badge = Card(regenKey).Q<LocalizedLabel>(className: "plan-node-card__recycled").SourceText;
    p.Assert(badge == "再生", "再生の箱に「再生」の札が出る");
    var count = Card(regenKey).Q<LocalizedLabel>(className: "plan-node-card__count").SourceText;
    p.Assert(count == "2台（1.01）", $"再生 4 回/分 × 301 ティック ÷ 1200 = 1.0033… は「2台（1.01）」と出る（実際: {count}）");
    p.Assert(Card(standardKey).Q<LocalizedLabel>(className: "plan-node-card__per-minute").SourceText.StartsWith("20/"), "ゼオライトは再生分を合わせ毎分20");
    var spentCard = Card(MaterialKey.Item(spentZeolite).ToNodeKey());
    p.Assert(spentCard.Q(className: "plan-node-card__surplus") == null, "使用済みゼオライトに余剰が出ない");
    var warning = spentCard.Q<LocalizedLabel>(className: "plan-node-card__cycle");
    var wrapped = warning.MeasureTextSize(warning.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
    p.Assert(warning.MeasureSingleLineWidth() > warning.contentRect.width && wrapped.x <= warning.contentRect.width + 1f, $"循環の説明が折り返して欄内に収まる（描画 {wrapped}、欄幅 {warning.contentRect.width}）");
    p.Assert(!spentCard.worldBound.Overlaps(Card(MaterialKey.Item(coal).ToNodeKey()).worldBound) && !Card(standardKey).worldBound.Overlaps(Card(MaterialKey.Item(airTank).ToNodeKey()).worldBound), $"同じ列の箱に重なりがない（使用済み {spentCard.worldBound}、石炭 {Card(MaterialKey.Item(coal).ToNodeKey()).worldBound}）");
    await p.ScreenshotWithoutOverlay("02-graph-regeneration");

    // 3. ゼオライトの通常の箱を押す → 候補ボタン「自動」
    // 3. Tap the standard zeolite box -> the "Auto" candidate button
    await p.ClickUi($"plan-node-{standardKey}");
    await p.UntilUiElement("production-planner-candidate-auto", 10f);
    p.Assert(Root().Q("production-planner-candidate-auto").Query<LocalizedLabel>().ToList().Any(label => label.SourceText == "自動"), "候補のボタンに「自動」と表示する");
    var candidate = Root().Q("production-planner-candidate-0");
    var formula = candidate.Q<LocalizedLabel>(className: "plan-side__candidate-formula");
    formula.selection.isSelectable = true;
    formula.selection.cursorIndex = 0;
    var first = formula.LocalToWorld(formula.selection.cursorPosition);
    formula.selection.cursorIndex = formula.text.Length;
    var last = formula.LocalToWorld(formula.selection.cursorPosition);
    formula.selection.isSelectable = false;
    var viewport = candidate.GetFirstAncestorOfType<ScrollView>().contentViewport.worldBound;
    p.Assert(formula.SourceText == "使用済みゼオライト × 5 + 石炭 × 1 → ゼオライト × 5" && first.y < last.y && candidate.worldBound.Contains(first) && candidate.worldBound.Contains(last) && viewport.Contains(first) && viewport.Contains(last), $"候補式の先頭と生成量が枠内に折り返される（{formula.SourceText}、先頭 {first}、末尾 {last}、候補 {candidate.worldBound}、表示域 {viewport}）");
    await p.ScreenshotWithoutOverlay("03-process-settings");

    // 3b. 再生の箱を押す → モジュールの枠だけの設定。枠 0 を押してモジュールを付け、箱を左ドラッグで動かす
    // 3b. Tap the regeneration box -> module-only settings; press slot 0 to set a module, then left-drag the box
    p.Note("再生の箱にモジュールを付けて動かす");
    await p.ClickUi($"plan-node-{regenKey}");
    await p.Until(() => Shown("production-planner-process-recycled"), 10f, "再生の設定が出る");
    p.Assert(Root().Query(className: "plan-side__module-slot").ToList().Count == 4, "再生の機械にモジュール枠が4つある");
    p.Assert(Root().Q("production-planner-candidate-auto") == null, "再生の設定に作り方の候補は出ない");
    await p.ClickUi("production-planner-module-0");
    await p.Until(() => store.Plans.Value[0].ModulesOf(regenProcess).FirstOrDefault() == speedModule, 10f, "再生のモジュールが計画に保存される");
    await p.HoverUi($"plan-node-{regenKey}");
    var regenStart = Root().Q($"plan-node-{regenKey}").worldBound.center;
    SemanticInput.MouseButtonDown(0);
    await UniTask.DelayFrame(3);
    await SemanticInput.MouseGlideTo(SemanticInput.CurrentMousePosition() + new Vector2(0f, -160f), 0.5f);
    await UniTask.DelayFrame(3);
    SemanticInput.MouseButtonUp(0);
    await p.WaitSeconds(0.5f);
    await p.Until(() => store.Plans.Value[0].TryGetNodePosition(regenProcess, out _), 10f, "再生の箱の位置が計画に保存される");
    p.Assert(!store.Plans.Value[0].TryGetNodePosition(ProcessKey.Standard(MaterialKey.Item(zeolite)), out _), "ゼオライトの通常の箱の位置には書かない");
    var regenMoved = Root().Q($"plan-node-{regenKey}").worldBound.center;
    p.Assert(regenMoved.y > regenStart.y + 40f, "再描画後も再生の箱が下へ動いた位置に残る");
    // 開き直しで視点が戻っても比べられるよう、ゼオライトの通常の箱からの相対位置を控える
    // Keep the offset from the standard zeolite box so it compares even if reopening resets the view
    var regenOffset = regenMoved - Card(standardKey).worldBound.center;
    p.Note($"再生の箱: {regenStart} → {regenMoved}");
    var moduleCount = Card(regenKey).Q<LocalizedLabel>(className: "plan-node-card__count").SourceText;
    p.Assert(moduleCount == "1台（0.8）", $"速度モジュールを付けると必要台数が「1台（0.8）」になる（実際 {moduleCount}）");
    await p.ScreenshotWithoutOverlay("03b-regeneration-settings");

    p.Note("合算一覧とツリー");
    await p.ClickUi("production-planner-tab-merged");
    await p.Until(() => Shown("production-planner-merged-total"), 5f, "合算一覧が出る");
    p.Assert(HasBadge("plan-table__row"), "合算一覧に再生の行がある");
    await p.ScreenshotWithoutOverlay("04-merged");
    await p.ClickUi("production-planner-tab-tree");
    await p.Until(() => Shown("production-planner-tree-rows"), 5f, "ツリーが出る");
    p.Assert(HasBadge("plan-tree__row"), "ツリーに再生の行がある");
    await p.ScreenshotWithoutOverlay("05-tree");

    p.Note("開き直しても目標は増えない");
    await p.PressKey(Key.Escape);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 10f);
    await p.ClickUi("recipe-viewer-open-plan");
    await p.WaitUiState(UIStateEnum.ProductionPlanner, 10f);
    p.Assert(store.Plans.Value.Count == 1 && store.Plans.Value[0].Targets.Count == 1, "見るだけの入口は目標を足さない");
    await p.ClickUi("production-planner-tab-graph");
    await ShowGraph();
    p.Assert(store.Plans.Value[0].TryGetNodePosition(regenProcess, out _) && store.Plans.Value[0].ModulesOf(regenProcess).FirstOrDefault() == speedModule, "開き直しても再生の位置とモジュールが残る");
    var reopenedOffset = Root().Q($"plan-node-{regenKey}").worldBound.center - Card(standardKey).worldBound.center;
    p.Assert(Vector2.Distance(reopenedOffset, regenOffset) < 2f, $"開き直しても再生の箱は動かした位置に出る（相対 {regenOffset} → {reopenedOffset}）");
    await p.ScreenshotWithoutOverlay("06-reopen");
    await p.PressKey(Key.Escape);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 10f);
    #region Internal

    async UniTask ShowGraph()
    {
        await p.HoverUi("production-planner-viewport");
        SemanticInput.MouseWheel(-12f);
        await p.WaitSeconds(0.5f);
        await p.HoverUi($"plan-node-{MaterialKey.Item(spentZeolite).ToNodeKey()}");
        SemanticInput.MouseWheel(8f);
        await p.WaitSeconds(0.5f);
        await p.UntilUiElement($"plan-node-{regenKey}", 10f);
    }


    bool HasBadge(string rowClass) => Root().Query(className: rowClass).ToList().SelectMany(row => row.Query<LocalizedLabel>().ToList()).Any(label => label.SourceText == badge);
    bool Shown(string name) => Root().Q(name) is VisualElement element && element.resolvedStyle.display != DisplayStyle.None && element.worldBound.width > 0f;
    VisualElement Card(string key) => Root().Q($"plan-node-{key}");
    VisualElement Root() => Client.Ui.Foundation.Root.GameUiRoot.Instance.GetRootElement();
    #endregion
});
