using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Tests.Ui.State.ProductionPlanner.Commands;
using Client.Tests.Ui.TestDoubles;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Foundation.Stage;
using Client.Ui.Foundation.Text;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Graph;
using Client.Ui.Screens.ProductionPlanner.Side;
using Client.Ui.Screens.ProductionPlanner.Tables;
using Client.Ui.State.Modal;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Core.Master;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Fixture = Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    public class RegenerationGraphTabViewTest : ScreenTestHost
    {
        private Texture2D _texture;
        private ProductionPlannerSession _session;
        private ProductionPlannerView _view;
        private FakeProductionPlanEditSender _sender;
        private ProductionCatalog _catalog;
        private ProductionPlanSnapshot _plan;
        private MaterialKey _material;
        private RegenerationProcessKey _regenKey;
        private Guid _moduleGuid;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            var materials = new ProductionMaterialPresenter(ProductionPlannerScreenTestKit.LoadMasterAndContent(_texture));
            var cursor = new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f));
            BuildPlan();
            _session = new ProductionPlannerSession();
            _session.SetShown(true);
            _sender = new FakeProductionPlanEditSender();
            var store = new ClientProductionPlanStore();
            store.Apply(new[] { ProductionPlanWireWriter.ToWire(_plan) });
            var list = new ProductionPlannerPlanListCommands(store, _session, _sender, new ModalRequestService(), Toaster);
            var commands = new ProductionPlannerCommands(store, _session, _sender, list, new ProductionPlannerScreenTestKit.FixedCatalogLookup(_catalog), Toaster);
            _view = new ProductionPlannerView(commands, materials, cursor);
            _view.AddSection(new PlanGraphTabView(_view.TabContent(ProductionPlannerTab.Graph), commands, materials, cursor));
            _view.AddSection(new MergedListTabView(_view.TabContent(ProductionPlannerTab.MergedList), commands, materials));
            _view.AddSection(new PlanTreeTabView(_view.TabContent(ProductionPlannerTab.Tree), commands, materials));
            _view.AddSection(new ProcessSettingsSection(_view.SideColumn, commands, materials, cursor));
            _view.Render(ViewModel(null, ProductionPlannerTab.Graph));
            _view.SetShown(true);
            UiLayerStack.Build(rootVisualElement).GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(_view);
            simulate.FrameUpdate();
            simulate.FrameUpdate();

            // 目標の周りに並ぶ依存工程も画面内に収める
            // Zoom out to include the dependency processes around the target.
            var viewport = _view.Q("production-planner-viewport");
            simulate.ScrollWheel(new Vector2(0f, 12f * WheelEvent.scrollDeltaPerTick), viewport.worldBound.center);
            simulate.FrameUpdate();
            var center = _view.Q($"plan-node-{_regenKey.ToNodeKey()}").worldBound.center;
            Assert.IsTrue(viewport.worldBound.Contains(center), $"再生の箱 {center} はビューポート {viewport.worldBound} の内側にある");

            #region Internal

            void BuildPlan()
            {
                // 先頭3品目: 使用済み・素材・目標。目標1回で素材2個を使用済みにし、再生は使用済み2個→素材2個。素材は採掘もできる
                // First three items: spent, material, target; one target craft spends 2 material, regen turns 2 spent into 2 material, the material is also mined
                var items = MasterHolder.ItemMaster.GetItemAllIds().Take(3).Select(MasterHolder.ItemMaster.GetItemGuid).ToArray();
                var blocks = MasterHolder.BlockMaster.Blocks.Data.Take(3).Select(b => b.BlockGuid).ToArray();
                var spent = MaterialKey.Item(items[0]);
                _material = MaterialKey.Item(items[1]);
                var target = MaterialKey.Item(items[2]);
                var regenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b201");
                _regenKey = ProcessKey.Regeneration(_material, regenRecipe);
                var recipes = new[]
                {
                    Fixture.BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b202"), Machine(blocks[2], 30, 0), 2, new[] { Fixture.Amount(_material, 2) }, new[] { Fixture.Amount(target, 1), Fixture.Amount(spent, 2) }),
                    Fixture.BuildRecipe(regenRecipe, Machine(blocks[1], 40, 2), 2, new[] { Fixture.Amount(spent, 2) }, new[] { Fixture.Amount(_material, 2) }),
                };
                var speed = MasterHolder.ItemMaster.Items.Modules.Single(module => module.Name == "TestSpeedModule");
                _moduleGuid = speed.ItemGuid;
                var modules = new[] { new ProductionModule(MasterHolder.ItemMaster.GetItemId(_moduleGuid), speed, 1) };
                _catalog = new ProductionCatalog(recipes, new[] { new ProductionSource(Machine(blocks[0], 50, 0), _material, 60) }, new[] { new ProductionBelt(blocks[0], 0, 120) }, modules, 1, new HashSet<Guid>(items));
                _plan = new ProductionPlanSnapshot(ProductionPlannerScreenTestKit.PlanGuid, "Regen", new[] { new PlanTarget(target.Guid, 30) }, AutoBeltChoice.Instance, Array.Empty<PlanStandardProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());

                ProductionMachine Machine(Guid blockGuid, double watts, int slots) => new(blockGuid, MasterHolder.BlockMaster.GetBlockId(blockGuid), 0, new ElectricPowerSpec(watts), slots, false);
            }

            #endregion
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_texture);
        }

        [Test]
        public void 再生の箱に札が出て素材の箱の毎分は再生分を含む()
        {
            var regen = _view.Q($"plan-node-{_regenKey.ToNodeKey()}");
            Assert.IsNotNull(regen);
            Assert.IsNotNull(regen.Q<Label>(className: "plan-node-card__recycled"));
            var standard = _view.Q($"plan-node-{_material.ToNodeKey()}");
            Assert.IsNull(standard.Q<Label>(className: "plan-node-card__recycled"));
            var rates = standard.Query<Label>(className: "plan-node-card__per-minute").ToList().Select(l => l.text).ToList();
            Assert.IsTrue(rates.Any(t => t.EndsWith("60/min")), "掘る 0 ＋ 再生 60");
        }

        [Test]
        public void 再生の箱を押すとモジュールだけの設定が開く()
        {
            var center = _view.Q($"plan-node-{_regenKey.ToNodeKey()}").worldBound.center;
            simulate.MouseDown(center, MouseButton.LeftMouse);
            simulate.MouseUp(center, MouseButton.LeftMouse);
            simulate.FrameUpdate();
            Assert.IsTrue(_session.TryGetSelectedProcessKey(out var selected));
            Assert.AreEqual(_regenKey, selected);

            _view.Render(ViewModel(selected, ProductionPlannerTab.Graph));
            simulate.FrameUpdate();
            var process = _view.Q("production-planner-process");
            Assert.AreEqual(DisplayStyle.Flex, process.resolvedStyle.display);
            Assert.IsNotNull(process.Q("production-planner-process-recycled"));
            Assert.AreEqual(2, process.Query<Client.Ui.Components.Slots.SlotFrame>(className: "plan-side__module-slot").ToList().Count);
            Assert.IsNull(process.Q("production-planner-stop-here"), "再生では「計算しない」を出さない");
            Assert.IsNull(process.Q("production-planner-candidate-auto"), "再生では作り方を選ばない");
            Assert.IsTrue(_view.Q($"plan-node-{_regenKey.ToNodeKey()}").ClassListContains("plan-node-card--selected"));

            // 枠の操作は通常の素材設定と別に保存する
            // Slot changes are saved separately from standard material settings.
            simulate.Click(process.Q("production-planner-module-0").worldBound.center);
            var updated = _sender.Updates.Single();
            Assert.AreEqual(_moduleGuid, updated.ModulesOf(_regenKey)[0]);
            Assert.IsEmpty(updated.ModulesOf(ProcessKey.Standard(_material)));
        }

        [Test]
        public void 再生の箱を動かすと再生の工程キーで位置を送る()
        {
            var card = _view.Q($"plan-node-{_regenKey.ToNodeKey()}");
            var center = card.worldBound.center;
            var delta = new Vector2(30f, 20f);
            simulate.MouseDown(center, MouseButton.LeftMouse);
            simulate.MouseMove(center + delta);
            simulate.MouseUp(center + delta, MouseButton.LeftMouse);

            Assert.AreEqual(1, _sender.Updates.Count);
            Assert.IsTrue(_sender.Updates.Single().TryGetNodePosition(_regenKey, out _), "再生の箱の位置は再生の工程キーで保存する");
            Assert.IsFalse(_sender.Updates.Single().TryGetNodePosition(ProcessKey.Standard(_material), out _), "素材の通常の箱の位置には書かない");
        }

        [TestCase(ProductionPlannerTab.MergedList, "plan-table__row")]
        [TestCase(ProductionPlannerTab.Tree, "plan-tree__row")]
        public void 一覧とツリーの再生の札を押すと再生工程を選ぶ(ProductionPlannerTab tab, string rowClass)
        {
            _view.Render(ViewModel(null, tab));
            simulate.FrameUpdate();
            var rows = _view.Query(className: rowClass).ToList();
            var recycled = rows.Single(row => Rates(row).Any(label => label.WordsText == "Recycled"));
            // 合算では同素材の通常行、ツリーでは再生の枝の流量を確認する
            // Check the standard material row in the merged list and the regeneration branch in the tree.
            var rateRow = tab == ProductionPlannerTab.MergedList
                ? rows.Single(row => row != recycled && MaterialName(row) == MaterialName(recycled))
                : recycled;
            Assert.IsTrue(Rates(rateRow).Any(label => label.WordsText == "60/min"));
            simulate.Click(Rates(recycled).Single(label => label.WordsText == "Recycled").worldBound.center);
            Assert.IsTrue(_session.TryGetSelectedProcessKey(out var selected));
            Assert.AreEqual(_regenKey, selected);

            #region Internal

            static string MaterialName(VisualElement row) => row.Q<LocalizedLabel>(className: "plan-table__name").WordsText;
            static List<LocalizedLabel> Rates(VisualElement row) => row.Query<LocalizedLabel>(className: "plan-table__per-minute").ToList();

            #endregion
        }

        private ProductionPlannerViewModel ViewModel(ProcessKey selected, ProductionPlannerTab tab)
        {
            var context = new PlanContext(_plan, ProductionPlanCalculator.Calculate(_catalog, _plan), _catalog, selected, false);
            return new ProductionPlannerViewModel(new[] { new PlanListEntry(ProductionPlannerScreenTestKit.PlanGuid, "Regen", true) }, context, tab);
        }
    }
}
