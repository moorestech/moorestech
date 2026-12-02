using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using Server.Event.EventReceive.ProductionPlan;
using UnityEngine;
using UnityEngine.TestTools;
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
        private ListSource _lists;

        [SetUp]
        public void SetUp()
        {
            // テスト採掘機が掘るitem1を使う
            // Use item1 from the test electric miner.
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _item = MasterHolder.ItemMaster.GetItemId(MinedItem);
            _sender = new FakeProductionPlanEditSender();
            _unlock = new FakeGameUnlockStateData();
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data) _unlock.SetBlock(block.BlockGuid, true);
            _requester = new RecordingTransitionRequester();
            _session = new ProductionPlannerSession();
            _lists = new ListSource();
            _store = new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10));
            _store.Apply(Array.Empty<ProductionPlanMessagePack>());
            _commands = new ProductionPlannerEntryCommands(_store, _session, _sender, new CatalogFromUnlock(_unlock), _requester, Toaster);
        }

        [Test]
        public void 計画が無ければ作って目標を足し画面を開く()
        {
            _unlock.SetItem(_item, true);
            _sender.HoldResponse();
            _commands.AddTargetAndOpen(_item, CancellationToken.None);
            var sent = _sender.Creates.Single();
            _store.Apply(new[] { ProductionPlanWireWriter.ToWire(sent) });
            _sender.Complete(ProductionPlanEditOutcome.RequestFailed);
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
            _commands.AddTargetAndOpen(_item, CancellationToken.None);
            _store.Apply(new[] { ProductionPlanWireWriter.ToWire(_sender.Updates.Single()) });
            Assert.AreEqual(existing.PlanGuid, _sender.Updates.Single().PlanGuid);
            Assert.IsEmpty(_sender.Creates);
        }

        [Test]
        public void 同じ品目の連打は一件にまとめ別品目は先行放送の後に足す()
        {
            var otherGuid = Guid.Parse("00000000-0000-0000-1234-000000000003");
            var other = MasterHolder.ItemMaster.GetItemId(otherGuid);
            foreach (var recipe in MasterHolder.MachineRecipesMaster.MachineRecipes.Data) _unlock.SetMachineRecipe(recipe.MachineRecipeGuid, true);
            _unlock.SetItem(_item, true);
            _unlock.SetItem(other, true);
            _commands.AddTargetAndOpen(_item, CancellationToken.None);
            _commands.AddTargetAndOpen(_item, CancellationToken.None);
            _commands.AddTargetAndOpen(other, CancellationToken.None);
            Assert.AreEqual(1, _sender.Creates.Count);
            Assert.IsEmpty(_sender.Updates);
            _store.Apply(new[] { ProductionPlanWireWriter.ToWire(_sender.Creates.Single()) });
            Assert.IsEmpty(_requester.Requested);
            var edited = _sender.Updates.Single();
            CollectionAssert.AreEqual(new[] { MinedItem, otherGuid }, edited.Targets.Select(target => target.ItemGuid));
            _store.Apply(new[] { ProductionPlanWireWriter.ToWire(edited) });
            Assert.AreEqual(1, _requester.Requested.Count);
        }

        [Test]
        public void 応答前に反映されて消えた計画が後日戻っても入口を開かない()
        {
            _unlock.SetItem(_item, true);
            _sender.HoldResponse();
            _commands.AddTargetAndOpen(_item, CancellationToken.None);
            var created = new[] { ProductionPlanWireWriter.ToWire(_sender.Creates.Single()) };
            _store.Apply(created);
            _store.Apply(Array.Empty<ProductionPlanMessagePack>());
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner"));
            _sender.Complete(ProductionPlanEditOutcome.Success);
            _store.Apply(created);
            Assert.IsEmpty(_requester.Requested);
            Assert.AreEqual(1, ShownToasts.Count);
        }

        [Test]
        public void 作成成功の放送と一覧が欠けても別の入口で同じ識別子を使う()
        {
            _store = new ClientProductionPlanStore(_lists, TimeSpan.Zero);
            _store.Apply(Array.Empty<ProductionPlanMessagePack>());
            _commands = new ProductionPlannerEntryCommands(_store, _session, _sender, new CatalogFromUnlock(_unlock), _requester, Toaster);
            _unlock.SetItem(_item, true);
            _lists.Plans = null;
            using var first = new CancellationTokenSource();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("could not fetch production plans"));
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner"));
            _commands.AddTargetAndOpen(_item, first.Token);
            first.Cancel();
            Assert.AreEqual(1, _sender.Creates.Count);
            Assert.IsEmpty(_requester.Requested);
            using var reopened = new CancellationTokenSource();
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("could not fetch production plans"));
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner"));
            _commands.AddTargetAndOpen(_item, reopened.Token);
            Assert.AreEqual(1, _sender.Creates.Count);
            // 放送が欠落した既存計画を再取得すると、別 GUID の作成は送らない
            // Fetching the existing plan after a dropped broadcast prevents another create.
            _lists.Plans = new List<ProductionPlanMessagePack> { ProductionPlanWireWriter.ToWire(_sender.Creates.Single()) };
            _commands.AddTargetAndOpen(_item, reopened.Token);
            Assert.AreEqual(1, _sender.Creates.Count);
            Assert.AreEqual(1, _requester.Requested.Count);
        }

        [Test]
        public void 未解放のアイテムは足さずトーストを出す()
        {
            _unlock.SetItem(_item, false);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner"));
            _commands.AddTargetAndOpen(_item, CancellationToken.None);
            Assert.AreEqual(0, _sender.Creates.Count);
            Assert.AreEqual(1, ShownToasts.Count);
            Assert.AreEqual(0, _requester.Requested.Count);
        }

        [Test]
        public void 送信に失敗したら画面を開かずトーストを出す()
        {
            _unlock.SetItem(_item, true);
            _sender.SetNextOutcome(ProductionPlanEditOutcome.RequestFailed);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner"));
            _commands.AddTargetAndOpen(_item, CancellationToken.None);
            Assert.AreEqual(1, ShownToasts.Count);
            Assert.AreEqual(0, _requester.Requested.Count);
        }
        // 呼ばれた時点の解放状態からカタログを組む偽（本番の ProductionCatalogSource と同じ組み立て）
        // Fake catalog built from current unlocks.
        private sealed class CatalogFromUnlock : Client.Ui.State.ProductionPlanner.Catalog.IProductionCatalogLookup
        {
            private readonly FakeGameUnlockStateData _unlock;

            public CatalogFromUnlock(FakeGameUnlockStateData unlock)
            {
                _unlock = unlock;
            }

            public Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog GetCurrent() => Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalogFromMaster.Build(_unlock, 1, new FixedCraftCapLookup(), new Client.Tests.Ui.State.ItemMove.FixedMaxStackLookup(64));
        }

        private sealed class ListSource : IProductionPlanListSource
        {
            internal List<ProductionPlanMessagePack> Plans = new();

            public UniTask<List<ProductionPlanMessagePack>> GetAll(CancellationToken ct) => UniTask.FromResult(Plans);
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
