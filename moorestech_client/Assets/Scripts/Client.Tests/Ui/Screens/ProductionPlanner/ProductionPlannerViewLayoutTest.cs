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
        public void タブを押すとコマンドへ渡る()
        {
            ClickTab("production-planner-tab-tree");
            CollectionAssert.Contains(_commands.Issued.ToList(), "selectTab:Tree");
        }

        // 押し方は ModeSwitchTest と同じ（選択肢の Button の中心をクリック）
        // Pressed the same way as ModeSwitchTest (click the option Button's center)
        private void ClickTab(string testid)
        {
            simulate.Click(_view.Q<Button>(testid).worldBound.center);
            simulate.FrameUpdate();
        }
    }
}
