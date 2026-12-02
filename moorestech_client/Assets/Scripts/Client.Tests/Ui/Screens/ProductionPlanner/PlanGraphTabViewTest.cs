using System.Linq;
using Client.Tests.Ui.TestDoubles;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Graph;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.ViewModel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Kit = Client.Tests.Ui.Screens.ProductionPlanner.ProductionPlannerScreenTestKit;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    public class PlanGraphTabViewTest : ScreenTestHost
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
            _view.AddSection(new PlanGraphTabView(_view.TabContent(ProductionPlannerTab.Graph), _commands, materials, cursor));
            _view.AddSection(new PlanPowerFooter(_view.GraphFooter));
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
        public void 箱に台数と素材名が出て矢印に毎分とベルト本数が出る()
        {
            var counts = _view.Query<Label>(className: "plan-node-card__count").ToList().Select(l => l.text).ToList();
            CollectionAssert.Contains(counts, "2 machines (2.0)");
            var edgeTexts = _view.Query<Label>(className: "plan-graph__edge-label-text").ToList().Select(l => l.text).ToList();
            Assert.IsTrue(edgeTexts.Any(t => t.Contains("15/min")), string.Join(" | ", edgeTexts));
        }

        [Test]
        public void 箱を押すとその工程を選ぶ()
        {
            var card = _view.Query(className: "plan-node-card").First();
            var center = card.worldBound.center;
            simulate.MouseDown(center, MouseButton.LeftMouse);
            simulate.MouseUp(center, MouseButton.LeftMouse);
            simulate.FrameUpdate();
            Assert.IsTrue(_commands.Issued.Any(r => r.StartsWith("selectProcess:")));
        }

        [Test]
        public void 下の帯に必要電力が出る()
        {
            var footer = _view.GraphFooter.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.IsTrue(footer.Any(t => t.Contains("150")), string.Join(" | ", footer));
        }
    }
}
