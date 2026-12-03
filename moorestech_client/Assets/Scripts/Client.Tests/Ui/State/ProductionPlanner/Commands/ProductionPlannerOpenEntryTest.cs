using System;
using System.Collections.Generic;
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
    /// 「生産計画を開く」は目標を足さず、一覧が未取得なら取り寄せてから画面へ移り、取得や遷移の失敗を知らせることを確かめる
    /// Verifies "Open production plan" adds no target, fetches the list first when missing, then moves to the screen, and reports failures
    /// </summary>
    public class ProductionPlannerOpenEntryTest : ScreenTestHost
    {
        private FakeProductionPlanEditSender _sender;
        private ListSource _lists;

        [SetUp]
        public void SetUp()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _sender = new FakeProductionPlanEditSender();
            _lists = new ListSource();
        }

        [Test]
        public void 一覧が未取得なら取り寄せてから目標を足さずに遷移する()
        {
            // サーバーには計画が 1 件ある。開いた時点で一覧が揃っていないと「取得失敗」の画面になるため
            // The server has one plan; without the list the screen would show the request-failed state
            var existing = ProductionPlanEditing.CreateEmpty(Guid.Parse("10000000-0000-4000-8000-0000000000f1"), "existing");
            _lists.Plans = new List<ProductionPlanMessagePack> { ProductionPlanWireWriter.ToWire(existing) };
            var requester = new RecordingTransitionRequester();
            var store = new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10));

            Build(store, requester).OpenPlanner(CancellationToken.None);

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
            _lists.Plans = null;
            LogAssert.Expect(LogType.Error, new Regex("could not fetch production plans"));
            var requester = new RecordingTransitionRequester();

            Build(new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10)), requester).OpenPlanner(CancellationToken.None);

            Assert.IsEmpty(requester.Requested);
            Assert.IsNotEmpty(ShownToasts);
        }

        [Test]
        public void 遷移を断られたら取得失敗を知らせる()
        {
            var store = new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10));
            store.Apply(Array.Empty<ProductionPlanMessagePack>());

            Build(store, new RefusingTransitionRequester()).OpenPlanner(CancellationToken.None);

            Assert.IsNotEmpty(ShownToasts);
            Assert.IsEmpty(_sender.Creates);
        }

        private ProductionPlannerEntryCommands Build(ClientProductionPlanStore store, IUiStateTransitionRequester requester)
        {
            return new ProductionPlannerEntryCommands(store, new ProductionPlannerSession(), _sender, new EntryTestProductionCatalog(new FakeGameUnlockStateData()), requester, Toaster);
        }
    }
}
