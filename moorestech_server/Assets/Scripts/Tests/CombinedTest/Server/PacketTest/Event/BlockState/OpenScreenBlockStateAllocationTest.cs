using System;
using System.Collections.Generic;
using Core.Update;
using Game.Block.Interface;
using Game.Block.Interface.State;
using Game.Context;
using Game.PlayerInventory.Interface.Subscription;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive;
using Tests.Module.TestMod;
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
    }
}
