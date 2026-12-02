using System.Linq;
using Client.Tests.Ui.TestDoubles;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Foundation.Stage;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Side;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.ViewModel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Kit = Client.Tests.Ui.Screens.ProductionPlanner.ProductionPlannerScreenTestKit;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    public class ProductionPlannerSideColumnTest : ScreenTestHost
    {
        private Texture2D _texture;
        private RecordingProductionPlannerCommands _commands;
        private ProductionPlannerView _view;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            var materials = new ProductionMaterialPresenter(Kit.LoadMasterAndContent(_texture));
            var cursor = new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f));
            _commands = new RecordingProductionPlannerCommands();
            _view = new ProductionPlannerView(_commands, materials, cursor);
            _view.AddSection(new TargetListSection(_view.SideColumn, _commands, materials, cursor));
            _view.AddSection(new BeltChoiceSection(_view.SideColumn, _commands, materials));
            _view.AddSection(new ProcessSettingsSection(_view.SideColumn, _commands, materials, cursor));
            _view.SetShown(true);
            UiLayerStack.Build(rootVisualElement).GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(_view);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_texture);
        }

        [Test]
        public void 目標の行に入力と外すボタンがあり追加は画面の中の一覧から選ぶ()
        {
            Render(Kit.OreChainPlan(ProductionPlannerTab.Graph, false));
            Assert.AreEqual(1, _view.Query(className: "plan-side__target-row").ToList().Count);
            Assert.AreEqual(DisplayStyle.None, _view.Q("production-planner-target-picker").resolvedStyle.display, "一覧は「＋目標を追加」を押すまで閉じている");

            // 「＋目標を追加」で一覧が開き、行を押すとその品目を足して閉じる
            // "+ Add target" opens the list; pressing a row adds that item and closes it
            Submit("production-planner-target-add");
            Assert.AreEqual(DisplayStyle.Flex, _view.Q("production-planner-target-picker").resolvedStyle.display);
            var row = _view.Q(className: "plan-side__picker-row");
            Assert.IsNotNull(row, "Kit の解放済みで機械で作れる品目が並ぶ");
            Submit(row.name);
            Assert.IsTrue(_commands.Issued.Any(c => c.StartsWith("addTarget:")));
            Assert.AreEqual(DisplayStyle.None, _view.Q("production-planner-target-picker").resolvedStyle.display);

            Submit(_view.Q(className: "plan-side__target-remove").name);
            Assert.IsTrue(_commands.Issued.Any(c => c.StartsWith("removeTarget:")));
        }

        [Test]
        public void 工程を押していなければ設定は出ず押すと候補と止める切り替えが出る()
        {
            Render(Kit.OreChainPlan(ProductionPlannerTab.Graph, false));
            Assert.AreEqual(DisplayStyle.None, _view.Q("production-planner-process").resolvedStyle.display);

            Render(Kit.OreChainPlanWithSelectedTarget());
            Assert.AreEqual(DisplayStyle.Flex, _view.Q("production-planner-process").resolvedStyle.display);
            // Kit の炉は 1 種なので「自動」の行＋候補 1 つ
            // The kit has one furnace, so the "Auto" row plus one candidate
            var candidates = _view.Query(className: "plan-side__candidate").ToList();
            Assert.AreEqual(2, candidates.Count);
            Assert.AreEqual("production-planner-candidate-auto", candidates[0].name);
            Assert.IsNotNull(candidates[1].Q(className: "plan-side__candidate-icon"), "候補に機械のアイコン");
            Submit("production-planner-candidate-0");
            Assert.IsTrue(_commands.Issued.Any(c => c.StartsWith("choose:") && c.EndsWith(":RecipeProcess")), "先頭の候補も手動で固定できる");
            Submit("production-planner-stop-here");
            Assert.IsTrue(_commands.Issued.Any(c => c.StartsWith("endpoint:") && c.EndsWith(":Supply")));
        }

        private void Render(ProductionPlannerViewModel vm)
        {
            _view.Render(vm);
            simulate.FrameUpdate();
            simulate.FrameUpdate();
        }

        // 押し方は FormButtonTest と同じ（中心をクリック）
        // Pressed the same way as FormButtonTest (click the center)
        private void Submit(string testid)
        {
            simulate.Click(_view.Q(testid).worldBound.center);
            simulate.FrameUpdate();
        }
    }
}
