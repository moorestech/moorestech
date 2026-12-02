using System;
using System.Linq;
using Game.ProductionPlan;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive.ProductionPlan;
using Server.Protocol.PacketResponse;
using Tests.CombinedTest.Server.PacketTest.Event;
using Tests.Module.TestMod;
using Tests.UnitTest.Game.ProductionPlan;

namespace Tests.CombinedTest.Server.PacketTest
{
    public class ProductionPlanProtocolTest
    {
        private const int Editor = 1;
        private const int Viewer = 2;
        private static readonly Guid PlanA = Guid.Parse("10000000-0000-4000-8000-000000000001");

        [Test]
        public void 追加すると応答は成功で全員へ一覧の放送が届く()
        {
            var (packet, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var editorSink = EventTestUtil.RegisterCaptureSink(serviceProvider, Editor);
            var viewerSink = EventTestUtil.RegisterCaptureSink(serviceProvider, Viewer);

            var request = ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack.CreateUpsert(ProductionPlanMessagePack.FromJson(ProductionPlanDatastoreTest.Plan(PlanA, "鉄", 30)));
            var response = Send<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack>(packet, request, Editor);
            Assert.AreEqual(ProductionPlanEditResult.Success, response.Result);

            foreach (var sink in new[] { editorSink, viewerSink })
            {
                var events = sink.TakeAll().Where(e => e.Tag == ProductionPlanEventPacket.EventTag).ToList();
                Assert.AreEqual(1, events.Count);
                var list = MessagePackSerializer.Deserialize<ProductionPlanListMessagePack>(events[0].Payload);
                Assert.AreEqual("鉄", list.Plans.Single().Name);
            }
        }

        [Test]
        public void 拒否された編集は応答で理由の種類を返し放送しない()
        {
            var (packet, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var viewerSink = EventTestUtil.RegisterCaptureSink(serviceProvider, Viewer);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("ProductionPlanDatastore"));

            var response = Send<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack>(packet, ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack.CreateDelete(PlanA), Editor);
            Assert.AreEqual(ProductionPlanEditResult.NotFound, response.Result);
            Assert.IsFalse(viewerSink.TakeAll().Any(e => e.Tag == ProductionPlanEventPacket.EventTag));
        }

        [Test]
        public void 一覧取得は保持している計画を全部返す()
        {
            var (packet, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            serviceProvider.GetService<IProductionPlanMutation>().Upsert(ProductionPlanDatastoreTest.Plan(PlanA, "鉄", 30));

            var response = Send<ProductionPlanListProtocol.ProductionPlanListResponseMessagePack>(packet, new ProductionPlanListProtocol.ProductionPlanListRequestMessagePack(), Viewer);
            Assert.AreEqual(PlanA, response.Plans.Single().ToJson().PlanGuid);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 目標の列または列内の要素が欠けた編集は拒否を返す(bool missingElement)
        {
            var (packet, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var viewerSink = EventTestUtil.RegisterCaptureSink(serviceProvider, Viewer);
            var plan = ProductionPlanMessagePack.FromJson(ProductionPlanDatastoreTest.Plan(PlanA, "鉄", 30));
            if (missingElement) plan.Targets[0] = null;
            else plan.Targets = null;
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("ProductionPlanDatastore"));

            var request = ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack.CreateUpsert(plan);
            var response = Send<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack>(packet, request, Editor);
            Assert.AreEqual(ProductionPlanEditResult.Invalid, response.Result);
            Assert.IsFalse(viewerSink.TakeAll().Any(e => e.Tag == ProductionPlanEventPacket.EventTag));
        }

        [Test]
        public void 削除済みの計画を更新しても復活させず放送しない()
        {
            var (packet, services) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var sink = EventTestUtil.RegisterCaptureSink(services, Editor);
            var plan = ProductionPlanMessagePack.FromJson(ProductionPlanDatastoreTest.Plan(PlanA, "鉄", 30));
            var add = ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack.CreateUpsert(plan);
            var delete = ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack.CreateDelete(PlanA);
            Assert.AreEqual(ProductionPlanEditResult.Success, Send<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack>(packet, add, Editor).Result);
            Assert.AreEqual(ProductionPlanEditResult.Success, Send<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack>(packet, delete, Viewer).Result);
            sink.TakeAll();

            var lateEdit = ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack.CreateUpsert(plan);
            var response = Send<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack>(packet, lateEdit, Editor);
            Assert.AreEqual(ProductionPlanEditResult.NotFound, response.Result);
            Assert.IsEmpty(services.GetRequiredService<IProductionPlanLookup>().Plans);
            Assert.IsFalse(sink.TakeAll().Any(e => e.Tag == ProductionPlanEventPacket.EventTag));
        }

        private static T Send<T>(global::Server.Protocol.PacketResponseCreator packet, object request, int playerId)
        {
            var payload = MessagePackSerializer.Serialize(request);
            var responses = packet.GetPacketResponse(payload, Tests.Util.PlayerIdentity.BoundPacketContext.Bind(playerId));
            return MessagePackSerializer.Deserialize<T>(responses.Single());
        }
    }
}
