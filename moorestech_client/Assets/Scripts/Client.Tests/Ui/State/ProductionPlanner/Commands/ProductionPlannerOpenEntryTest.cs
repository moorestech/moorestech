using System;
using System.Collections.Generic;
using System.Linq;
using Core.Master;
using System.Threading;
using System.Text.RegularExpressions;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.UI.UIState;
using Client.Tests.Ui.Screens;
using Client.Tests.Ui.State.Recipe.Source;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.Routing;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive.ProductionPlan;
using Tests.Module.TestMod;
using UnityEngine;
using UnityEngine.TestTools;
using static Client.Tests.Ui.State.ProductionPlanner.Commands.ProductionPlannerEntryTestDoubles;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 目標を足さず未取得一覧を待ち失敗を通知
    /// Checks that opening adds no target, fetches a missing list first, and reports fetch or transition failures.
    /// </summary>
    public class ProductionPlannerOpenEntryTest : ScreenTestHost
    {
        private FakeProductionPlanEditSender _sender;
        private PendingListSource _lists;

        [SetUp]
        public void SetUp()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _sender = new FakeProductionPlanEditSender();
            _lists = new PendingListSource();
        }

        [TestCase(true)]
        [TestCase(false)]
        public void 閲覧と追加が同じ入口で待つと追加の反映後に一度だけ開く(bool viewFirst)
        {
            var itemGuid = Guid.Parse("00000000-0000-0000-1234-000000000001");
            var item = MasterHolder.ItemMaster.GetItemId(itemGuid);
            var unlock = new FakeGameUnlockStateData();
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data) unlock.SetBlock(block.BlockGuid, true);
            unlock.SetItem(item, true);
            var requester = new RecordingTransitionRequester();
            var store = new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10));
            store.Apply(Array.Empty<ProductionPlanMessagePack>());
            var commands = new ProductionPlannerEntryCommands(store, new ProductionPlannerSession(), _sender, new EntryTestProductionCatalog(unlock), requester, Toaster);
            using (store.EnterEdit(Guid.Empty).GetAwaiter().GetResult())
            {
                if (viewFirst) commands.OpenPlanner(CancellationToken.None);
                commands.AddTargetAndOpen(item, CancellationToken.None);
                if (!viewFirst) commands.OpenPlanner(CancellationToken.None);
                Assert.IsEmpty(requester.Requested);
            }
            Assert.AreEqual(1, _sender.Creates.Count);
            Assert.IsEmpty(requester.Requested);
            store.Apply(new[] { ProductionPlanWireWriter.ToWire(_sender.Creates.Single()) });
            Assert.AreEqual(1, requester.Requested.Count);
            Assert.AreEqual(itemGuid, _sender.Creates.Single().Targets.Single().ItemGuid);
        }

        [Test]
        public void 閲覧を連打しても一覧への応答の後に一度だけ開く()
        {
            var requester = new RecordingTransitionRequester();
            var commands = Build(new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10)), requester);
            commands.OpenPlanner(CancellationToken.None);
            commands.OpenPlanner(CancellationToken.None);
            _lists.Complete(new List<ProductionPlanMessagePack>());
            Assert.AreEqual(1, requester.Requested.Count);
        }

        [Test]
        public void 一覧が未取得なら取り寄せてから目標を足さずに遷移する()
        {
            // サーバーには計画が 1 件ある。開いた時点で一覧が揃っていないと「取得失敗」の画面になるため
            // The server has one plan; without the list the screen would show the request-failed state
            var existing = ProductionPlanEditing.CreateEmpty(Guid.Parse("10000000-0000-4000-8000-0000000000f1"), "existing");
            var requester = new RecordingTransitionRequester();
            var store = new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10));

            Build(store, requester).OpenPlanner(CancellationToken.None);

            // 一覧応答までは画面を開かない
            // Keep the screen closed until the list response arrives.
            Assert.IsFalse(store.HasCompleteList);
            Assert.IsEmpty(requester.Requested);
            _lists.Complete(new List<ProductionPlanMessagePack> { ProductionPlanWireWriter.ToWire(existing) });

            Assert.IsTrue(store.HasCompleteList);
            Assert.AreEqual(1, store.Plans.Value.Count);
            CollectionAssert.AreEqual(new[] { UIStateEnum.ProductionPlanner }, requester.Requested);
            Assert.IsEmpty(_sender.Creates);
            Assert.IsEmpty(_sender.Updates);
            Assert.IsEmpty(ShownToasts);
        }

        [Test]
        public void 一覧を取れなければ遷移せず取得失敗を知らせる()
        {
            var requester = new RecordingTransitionRequester();

            Build(new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10)), requester).OpenPlanner(CancellationToken.None);

            Assert.IsEmpty(requester.Requested);
            Assert.IsEmpty(ShownToasts);

            LogAssert.Expect(LogType.Error, new Regex("could not fetch production plans"));
            _lists.Complete(null);

            Assert.IsEmpty(requester.Requested);
            Assert.AreEqual(1, ShownToasts.Count);
            Assert.AreEqual("The production plan request could not be completed", ShownToasts[0].Text);
        }

        [Test]
        public void 遷移を断られたら拒否を知らせる()
        {
            var store = new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10));
            store.Apply(Array.Empty<ProductionPlanMessagePack>());

            Build(store, new RefusingTransitionRequester()).OpenPlanner(CancellationToken.None);

            Assert.AreEqual(1, ShownToasts.Count);
            Assert.AreEqual("The production plan request could not be completed", ShownToasts[0].Text);
            Assert.IsEmpty(_sender.Creates);
        }

        private ProductionPlannerEntryCommands Build(ClientProductionPlanStore store, IUiStateTransitionRequester requester)
        {
            return new ProductionPlannerEntryCommands(store, new ProductionPlannerSession(), _sender, new EntryTestProductionCatalog(new FakeGameUnlockStateData()), requester, Toaster);
        }
    }
}
