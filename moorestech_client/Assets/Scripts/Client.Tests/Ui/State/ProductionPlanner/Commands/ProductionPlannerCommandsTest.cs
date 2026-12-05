using System;
using System.Linq;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;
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
            _plan = ProductionCatalogFixture.Plan(new[] { ProductionCatalogFixture.Target(ProductionCatalogFixture.Ingot, 30) }, Array.Empty<PlanStandardProcessSetting>());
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
            if (choice == ModalResult.Confirm) Apply(_sender.Updates.Single());
            _commands.DeleteSelectedPlan();
            _modal.Respond(_modal.Pending.Id, choice, null);
            if (choice == ModalResult.Confirm) _store.Apply(Array.Empty<Server.Event.EventReceive.ProductionPlan.ProductionPlanMessagePack>());
            _commands.CreatePlan();
            _modal.Respond(_modal.Pending.Id, choice, "別の計画");
            if (choice == ModalResult.Cancel)
            {
                Assert.IsEmpty(_sender.Updates);
                Assert.IsEmpty(_sender.Deletes);
                Assert.IsEmpty(_sender.Creates);
                return;
            }

            // 編集先と放送後の選択先を照合
            // Check edit destinations and post-broadcast selection.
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
            _commands.ChooseStandardCandidate(ProductionCatalogFixture.Ingot, oldFurnace);
            var choice = (ManualRecipeChoice)_sender.Updates.Last().GetStandardProcessSetting(ProductionCatalogFixture.Ingot).Machine;
            Assert.AreEqual(ProductionCatalogFixture.SmeltRecipe, choice.RecipeGuid);

            Apply(_sender.Updates.Last());
            _commands.ChooseStandardAuto(ProductionCatalogFixture.Ingot);
            Assert.AreEqual(0, _sender.Updates.Last().StandardProcesses.Count);
        }

        [Test]
        public void 数量の応答だけでは削除を送らず対応放送の最新値を保つ()
        {
            var initial = ProductionPlanEditing.AddTarget(_plan, Dust.Guid, 10);
            Apply(initial);
            _sender.HoldResponse();
            var rate = _commands.TrySetTargetPerMinute(_plan.PlanGuid, Ingot.Guid, 45);
            _commands.RemoveTarget(Dust.Guid);

            // 応答も無関係の全量放送も、数量の反映を証明しない
            // Neither the response nor an unrelated list broadcast confirms the new rate.
            _sender.Complete(ProductionPlanEditOutcome.Success);
            Apply(initial);
            Assert.AreEqual(1, _sender.Updates.Count);

            Apply(_sender.Updates[0]);
            Assert.IsTrue(rate.GetAwaiter().GetResult());
            var removed = _sender.Updates[1];
            Assert.AreEqual(45d, removed.Targets.Single().PerMinute);
            Assert.AreEqual(Ingot.Guid, removed.Targets.Single().ItemGuid);
            Apply(removed);
        }

        [Test]
        public void 別素材の手動候補は自動として送らず拒否する()
        {
            var dustRecipe = ProcessResolver.ListCandidates(OreChain(), Dust).Single();
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("ProductionPlanInvalid"));
            _commands.ChooseStandardCandidate(Ingot, dustRecipe);
            Assert.IsEmpty(_sender.Updates);
        }

        [Test]
        public void 先行放送で消えた素材の数量と設定と座標は送らない()
        {
            var initial = ProductionPlanEditing.AddTarget(_plan, Dust.Guid, 10);
            Apply(initial);
            _commands.RemoveTarget(Ingot.Guid);
            _commands.RemoveTarget(Dust.Guid);

            var missingRate = _commands.TrySetTargetPerMinute(_plan.PlanGuid, Dust.Guid, 42);
            _commands.SetStandardEndpoint(Dust, ProcessEndpoint.Supply);
            _commands.MoveNode(ProcessKey.Standard(Dust), Vector2.one);
            Apply(_sender.Updates[0]);
            for (var i = 0; i < 2; i++) LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("ProductionPlanInvalid"));
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("RecipeInvalid"));
            Apply(_sender.Updates[1]);

            Assert.IsFalse(missingRate.GetAwaiter().GetResult());
            Assert.AreEqual(2, _sender.Updates.Count);
        }

        [Test]
        public void 目標にできない品目は送らず理由のトーストを出す()
        {
            // 試験カタログは全品目未解放
            // All items in the test catalog are locked.
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner.edit"));
            _commands.AddTarget(ProductionCatalogFixture.Dust.Guid);
            Assert.AreEqual(0, _sender.Updates.Count);
            Assert.AreEqual(1, ShownToasts.Count);
        }

        [Test]
        public void ここで止めると終点が供給になる()
        {
            _commands.SetStandardEndpoint(ProductionCatalogFixture.Dust, ProcessEndpoint.Supply);
            Assert.AreEqual(ProcessEndpoint.Supply, _sender.Updates.Single().GetStandardProcessSetting(ProductionCatalogFixture.Dust).Endpoint);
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

        private void Apply(ProductionPlanSnapshot plan) => _store.Apply(new[] { ProductionPlanWireWriter.ToWire(plan) });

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
