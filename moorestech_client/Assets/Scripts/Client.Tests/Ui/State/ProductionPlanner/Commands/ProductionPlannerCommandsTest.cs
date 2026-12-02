using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.Screens;
using Client.Tests.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Commands;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    public class ProductionPlannerCommandsTest : ScreenTestHost
    {
        private FakeProductionPlanEditSender _sender;
        private ProductionPlannerCommands _commands;
        private ProductionPlanSnapshot _plan;

        [SetUp]
        public void SetUp()
        {
            _plan = ProductionCatalogFixture.Plan(new[] { ProductionCatalogFixture.Target(ProductionCatalogFixture.Ingot, 30) }, Array.Empty<PlanProcessSetting>());
            var store = new ClientProductionPlanStore();
            store.Apply(new[] { ProductionPlanWireWriter.ToWire(_plan) });
            var session = new ProductionPlannerSession();
            session.SelectPlan(_plan.PlanGuid);
            _sender = new FakeProductionPlanEditSender();
            _commands = new ProductionPlannerCommands(store, session, _sender, null, new FixedCatalogLookup(ProductionCatalogFixture.OreChain()), Toaster);
        }

        [Test]
        public void 候補を選ぶと手動になり自動を選ぶと設定が消える()
        {
            var catalog = ProductionCatalogFixture.OreChainWithNewFurnace();
            var oldFurnace = ProcessResolver.ListCandidates(catalog, ProductionCatalogFixture.Ingot).Last();
            _commands.ChooseCandidate(ProductionCatalogFixture.Ingot, oldFurnace, Array.Empty<Guid>());
            var choice = (ManualRecipeChoice)_sender.Updates.Last().GetProcessSetting(ProductionCatalogFixture.Ingot).Machine;
            Assert.AreEqual(ProductionCatalogFixture.SmeltRecipe, choice.RecipeGuid);

            _commands.ChooseAuto(ProductionCatalogFixture.Ingot, Array.Empty<Guid>());
            Assert.AreEqual(0, _sender.Updates.Last().Processes.Count);
        }

        [Test]
        public void 機械を替えると渡された収めた後のモジュールの列を送る()
        {
            // 列の切り詰めは右の列の VM（FitModules）が済ませ、コマンドはそのまま送る
            // The side-column VM (FitModules) has already trimmed the list; the command sends it as given
            var oldFurnace = ProcessResolver.ListCandidates(ProductionCatalogFixture.OreChainWithNewFurnace(), ProductionCatalogFixture.Ingot).Last();
            var fitted = new[] { Guid.Parse("00000000-0000-0000-0000-0000000f0001") };
            _commands.ChooseCandidate(ProductionCatalogFixture.Ingot, oldFurnace, fitted);
            CollectionAssert.AreEqual(fitted, _sender.Updates.Last().GetProcessSetting(ProductionCatalogFixture.Ingot).ModuleItemGuids);
        }

        [Test]
        public void 目標にできない品目は送らず理由のトーストを出す()
        {
            // 試験用のカタログはどの品目も解放していない
            // The fixture catalog unlocks no items
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner.edit"));
            _commands.AddTarget(ProductionCatalogFixture.Dust.Guid);
            Assert.AreEqual(0, _sender.Updates.Count);
            Assert.AreEqual(1, ShownToasts.Count);
        }

        [Test]
        public void ここで止めると終点が供給になる()
        {
            _commands.SetEndpoint(ProductionCatalogFixture.Dust, ProcessEndpoint.Supply);
            Assert.AreEqual(ProcessEndpoint.Supply, _sender.Updates.Single().GetProcessSetting(ProductionCatalogFixture.Dust).Endpoint);
        }

        [Test]
        public void 毎分が0以下なら送らずログに出す()
        {
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner.edit"));
            _commands.SetTargetPerMinute(ProductionCatalogFixture.Ingot.Guid, 0);
            Assert.AreEqual(0, _sender.Updates.Count);
        }

        [Test]
        public void 送信に失敗したらトーストを出す()
        {
            _sender.SetNextOutcome(ProductionPlanEditOutcome.Invalid);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner.edit"));
            _commands.RemoveTarget(ProductionCatalogFixture.Ingot.Guid);
            Assert.AreEqual(1, ShownToasts.Count);
        }

        private sealed class FixedCatalogLookup : Client.Ui.State.ProductionPlanner.Catalog.IProductionCatalogLookup
        {
            private readonly Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog _catalog;

            public FixedCatalogLookup(Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog catalog)
            {
                _catalog = catalog;
            }

            public Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog GetCurrent() => _catalog;
        }
    }
}
