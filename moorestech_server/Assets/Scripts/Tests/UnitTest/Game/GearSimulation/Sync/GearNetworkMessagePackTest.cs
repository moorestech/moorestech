using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.Message;
using Game.Gear.Sync.Replica;
using Game.Gear.Sync.State;
using MessagePack;
using NUnit.Framework;

namespace Tests.UnitTest.Game.GearSimulation.Sync
{
    public class GearNetworkMessagePackTest
    {
        [Test]
        public void 全量は直列化して戻しても同じハッシュの複製になる()
        {
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gear = graphs.AddGear(20, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            var server = graphs.Build();
            GearSimStepper.Step(server);

            var payload = MessagePackSerializer.Serialize(new GearNetworkFullStateMessagePack(7, 42, GearNetworkFullStateCapture.Capture(server)));
            var message = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(payload);

            Assert.AreEqual(7u, message.ServerTick);
            Assert.AreEqual(42u, message.TickSequenceId);
            var replica = GearNetworkReplicaAssembler.Assemble(message.ToFullState());
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(5f, replica.Graph.ReadGear(gear).CurrentRpm);
        }

        [Test]
        public void 差分は直列化して戻しても件数と値と順序が同じ()
        {
            var diff = new GearTickDiff();
            diff.AddGeneratorOutput(3, 12.5f, 4f);
            diff.AddTorqueRequestRate(5, 0.25f);
            diff.AddTorqueRequestRate(5, 0.75f);

            var payload = MessagePackSerializer.Serialize(new GearNetworkTickDiffMessagePack(9, 100, diff));
            var restored = MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(payload).ToDiff();

            Assert.AreEqual(1, restored.GeneratorOutputCount);
            Assert.AreEqual(3, restored.GeneratorGearIndices[0]);
            Assert.AreEqual(12.5f, restored.GeneratorRpms[0]);
            Assert.AreEqual(4f, restored.GeneratorTorques[0]);
            Assert.AreEqual(2, restored.TorqueRequestRateCount);
            Assert.AreEqual(0.25f, restored.TorqueRequestRates[0]);
            Assert.AreEqual(0.75f, restored.TorqueRequestRates[1]);
        }

        [Test]
        public void 空の差分は空の列として往復する()
        {
            var payload = MessagePackSerializer.Serialize(new GearNetworkTickDiffMessagePack(1, 2, new GearTickDiff()));
            var diff = MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(payload).ToDiff();
            Assert.Zero(diff.GeneratorOutputCount);
            Assert.Zero(diff.TorqueRequestRateCount);
        }
    }
}
