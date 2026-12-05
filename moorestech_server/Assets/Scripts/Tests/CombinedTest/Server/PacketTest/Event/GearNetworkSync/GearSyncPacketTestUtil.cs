using System;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.Gear;
using Game.Block.Interface;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using Game.Gear.Sync.Replica;
using Game.Gear.Sync.State;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Boot.Loop;
using Server.Event;
using Server.Event.EventReceive.GearNetworkSync;
using Tests.Module.TestMod;
using Tests.Util;
using UnityEngine;

namespace Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync
{
    // 歯車の同期テストが共有する世界: 歯車機械と発電機(入力が変わる網)と、発電機—シャフト—大歯車—小歯車(作り直す網)
    // The world shared by the gear sync tests: a gear machine with a generator (the network whose inputs change) and generator - shaft - big gear - small gear (the network that gets rebuilt)
    public static class GearSyncPacketTestUtil
    {
        public const int WarmUpTicks = 8;
        public static readonly Vector3Int ShaftPosition = new(10, 0, 1);

        public static ServiceProvider CreateServer()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            return serviceProvider;
        }

        // 返り値は、入力を変える側の発電機
        // Returns the generator whose output the tests change
        public static SimpleGearGeneratorComponent BuildGearWorldAndWarmUp()
        {
            Place(ForUnitTestModBlockId.GearMachine, Vector3Int.zero);
            var generator = Place(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(0, 0, 1)).GetComponent<SimpleGearGeneratorComponent>();
            Place(ForUnitTestModBlockId.InfinityTorqueSimpleGearGenerator, new Vector3Int(10, 0, 0));
            Place(ForUnitTestModBlockId.Shaft, ShaftPosition);
            Place(ForUnitTestModBlockId.BigGear, new Vector3Int(9, -1, 2));
            Place(ForUnitTestModBlockId.Teeth10RequireTorqueTestGear, new Vector3Int(12, 0, 2));
            generator.SetGenerateRpm(10f);
            generator.SetGenerateTorque(100f);
            for (var i = 0; i < WarmUpTicks; i++) GameUpdater.UpdateOneTick();
            Assert.Greater(generator.CurrentRpm.AsPrimitive(), 0f, "the machine network is turning after the warm-up");
            return generator;
        }

        public static GearNetworkFullState CaptureServer()
        {
            return ServerContext.GetService<GearNetworkDatastore>().CaptureFullState();
        }

        public static uint ServerHash()
        {
            return ServerContext.GetService<GearNetworkDatastore>().ComputeStateHash();
        }

        public static uint HashOf(GearNetworkReplica replica)
        {
            return GearNetworkStateHash.Compute(replica.Graph);
        }

        public static bool IsGearTickEvent(EventMessagePack eventMessagePack)
        {
            return eventMessagePack.Tag == GearNetworkTickEventPacket.TickDiffEventTag || eventMessagePack.Tag == GearNetworkTickEventPacket.RebuiltFullStateEventTag;
        }

        private static IBlock Place(BlockId blockId, Vector3Int position)
        {
            Assert.IsTrue(ServerContext.WorldBlockDatastore.TryAddBlock(blockId, position, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var block), $"placed {blockId} at {position}");
            return block;
        }

        // tick末尾(別スレッド処理の流し込み)でシャフトを撤去または置き直し、歯車網の作り直しを起こす
        // Removes or re-places the shaft at the tick end (the other-thread drain), triggering a gear network rebuild
        public sealed class ToggleShaftAtTickEnd : IServerThreadAction
        {
            private readonly bool _remove;

            public ToggleShaftAtTickEnd(bool remove)
            {
                _remove = remove;
            }

            public void Run()
            {
                if (_remove) ServerContext.WorldBlockDatastore.RemoveBlock(ShaftPosition, BlockRemoveReason.ManualRemove);
                else Place(ForUnitTestModBlockId.Shaft, ShaftPosition);
            }

            public void OnServerStopped() { }
        }
    }
}
