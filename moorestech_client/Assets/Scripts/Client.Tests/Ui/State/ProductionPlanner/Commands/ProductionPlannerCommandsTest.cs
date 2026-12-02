using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.Screens;
using Client.Tests.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.Modal;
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
        private readonly ModalRequestService _modal = new();
        private ClientProductionPlanStore _store;
        private ProductionPlannerSession _session;

        [SetUp]
        public void SetUp()
        {
            _plan = ProductionCatalogFixture.Plan(new[] { ProductionCatalogFixture.Target(ProductionCatalogFixture.Ingot, 30) }, Array.Empty<PlanProcessSetting>());
            _store = new ClientProductionPlanStore();
            _store.Apply(new[] { ProductionPlanWireWriter.ToWire(_plan) });
            _session = new ProductionPlannerSession();
            _session.SetShown(true);
            _session.SelectPlan(_plan.PlanGuid);
            _sender = new FakeProductionPlanEditSender();
            var list = new ProductionPlannerPlanListCommands(_store, _session, _sender, _modal, Toaster);
            _commands = new ProductionPlannerCommands(_store, _session, _sender, list, new FixedCatalogLookup(ProductionCatalogFixture.OreChain()), Toaster);
        }

        [TestCase(ModalResult.Confirm)]
        [TestCase(ModalResult.Cancel)]
        public void 一覧操作はモーダル確定時だけ送信する(ModalResult choice)
        {
            _commands.RenameSelectedPlan();
            _modal.Respond(_modal.Pending.Id, choice, "新しい名前");
            _commands.DeleteSelectedPlan();
            _modal.Respond(_modal.Pending.Id, choice, null);
            _commands.CreatePlan();
            _modal.Respond(_modal.Pending.Id, choice, "別の計画");
            if (choice == ModalResult.Cancel)
            {
                Assert.IsEmpty(_sender.Updates);
                Assert.IsEmpty(_sender.Deletes);
                Assert.IsEmpty(_sender.Creates);
                return;
            }

            // 確定した対象と新規計画の放送後に選ばれる識別子を検査する
            // Verify each accepted operation and the selected id after the new plan is broadcast
            Assert.AreEqual(_plan.PlanGuid, _sender.Updates.Single().PlanGuid);
            Assert.AreEqual("新しい名前", _sender.Updates.Single().Name);
            Assert.AreEqual(_plan.PlanGuid, _sender.Deletes.Single());
            var created = _sender.Creates.Single();
            Assert.AreEqual("別の計画", created.Name);
            _store.Apply(new[] { ProductionPlanWireWriter.ToWire(_plan), ProductionPlanWireWriter.ToWire(created) });
            Assert.IsTrue(_session.TryGetSelectedPlanGuid(out var selected));
            Assert.AreEqual(created.PlanGuid, selected);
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
            _commands.ChooseAuto(ProductionCatalogFixture.Ingot, fitted);
            var automatic = _sender.Updates.Last().GetProcessSetting(ProductionCatalogFixture.Ingot);
            Assert.IsInstanceOf<AutoMachineChoice>(automatic.Machine);
            CollectionAssert.AreEqual(fitted, automatic.ModuleItemGuids);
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
            Assert.IsFalse(_commands.TrySetTargetPerMinute(_plan.PlanGuid, ProductionCatalogFixture.Ingot.Guid, 0).GetAwaiter().GetResult());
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
