using System.Linq;
using Client.Tests.Ui.TestDoubles;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Foundation.Stage;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Tables;
using Client.Ui.State.ProductionPlanner;
using NUnit.Framework;
using UnityEngine;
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
            Assert.Greater(_view.Query(className: "plan-table__power").ToList().Count(e => e.resolvedStyle.display == DisplayStyle.Flex), 0);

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

        private void Render(ProductionPlannerTab tab, bool showPower)
        {
            _view.Render(Kit.OreChainPlan(tab, showPower));
            simulate.FrameUpdate();
            simulate.FrameUpdate();
        }
    }
}
