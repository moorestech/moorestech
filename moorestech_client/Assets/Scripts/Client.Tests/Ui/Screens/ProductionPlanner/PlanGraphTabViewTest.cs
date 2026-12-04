using System.Linq;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.State.ProductionPlanner.Commands;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Tests.Ui.TestDoubles;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Foundation.Stage;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Graph;
using Client.Ui.State.Modal;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel.Graph;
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
        private ProductionPlannerSession _session;
        private FakeProductionPlanEditSender _sender;
        private PlanContext _context;
        private ProductionPlannerView _view;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            var materials = new ProductionMaterialPresenter(Kit.LoadMasterAndContent(_texture));
            var cursor = new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f));
            var vm = Kit.OreChainPlan(ProductionPlannerTab.Graph, false);
            _context = (PlanContext)vm.Plan;
            _session = new ProductionPlannerSession();
            _session.SetShown(true);
            _sender = new FakeProductionPlanEditSender();
            var store = new ClientProductionPlanStore();
            store.Apply(new[] { ProductionPlanWireWriter.ToWire(_context.Plan) });
            var list = new ProductionPlannerPlanListCommands(store, _session, _sender, new ModalRequestService(), Toaster);
            var commands = new ProductionPlannerCommands(store, _session, _sender, list, new FixedCatalogLookup(_context.Catalog), Toaster);
            _view = new ProductionPlannerView(commands, materials, cursor);
            _view.AddSection(new PlanGraphTabView(_view.TabContent(ProductionPlannerTab.Graph), commands, materials, cursor));
            _view.AddSection(new PlanPowerFooter(_view.GraphFooter));
            _view.Render(vm);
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
            CollectionAssert.Contains(counts, "3 machines (2.01)");
            Assert.AreEqual(3, _view.Query<Label>(className: "plan-node-card__name").ToList().Count);
            Assert.AreEqual(3, _view.Query<Label>(className: "plan-node-card__machine-name").ToList().Count);
            var edgeTexts = _view.Query<Label>(className: "plan-graph__edge-label-text").ToList().Select(l => l.text).ToList();
            Assert.IsTrue(edgeTexts.Any(t => t.EndsWith("15/min")));
            Assert.IsTrue(edgeTexts.Any(t => t.EndsWith("1 belts")));
        }

        [Test]
        public void 矢印の毎分量とベルト本数は重ならず一行ずつ読める()
        {
            var viewport = _view.Q("production-planner-viewport");
            var canvas = viewport.Q("production-planner-canvas");
            Assert.AreEqual(Vector3.one, canvas.style.scale.value.value);

            var badges = viewport.Query(className: "plan-graph__edge-label").ToList();
            Assert.IsNotEmpty(badges);
            foreach (var badge in badges)
            {
                var lines = badge.Query<Label>(className: "plan-graph__edge-label-text").ToList();
                Assert.AreEqual(2, lines.Count);
                foreach (var line in lines)
                {
                    var natural = line.MeasureTextSize(line.text, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                    Assert.Greater(natural.x, 0f);
                    Assert.GreaterOrEqual(line.contentRect.width + 1f, natural.x, line.text);
                    Assert.AreEqual(natural.y, line.layout.height, 1f, line.text);
                }

                Assert.LessOrEqual(lines[0].worldBound.yMax, lines[1].worldBound.yMin + 0.01f);
            }
        }

        [Test]
        public void 箱を押すとその工程を選ぶ()
        {
            var target = PlanGraphBuilder.Build(_context).Nodes.Single(n => n.Result.IsTarget);
            var center = _view.Q($"plan-node-{target.Key}").worldBound.center;
            simulate.MouseDown(center, MouseButton.LeftMouse);
            simulate.MouseUp(center, MouseButton.LeftMouse);
            simulate.FrameUpdate();
            Assert.IsTrue(_session.TryGetSelectedProcessKey(out var processKey));
            Assert.AreEqual(ProcessKey.Standard(target.Material), processKey);
        }

        [Test]
        public void 箱を選んだ後のドラッグは選択を保ちツリー座標を更新として送る()
        {
            var target = PlanGraphBuilder.Build(_context).Nodes.Single(n => n.Result.IsTarget);
            var cardName = $"plan-node-{target.Key}";
            var center = _view.Q(cardName).worldBound.center;
            simulate.MouseDown(center, MouseButton.LeftMouse);
            simulate.MouseUp(center, MouseButton.LeftMouse);
            _view.Render(Kit.OreChainPlanWithSelectedTarget());
            simulate.FrameUpdate();
            Assert.IsTrue(_view.Q(cardName).ClassListContains("plan-node-card--selected"));
            center = _view.Q(cardName).worldBound.center;
            var delta = new Vector2(30f, 20f);
            simulate.MouseDown(center, MouseButton.LeftMouse);
            simulate.MouseMove(center + delta);
            Assert.IsEmpty(_sender.Updates, "ドラッグ中は移動を送らない");
            simulate.MouseUp(center + delta, MouseButton.LeftMouse);

            Assert.AreEqual(1, _sender.Updates.Count, "解放時に移動を一度だけ送る");
            var sent = _sender.Updates.Single();
            Assert.AreEqual(_context.Plan.PlanGuid, sent.PlanGuid);
            Assert.IsTrue(sent.TryGetNodePosition(ProcessKey.Standard(target.Material), out var position));
            Assert.AreEqual(target.TreePosition + new Vector2(delta.x, -delta.y), position);
            Assert.IsTrue(_session.TryGetSelectedProcessKey(out var selected));
            Assert.AreEqual(ProcessKey.Standard(target.Material), selected);
        }

        [Test]
        public void 位置だけの確定では工程と搬送の表示を使い回す()
        {
            var viewport = _view.Q("production-planner-viewport");
            var target = PlanGraphBuilder.Build(_context).Nodes.Single(node => node.Result.IsTarget);
            var card = viewport.Q($"plan-node-{target.Key}");
            var edge = viewport.Q(className: "plan-graph__edge-label");
            var before = card.worldBound.center;
            var plan = _context.Plan;
            var saved = new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, plan.Belt, plan.StandardProcesses, plan.RegenerationSettings,
                new[] { new PlanNodePosition(ProcessKey.Standard(target.Material), target.TreePosition + new Vector2(-20f, 0f)) });
            var context = new PlanContext(saved, _context.Result, _context.Catalog, null, false);

            _view.Render(new ProductionPlannerViewModel(new[] { new PlanListEntry(plan.PlanGuid, plan.Name, true) }, context, ProductionPlannerTab.Graph));
            simulate.FrameUpdate();

            Assert.AreSame(card, viewport.Q(card.name));
            Assert.AreSame(edge, viewport.Q(className: "plan-graph__edge-label"));
            Assert.AreEqual(before.x - 20f, card.worldBound.center.x, 1f);
        }

        [Test]
        public void 下の帯に必要電力が出る()
        {
            var footer = _view.GraphFooter.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.IsTrue(footer.Any(t => t.EndsWith("Power 180 W")));
            Assert.IsTrue(footer.Any(t => t.EndsWith("Gear power: none")));
        }

        private sealed class FixedCatalogLookup : IProductionCatalogLookup
        {
            private readonly ProductionCatalog _catalog;

            public FixedCatalogLookup(ProductionCatalog catalog)
            {
                _catalog = catalog;
            }

            public ProductionCatalog GetCurrent() => _catalog;
        }
    }
}
