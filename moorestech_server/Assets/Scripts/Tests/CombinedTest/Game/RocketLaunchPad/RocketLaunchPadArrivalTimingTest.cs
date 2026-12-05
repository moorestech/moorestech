using System.Linq;
using Core.Update;
using Game.Block.Blocks.RocketLaunchPad;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Block.Interface.State;
using Game.Context;
using Game.Orbit;
using Mooresmaster.Model.BlocksModule;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.Util.Rocket;
using UniRx;
using UnityEngine;

namespace Tests.CombinedTest.Game.RocketLaunchPad
{
    public class RocketLaunchPadArrivalTimingTest
    {
        [SetUp]
        public void Setup()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [Test]
        public void 成果と軌道到着は上昇し終えたtickで出る()
        {
            ServerContext.GetService<RocketLaunchHistory>().RecordLaunch();
            var pad = RocketLaunchPadTestUtil.PlacePoweredPad(Vector3Int.zero, 100);
            RocketLaunchPadTestUtil.SelectCargoAndFillOneLaunch(pad, ForUnitTestItemId.SatellitePayloadId, 1);
            var processor = pad.GetComponent<RocketLaunchPadProcessorComponent>();
            var inventory = pad.GetComponent<IOpenableBlockInventoryComponent>();
            var outputStart = RocketLaunchPadTestUtil.GetLayout(pad).OutputSlotStart;
            var arrivals = 0;
            using var sub = ServerContext.GetService<IOrbitalArrivalService>().OnOrbitalArrival.Subscribe(_ => arrivals++);
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Launching, 2000));

            // 上昇中の各tickでは到着もしないし成果も出ない
            // No arrival and no outputs on any tick of the ascent
            var ascentTicks = (int)GameUpdater.SecondsToTicks(((RocketLaunchPadBlockParam)pad.BlockMasterElement.BlockParam).LaunchSeconds);
            var launchingTicks = 0;
            while (RocketLaunchPadTestUtil.ReadState(processor).Phase == RocketLaunchPadPhase.Launching)
            {
                if (ascentTicks < ++launchingTicks) Assert.Fail($"上昇が{ascentTicks}tickで終わらず打ち上げ中のままです");
                Assert.AreEqual(0, arrivals);
                Assert.IsTrue(inventory.InventoryItems.Skip(outputStart).All(item => item.Count == 0));
                GameUpdater.UpdateOneTick();
            }
            Assert.AreEqual(ascentTicks, launchingTicks);
            Assert.AreEqual(RocketLaunchPadPhase.Idle, RocketLaunchPadTestUtil.ReadState(processor).Phase);
            Assert.AreEqual(1, arrivals);
            Assert.IsTrue(inventory.InventoryItems.Skip(outputStart).Any(item => 0 < item.Count));
        }
    }
}
