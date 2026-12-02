using System.Linq;
using Client.Tests.Ui.TestDoubles;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Foundation.Stage;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Graph;
using Client.Ui.Screens.ProductionPlanner.Tables;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Kit = Client.Tests.Ui.Screens.ProductionPlanner.ProductionPlannerScreenTestKit;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    public class ProductionPlannerTablesTest : ScreenTestHost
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
            _view.AddSection(new MergedListTabView(_view.TabContent(ProductionPlannerTab.MergedList), _commands, materials));
            _view.AddSection(new PlanTreeTabView(_view.TabContent(ProductionPlannerTab.Tree), _commands, materials));
            _view.AddSection(new RawMaterialTabView(_view.TabContent(ProductionPlannerTab.RawTable), materials));
            _view.SetShown(true);
            UiLayerStack.Build(rootVisualElement).GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(_view);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_texture);
        }

        [Test]
        public void 合算一覧は台数と素材名を大きく毎分を小さく機械はアイコンだけ()
        {
            Render(ProductionPlannerTab.MergedList, false);
            var row = _view.Query(className: "plan-table__row").First();
            var count = row.Q<Label>(className: "plan-table__count");
            var name = row.Q<Label>(className: "plan-table__name");
            var perMinute = row.Q<Label>(className: "plan-table__per-minute");
            Assert.Greater(count.resolvedStyle.fontSize, perMinute.resolvedStyle.fontSize);
            Assert.Greater(name.resolvedStyle.fontSize, perMinute.resolvedStyle.fontSize);
            Assert.IsNull(row.Q<Label>(className: "plan-table__machine-name"), "機械名の字は出さない");
            Assert.IsNotNull(row.Q(className: "plan-table__machine-icon"));
            Assert.IsTrue(_view.Q<Label>("production-planner-merged-total").text.Contains("4"));
        }

        [Test]
        public void 電力の列は電力も表示のときだけ出て押すとコマンドへ渡る()
        {
            Render(ProductionPlannerTab.MergedList, false);
            Assert.AreEqual(0, _view.Query(className: "plan-table__power").ToList().Count(e => e.resolvedStyle.display == DisplayStyle.Flex));
            Render(ProductionPlannerTab.MergedList, true);
            var visiblePower = _view.Query<Label>(className: "plan-table__power").ToList()
                .Where(label => label.resolvedStyle.display == DisplayStyle.Flex).Select(label => label.text);
            Assert.IsTrue(visiblePower.Any(text => text.EndsWith("60 W")));

            simulate.Click(_view.Q("production-planner-show-power").worldBound.center);
            simulate.FrameUpdate();
            CollectionAssert.Contains(_commands.Issued.ToList(), "setShowPower:False");
        }

        [Test]
        public void ツリーは字下げの深さで左の余白が増える()
        {
            Render(ProductionPlannerTab.Tree, false);
            var rows = _view.Query(className: "plan-tree__row").ToList();
            Assert.AreEqual(3, rows.Count);
            Assert.Less(rows[0].Q(className: "plan-tree__item").worldBound.x, rows[2].Q(className: "plan-tree__item").worldBound.x);
        }

        [Test]
        public void 原料表は採掘の素材だけを出す()
        {
            Render(ProductionPlannerTab.RawTable, false);
            Assert.AreEqual(1, _view.Query(className: "plan-raw__row").ToList().Count);
        }

        [Test]
        public void ツリーは循環する行と上限で打ち切った理由を表示する()
        {
            var vm = Kit.OreChainPlan(ProductionPlannerTab.Tree, false);
            var baseContext = ((PlanReadyState)vm.Plan).Context;
            var baseResult = baseContext.Result;
            var edge = baseResult.Edges.Single(input => input.To.Equals(baseResult.Processes.Single(process => process.IsTarget).Process.Material));
            // 既知素材の閉路を作り、ルートの入力を増やして表示上限も越える
            // Close a loop using known materials and repeat the root input to exceed the display limit
            var loop = new PlanEdge(edge.To, edge.From, edge.PerMinute, PlanEdgeKind.Input, edge.Belt);
            var edges = baseResult.Edges.Append(loop).Concat(Enumerable.Repeat(edge, PlanTreeBuilder.MaxRows)).ToArray();
            var result = new ProductionPlanResult(baseResult.Status, baseResult.Processes, edges, baseResult.Power, baseResult.Belt);
            var context = new PlanContext(baseContext.Plan, result, baseContext.Catalog, false, default, false);
            LogAssert.Expect(LogType.Warning, $"[ProductionPlanner] tree truncated at {PlanTreeBuilder.MaxRows} rows");

            _view.Render(new ProductionPlannerViewModel(vm.Plans, new PlanReadyState(context), vm.Tab));
            simulate.FrameUpdate();

            Assert.AreEqual(PlanTreeBuilder.MaxRows, _view.Query(className: "plan-tree__row").ToList().Count);
            Assert.IsTrue(_view.Query<Label>(className: "plan-table__per-minute").ToList().Any(label => label.text.EndsWith("(loops back)")));
            StringAssert.EndsWith($"Only the first {PlanTreeBuilder.MaxRows} rows are shown", _view.Q<Label>(className: "plan-table__notice").text);
        }

        [TestCase(ProductionPlannerTab.MergedList)]
        [TestCase(ProductionPlannerTab.Graph)]
        public void 副産物だけで満たす目標に需要分の受取量と内訳を表示する(ProductionPlannerTab tab)
        {
            var vm = Kit.OreChainPlan(tab, false);
            var baseContext = ((PlanReadyState)vm.Plan).Context;
            var baseResult = baseContext.Result;
            var target = baseResult.Processes.Single(process => process.IsTarget);
            var producer = baseResult.Processes.First(process => !process.IsTarget);
            var coproduct = new ProcessResult(target.Process, 0d, 30d, 10d, 0d, ProcessPower.None, true);
            var byproductEdge = new PlanEdge(producer.Process.Material, target.Process.Material, 40d, PlanEdgeKind.Byproduct, NoBeltLoad.Instance);
            var processes = baseResult.Processes.Select(process => process.IsTarget ? coproduct : process).ToArray();
            var result = new ProductionPlanResult(baseResult.Status, processes, new[] { byproductEdge }, baseResult.Power, baseResult.Belt);
            var context = new PlanContext(baseContext.Plan, result, baseContext.Catalog, false, default, false);

            _view.Render(new ProductionPlannerViewModel(vm.Plans, new PlanReadyState(context), vm.Tab));
            simulate.FrameUpdate();

            var resultRow = tab == ProductionPlannerTab.MergedList
                ? _view.Query(className: "plan-table__row").First()
                : _view.Query(className: "plan-node-card--target").First();
            var labels = resultRow.Query<Label>().ToList();
            Assert.IsTrue(labels.Any(label => label.text.EndsWith("30/min")));
            Assert.IsTrue(labels.Any(label => label.text.EndsWith("30/min from by-products")));
        }

        private void Render(ProductionPlannerTab tab, bool showPower)
        {
            _view.Render(Kit.OreChainPlan(tab, showPower));
            simulate.FrameUpdate();
            simulate.FrameUpdate();
        }
    }
}
