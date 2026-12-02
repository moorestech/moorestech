using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.UI.UIState;
using Client.Tests.Ui.Screens;
using Client.Tests.Ui.State.Recipe.Source;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.Routing;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    public class ProductionPlannerEntryCommandsTest : ScreenTestHost
    {
        private static readonly Guid MinedItem = Guid.Parse("00000000-0000-0000-1234-000000000001");
        private FakeProductionPlanEditSender _sender;
        private FakeGameUnlockStateData _unlock;
        private RecordingTransitionRequester _requester;
        private ProductionPlannerSession _session;
        private ProductionPlannerEntryCommands _commands;
        private ItemId _item;
        private ClientProductionPlanStore _store;

        [SetUp]
        public void SetUp()
        {
            // 品目は forUnitTest の TestElectricMiner が掘る item1（機械で作れる品目）。ブロックと採掘機は解放しておく
            // The item is item1, mined by forUnitTest's TestElectricMiner (machine-makeable); blocks and the miner are unlocked
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _item = MasterHolder.ItemMaster.GetItemId(MinedItem);
            _sender = new FakeProductionPlanEditSender();
            _unlock = new FakeGameUnlockStateData();
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data) _unlock.SetBlock(block.BlockGuid, true);
            _requester = new RecordingTransitionRequester();
            _session = new ProductionPlannerSession();
            _store = new ClientProductionPlanStore();
            _store.Apply(Array.Empty<Server.Event.EventReceive.ProductionPlan.ProductionPlanMessagePack>());
            _commands = new ProductionPlannerEntryCommands(_store, _session, _sender, new CatalogFromUnlock(_unlock), _requester, Toaster);
        }

        [Test]
        public void 計画が無ければ作って目標を足し画面を開く()
        {
            _unlock.SetItem(_item, true);
            _commands.AddTargetAndOpen(_item, System.Threading.CancellationToken.None);

            var sent = _sender.Creates.Single();
            _store.Apply(new[] { ProductionPlanWireWriter.ToWire(sent) });
            Assert.AreEqual(MasterHolder.ItemMaster.GetItemGuid(_item), sent.Targets.Single().ItemGuid);
            Assert.AreEqual(10d, sent.Targets.Single().PerMinute);
            Assert.IsTrue(_session.TryGetSelectedPlanGuid(out var selected));
            Assert.AreEqual(sent.PlanGuid, selected);
            CollectionAssert.AreEqual(new[] { UIStateEnum.ProductionPlanner }, _requester.Requested);
        }

        [Test]
        public void 既存の計画に追加すると同じ識別子で更新を送る()
        {
            var existing = ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), "Existing");
            _store.Apply(new[] { ProductionPlanWireWriter.ToWire(existing) });
            _unlock.SetItem(_item, true);
            _commands.AddTargetAndOpen(_item, System.Threading.CancellationToken.None);
            _store.Apply(new[] { ProductionPlanWireWriter.ToWire(_sender.Updates.Single()) });
            Assert.AreEqual(existing.PlanGuid, _sender.Updates.Single().PlanGuid);
            Assert.IsEmpty(_sender.Creates);
        }

        [TestCase(ProductionPlanEditOutcome.Success)]
        [TestCase(ProductionPlanEditOutcome.Invalid)]
        [TestCase(ProductionPlanEditOutcome.RequestFailed)]
        public void 連打は放送まで一件にまとまり失敗後は再送できる(ProductionPlanEditOutcome outcome)
        {
            _unlock.SetItem(_item, true);
            _sender.HoldResponse();
            _commands.AddTargetAndOpen(_item, System.Threading.CancellationToken.None);
            _commands.AddTargetAndOpen(_item, System.Threading.CancellationToken.None);
            Assert.AreEqual(1, _sender.Creates.Count);
            if (outcome != ProductionPlanEditOutcome.Success)
                UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner"));
            _sender.Complete(outcome);
            _commands.AddTargetAndOpen(_item, System.Threading.CancellationToken.None);
            if (outcome != ProductionPlanEditOutcome.Success)
            {
                Assert.AreEqual(2, _sender.Creates.Count);
                _store.Apply(new[] { ProductionPlanWireWriter.ToWire(_sender.Creates.Last()) });
                return;
            }
            Assert.AreEqual(1, _sender.Creates.Count);
            _store.Apply(new[] { ProductionPlanWireWriter.ToWire(_sender.Creates.Single()) });
            _commands.AddTargetAndOpen(_item, System.Threading.CancellationToken.None);
            Assert.AreEqual(1, _sender.Creates.Count);
            Assert.IsEmpty(_sender.Updates);
        }

        [Test]
        public void 応答前に反映されて消えた計画が後日戻っても入口を開かない()
        {
            _unlock.SetItem(_item, true);
            _sender.HoldResponse();
            _commands.AddTargetAndOpen(_item, System.Threading.CancellationToken.None);
            var created = new[] { ProductionPlanWireWriter.ToWire(_sender.Creates.Single()) };
            _store.Apply(created);
            _store.Apply(Array.Empty<Server.Event.EventReceive.ProductionPlan.ProductionPlanMessagePack>());
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner"));
            _sender.Complete(ProductionPlanEditOutcome.Success);
            _store.Apply(created);
            Assert.IsEmpty(_requester.Requested);
            Assert.AreEqual(1, ShownToasts.Count);
        }

        [Test]
        public void 未解放のアイテムは足さずトーストを出す()
        {
            _unlock.SetItem(_item, false);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner"));
            _commands.AddTargetAndOpen(_item, System.Threading.CancellationToken.None);
            Assert.AreEqual(0, _sender.Creates.Count);
            Assert.AreEqual(1, ShownToasts.Count);
            Assert.AreEqual(0, _requester.Requested.Count);
        }

        [Test]
        public void 送信に失敗したら画面を開かずトーストを出す()
        {
            _unlock.SetItem(_item, true);
            _sender.SetNextOutcome(ProductionPlanEditOutcome.RequestFailed);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner"));
            _commands.AddTargetAndOpen(_item, System.Threading.CancellationToken.None);
            Assert.AreEqual(1, ShownToasts.Count);
            Assert.AreEqual(0, _requester.Requested.Count);
        }

        // 呼ばれた時点の解放状態からカタログを組む偽（本番の ProductionCatalogSource と同じ組み立て）
        // Fake that builds the catalog from the unlock state at call time (the same build as the real ProductionCatalogSource)
        private sealed class CatalogFromUnlock : Client.Ui.State.ProductionPlanner.Catalog.IProductionCatalogLookup
        {
            private readonly FakeGameUnlockStateData _unlock;

            public CatalogFromUnlock(FakeGameUnlockStateData unlock)
            {
                _unlock = unlock;
            }

            public Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog GetCurrent() => Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalogFromMaster.Build(_unlock, 1, new FixedCraftCapLookup(), new Client.Tests.Ui.State.ItemMove.FixedMaxStackLookup(64));
        }

        private sealed class RecordingTransitionRequester : IUiStateTransitionRequester
        {
            public List<UIStateEnum> Requested { get; } = new();

            public bool RequestTransition(UIStateEnum requested)
            {
                Requested.Add(requested);
                return true;
            }
        }
    }
}
