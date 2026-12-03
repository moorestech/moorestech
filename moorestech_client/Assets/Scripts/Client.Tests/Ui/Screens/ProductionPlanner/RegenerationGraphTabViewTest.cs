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
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Graph;
using Client.Ui.Screens.ProductionPlanner.Side;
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
using Kit = Client.Tests.Ui.Screens.ProductionPlanner.ProductionPlannerScreenTestKit;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// グラフの再生の箱に「再生」の札が出て、素材の箱の毎分に再生分が入り、再生の箱を押すとモジュールだけの設定が開き、動かすと位置を送ることを確かめる（L1）
    /// Verifies the regeneration box shows the "Recycled" badge, the material box includes it in its rate, tapping it opens module-only settings and dragging sends its position (L1)
    /// </summary>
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

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            var materials = new ProductionMaterialPresenter(Kit.LoadMasterAndContent(_texture));
            var cursor = new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f));
            BuildPlan();
            _session = new ProductionPlannerSession();
            _session.SetShown(true);
            _sender = new FakeProductionPlanEditSender();
            var store = new ClientProductionPlanStore();
            store.Apply(new[] { ProductionPlanWireWriter.ToWire(_plan) });
            var list = new ProductionPlannerPlanListCommands(store, _session, _sender, new ModalRequestService(), Toaster);
            var commands = new ProductionPlannerCommands(store, _session, _sender, list, new FixedCatalogLookup(_catalog), Toaster);
            _view = new ProductionPlannerView(commands, materials, cursor);
            _view.AddSection(new PlanGraphTabView(_view.TabContent(ProductionPlannerTab.Graph), commands, materials, cursor));
            _view.AddSection(new ProcessSettingsSection(_view.SideColumn, commands, materials, cursor));
            _view.Render(ViewModel(null));
            _view.SetShown(true);
            UiLayerStack.Build(rootVisualElement).GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(_view);
            simulate.FrameUpdate();
            simulate.FrameUpdate();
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
            Assert.IsTrue(rates.Any(t => t.EndsWith("60/min")), "掘る 0 ＋ 再生 60（前例: ProductionPlannerTablesTest の EndsWith）");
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

            // 画面の VM は工場が作るので、同じ選択で描き直す（前例: PlanGraphTabViewTest）
            // The factory builds the screen VM, so re-render with the same selection (precedent: PlanGraphTabViewTest)
            _view.Render(ViewModel(selected));
            simulate.FrameUpdate();
            var process = _view.Q("production-planner-process");
            Assert.AreEqual(DisplayStyle.Flex, process.resolvedStyle.display);
            Assert.IsNotNull(process.Q("production-planner-process-recycled"));
            Assert.AreEqual(2, process.Query(className: "plan-side__module-slot").ToList().Count);
            Assert.IsNull(process.Q("production-planner-stop-here"), "再生では「計算しない」を出さない");
            Assert.IsNull(process.Q("production-planner-candidate-auto"), "再生では作り方を選ばない");
            Assert.IsTrue(_view.Q($"plan-node-{_regenKey.ToNodeKey()}").ClassListContains("plan-node-card--selected"));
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

        private void BuildPlan()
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
            _catalog = new ProductionCatalog(recipes, new[] { new ProductionSource(Machine(blocks[0], 50, 0), _material, 60) }, new[] { new ProductionBelt(blocks[0], 0, 120) }, Array.Empty<ProductionModule>(), 1, new HashSet<Guid>(items));
            _plan = new ProductionPlanSnapshot(Kit.PlanGuid, "Regen", new[] { new PlanTarget(target.Guid, 30) }, AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());

            #region Internal

            ProductionMachine Machine(Guid blockGuid, double watts, int slots) => new(blockGuid, MasterHolder.BlockMaster.GetBlockId(blockGuid), 0, new ElectricPowerSpec(watts), slots, false);

            #endregion
        }

        private ProductionPlannerViewModel ViewModel(ProcessKey selected)
        {
            var context = new PlanContext(_plan, ProductionPlanCalculator.Calculate(_catalog, _plan), _catalog, selected, false);
            return new ProductionPlannerViewModel(new[] { new PlanListEntry(Kit.PlanGuid, "Regen", true) }, context, ProductionPlannerTab.Graph);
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
