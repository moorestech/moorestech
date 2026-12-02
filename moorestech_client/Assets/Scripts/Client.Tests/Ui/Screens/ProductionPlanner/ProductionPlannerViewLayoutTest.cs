using Client.Ui.Components.Controls;
using Client.Ui.State.ProductionPlanner.ViewModel;
using System.Linq;
using Client.Tests.Ui.TestDoubles;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Ui.Content;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Foundation.Stage;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.State.ProductionPlanner;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Kit = Client.Tests.Ui.Screens.ProductionPlanner.ProductionPlannerScreenTestKit;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    public class ProductionPlannerViewLayoutTest : ScreenTestHost
    {
        private Texture2D _texture;
        private ProductionPlannerView _view;
        private RecordingProductionPlannerCommands _commands;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            var content = Kit.LoadMasterAndContent(_texture);
            _commands = new RecordingProductionPlannerCommands();
            _view = new ProductionPlannerView(_commands, new ProductionMaterialPresenter(content), new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f)));
            _view.Render(Kit.OreChainPlan(ProductionPlannerTab.Graph, false));
            _view.SetShown(true);
            UiLayerStack.Build(rootVisualElement).GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(_view);
            simulate.FrameUpdate();
            simulate.FrameUpdate();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_texture);
        }

        [Test]
        public void 舞台いっぱいに上の帯とタブと右の列が出る()
        {
            var panel = _view.Q("production-planner-panel");
            var stage = panel.parent.parent.worldBound;
            Assert.AreEqual(stage.width, panel.worldBound.width, 1f, "左右いっぱい");
            Assert.IsNotNull(_view.Q("production-planner-tab-graph"));
            Assert.IsNotNull(_view.Q("production-planner-tab-merged"));
            Assert.IsNotNull(_view.Q("production-planner-tab-tree"));
            Assert.IsNotNull(_view.Q("production-planner-tab-raw"));
            Assert.Greater(_view.TabContent(ProductionPlannerTab.Graph).worldBound.width, _view.SideColumn.worldBound.width * 2f, "左の大部分がタブの中身");
        }

        [Test]
        public void 閉じる両操作を上の帯に表示して動力帯を空ける()
        {
            var hint = _view.Q<Label>(className: "production-planner__close-hint");
            StringAssert.EndsWith("Esc or right-click to close", hint.text);
            Assert.Less(hint.worldBound.yMax, _view.GraphFooter.worldBound.yMin);
        }

        [Test]
        public void 長い自動ベルト名がスクロールバーの手前で折り返しクリックできる()
        {
            var materials = new ProductionMaterialPresenter(Kit.LoadMasterAndContent(_texture));
            _view.AddSection(new Client.Ui.Screens.ProductionPlanner.Side.BeltChoiceSection(_view.SideColumn, _commands, materials));
            _view.Render(Kit.FullSideColumn());
            var button = _view.Q<FormButton>("production-planner-belt-auto");
            var scroll = (GameScrollView)_view.SideColumn;
            scroll.Add(new VisualElement { style = { height = 1000, flexShrink = 0 } });
            simulate.FrameUpdate();
            button.SetLabel(Client.Ui.State.Text.UiText.FromVerbatim("Auto"));
            simulate.FrameUpdate();
            simulate.FrameUpdate();
            var singleLine = button.worldBound.height;
            button.SetLabel(Client.Ui.State.Text.UiText.FromVerbatim("Auto (High capacity conveyor belt with reinforced long distance transport rollers)"));
            simulate.FrameUpdate();
            simulate.FrameUpdate();
            var text = button.Q<Label>();
            Assert.Greater(button.worldBound.height, singleLine);
            Assert.LessOrEqual(text.worldBound.xMax, scroll.verticalScroller.worldBound.xMin);
            Assert.LessOrEqual(text.worldBound.yMax, button.worldBound.yMax);
            simulate.Click(button.worldBound.center);
            CollectionAssert.Contains(_commands.Issued.ToList(), "belt:AutoBeltChoice");
        }

        [Test]
        public void タブを押すとコマンドへ渡る()
        {
            ClickTab("production-planner-tab-tree");
            CollectionAssert.Contains(_commands.Issued.ToList(), "selectTab:Tree");

            #region Internal

            // 押し方は ModeSwitchTest と同じ（選択肢の Button の中心をクリック）
            // Pressed the same way as ModeSwitchTest (click the option Button's center)
            void ClickTab(string testid)
            {
                simulate.Click(_view.Q<Button>(testid).worldBound.center);
                simulate.FrameUpdate();
            }

            #endregion
        }

        [Test]
        public void 長い名前の計画が上限まであっても一覧の末尾を押せて現在名と選択印が合う()
        {
            var model = Kit.OreChainPlan(ProductionPlannerTab.Graph, false);
            var plans = Enumerable.Range(0, global::Game.ProductionPlan.ProductionPlanValidator.MaxPlans)
                .Select(i => new PlanListEntry(System.Guid.NewGuid(), i.ToString("D2").PadRight(global::Game.ProductionPlan.ProductionPlanValidator.MaxNameLength, '長'), i == 0)).ToArray();
            _view.Render(new ProductionPlannerViewModel(plans, model.Plan, model.Tab));
            var selector = _view.Q<FormButton>("production-planner-plan-select");
            Assert.IsNotNull(selector);
            simulate.FrameUpdate();
            simulate.Click(selector.worldBound.center);
            simulate.FrameUpdate();
            var list = _view.Q<GameScrollView>("production-planner-plans");
            var last = plans.Last();
            var button = list.Q<FormButton>($"production-planner-plan-{last.PlanGuid}");
            Assert.IsTrue(list.Q<FormButton>($"production-planner-plan-{plans[0].PlanGuid}").ClassListContains(FormButton.FilledUssClassName));
            simulate.ScrollWheel(new Vector2(0f, plans.Length * WheelEvent.scrollDeltaPerTick), list.contentViewport.worldBound.center);
            simulate.FrameUpdate();
            Assert.IsTrue(list.contentViewport.worldBound.Contains(button.worldBound.center));
            simulate.Click(button.worldBound.center);
            CollectionAssert.Contains(_commands.Issued.ToList(), $"selectPlan:{last.PlanGuid}");
            var updated = plans.Select(plan => new PlanListEntry(plan.PlanGuid, plan.Name, plan.PlanGuid == last.PlanGuid)).ToArray();
            _view.Render(new ProductionPlannerViewModel(updated, model.Plan, model.Tab));
            Assert.AreEqual(last.Name, selector.Q<Label>().text);
            simulate.FrameUpdate();
            simulate.Click(selector.worldBound.center);
            simulate.FrameUpdate();
            Assert.IsTrue(list.Q<FormButton>($"production-planner-plan-{last.PlanGuid}").ClassListContains(FormButton.FilledUssClassName));
        }

    }
}
