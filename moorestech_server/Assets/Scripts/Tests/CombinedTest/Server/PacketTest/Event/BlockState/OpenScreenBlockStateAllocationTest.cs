using System;
using System.Collections.Generic;
using System.Linq;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.ElectricWire;
using Game.Block.Blocks.Gear;
using Game.Block.Blocks.Machine;
using Game.Block.Blocks.Machine.Inventory;
using Game.Block.Interface;
using Game.Block.Interface.Extension;
using Game.Block.Interface.State;
using Game.Context;
using Game.Gear.Common;
using Game.PlayerInventory.Interface.Subscription;
using Microsoft.Extensions.DependencyInjection;
using Mooresmaster.Model.BlocksModule;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive;
using Tests.Module.TestMod;
using Tests.Util;
using Tests.Util.EnergySystem;
using UniRx;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    // 誰も画面を開いていないとき、画面用の項目が変わっても送信側が確保しないことを確かめる(ADR 0109)
    // Verifies the sender allocates nothing when open-screen items change while nobody has the screen open (ADR 0109)
    // 計器は Is.Not.AllocatingGCMemory(GearTickAllocationTest と同じ。Profiler.GetMonoUsedSizeLong は小さな確保を拾えない)
    // The meter is Is.Not.AllocatingGCMemory (as in GearTickAllocationTest; Profiler.GetMonoUsedSizeLong misses small allocations)
    public class OpenScreenBlockStateAllocationTest
    {
        private const int MeasuredCalls = 200;
        private const int SubscriberPlayerId = 1;
        private const string MachineKey = MachineBlockStateDetail.BlockStateDetailKey;

        [Test]
        public void 誰も開いていない歯車機械は状態を生成せず加工を完了する()
        {
            var (_, services) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var sink = EventTestUtil.RegisterCaptureSink(services, SubscriberPlayerId);
            var world = ServerContext.WorldBlockDatastore;
            Assert.IsTrue(world.TryAddBlock(ForUnitTestModBlockId.GearMachine, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var machine));
            Assert.IsTrue(world.TryAddBlock(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var drive));
            var counter = EventTestUtil.InstallBuildCounter(machine);
            machine.GetBlockState();
            Assert.AreEqual(1, counter.Count, "The probe must see explicit state reads.");

            var processor = machine.GetComponent<VanillaMachineProcessorComponent>();
            var notifications = 0;
            using var subscription = processor.OnChangeBlockState.Subscribe(_ => notifications++);
            // 歯車特性テストと同じ配置で、通常のサーバーtickだけで加工を完了させる
            // Use the gear characterization layout and finish the job using only real server ticks
            var consumption = ((GearMachineBlockParam)machine.BlockMasterElement.BlockParam).GearConsumption;
            var generator = drive.GetComponent<SimpleGearGeneratorComponent>();
            generator.SetGenerateRpm(consumption.BaseRpm);
            var fullTorque = GearConsumptionCalculator.CalcRequiredTorque(consumption, new RPM(consumption.BaseRpm)).AsPrimitive();
            generator.SetGenerateTorque(fullTorque * 2f);
            RunRecipeToCompletion(machine);
            Assert.Greater(notifications, 1, "The machine should keep notifying its component subscribers.");
            Assert.AreEqual(1, counter.Count, "Nothing except the explicit read may build state.");
            Assert.IsEmpty(EventTestUtil.ExtractBlockStates(sink.TakeAll()));
        }

        [Test]
        public void 画面を開いていない電気機械は加工で状態生成せず電線の接続は全員に届く()
        {
            var (_, services) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var first = EventTestUtil.RegisterCaptureSink(services, SubscriberPlayerId);
            var second = EventTestUtil.RegisterCaptureSink(services, 2);
            var world = ServerContext.WorldBlockDatastore;
            var pos = Vector3Int.zero;
            var generatorPos = new Vector3Int(0, 0, 2);
            Assert.IsTrue(world.TryAddBlock(ForUnitTestModBlockId.MachineId, pos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var machine));
            Assert.IsTrue(world.TryAddBlock(ForUnitTestModBlockId.InfinityGeneratorId, generatorPos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var generator));
            var counter = EventTestUtil.InstallBuildCounter(machine);

            // 同じブロックの電線通知は、画面購読ゼロでも状態を生成して両方に送る
            // The same block's wire notification must build state and reach both players even with no screen subscribers
            ElectricWireTestUtil.Connect(pos, generatorPos);
            EventTestUtil.CommitBlockStates();
            Assert.AreEqual(1, counter.Count);
            AssertConnected(first);
            AssertConnected(second);

            var notifications = 0;
            using var subscription = machine.GetComponent<VanillaMachineProcessorComponent>().OnChangeBlockState.Subscribe(_ => notifications++);
            RunRecipeToCompletion(machine);
            Assert.Greater(notifications, 1);
            Assert.AreEqual(1, counter.Count, "Processing notices must not build even the wire detail.");
            Assert.IsEmpty(EventTestUtil.ExtractBlockStates(first.TakeAll()));
            Assert.IsEmpty(EventTestUtil.ExtractBlockStates(second.TakeAll()));

            #region Internal

            void AssertConnected(CapturedEventSink sink)
            {
                var state = EventTestUtil.ExtractBlockStates(sink.TakeAll()).Single(item => (Vector3Int)item.Position == pos);
                Assert.AreEqual(BlockStateMessageKind.Changed, state.Kind);
                CollectionAssert.AreEquivalent(new[] { ElectricWireStateDetail.BlockStateDetailKey }, state.CurrentStateDetail.Keys);
                var wire = state.GetStateDetail<ElectricWireStateDetail>(ElectricWireStateDetail.BlockStateDetailKey);
                Assert.AreEqual(generator.BlockInstanceId.AsPrimitive(), wire.Partners.Single().PartnerBlockInstanceId);
            }

            #endregion
        }

        [Test]
        public void 誰も開いていないブロックの画面用の項目の変化は確保しない()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var pos = new Vector3Int(3, 0, 3);
            ServerContext.WorldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.Shaft, pos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            GameUpdater.UpdateOneTick();
            var packet = serviceProvider.GetService<ChangeBlockStateEventPacket>();
            var blockData = ServerContext.WorldBlockDatastore.GetOriginPosBlock(pos);

            // 状態は先に作っておく(状態を作る側の確保は計測の対象外)。全員向けの項目は同じ値、画面用の項目だけが交互に変わる
            // States are built up front (allocation on the reporting side is out of scope); the broadcast item stays the same and only the open-screen item alternates
            var states = new[] { State(1), State(2) };
            var callIndex = 0;
            TestDelegate queueNextChange = () => packet.QueueChangedState((states[callIndex++ % 2], blockData));
            for (var i = 0; i < 4; i++) queueNextChange();
            EventTestUtil.CommitBlockStates();

            for (var i = 0; i < MeasuredCalls; i++)
            {
                Assert.That(queueNextChange, Is.Not.AllocatingGCMemory(), $"call {i} allocated");
                Assert.That(EventTestUtil.CommitBlockStates, Is.Not.AllocatingGCMemory(), $"commit {i} allocated");
            }

            // 対照: 画面を開いている人が居れば、同じ変化で直列化して確保する(計器がこの経路の確保を拾えることの確認)
            // Control: with someone on the screen the same change serializes and allocates (shows the meter catches this path's allocation)
            serviceProvider.GetService<IInventorySubscriptionStore>().Subscribe(SubscriberPlayerId, new BlockInventorySubInventoryIdentifier(pos));
            Assert.That(queueNextChange, Is.AllocatingGCMemory(), "the open-screen path allocates once someone subscribes");

            #region Internal

            static BlockState State(byte machine)
            {
                return new BlockState(new Dictionary<string, byte[]> { ["Wire"] = new byte[] { 1 }, [MachineKey] = new[] { machine } }, new HashSet<string> { MachineKey });
            }

            #endregion
        }

        private static void RunRecipeToCompletion(IBlock machine)
        {
            var inventory = machine.GetComponent<VanillaMachineBlockInventoryComponent>();
            var recipe = MasterHolder.MachineRecipesMaster.MachineRecipes.Data.First(r => r.BlockGuid == machine.BlockGuid);
            MachineRecipeSelectTestUtil.SelectRecipe(machine, recipe);
            foreach (var input in recipe.InputItems) inventory.InsertItem(ServerContext.ItemStackFactory.Create(input.ItemGuid, input.Count));

            // 加工時間に起動分を足し、完成品を確認する
            // Allow time for startup as well as processing, and verify the finished item
            var ticks = GameUpdater.SecondsToTicks(recipe.Time) + 10;
            for (var i = 0; i < ticks; i++) GameUpdater.UpdateOneTick();
            var output = recipe.OutputItems[0];
            var outputId = MasterHolder.ItemMaster.GetItemId(output.ItemGuid);
            Assert.AreEqual(output.Count, inventory.InventoryItems.Where(item => item.Id == outputId).Sum(item => item.Count));
        }
    }
}
