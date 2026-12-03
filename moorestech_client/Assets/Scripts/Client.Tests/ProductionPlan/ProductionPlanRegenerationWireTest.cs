using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using MessagePack;
using NUnit.Framework;
using Server.Event.EventReceive.ProductionPlan;
using UnityEngine;

namespace Client.Tests.ProductionPlan
{
    /// <summary>
    /// 再生の設定と箱の位置が、送る形と受ける形を往復しても工程キーごとに戻ることを確かめる
    /// Verifies regeneration settings and box positions survive the wire round trip per process key
    /// </summary>
    public class ProductionPlanRegenerationWireTest
    {
        private static readonly MaterialKey Zeolite = MaterialKey.Item(Guid.Parse("30000000-0000-4000-8000-000000000001"));
        private static readonly Guid Recipe = Guid.Parse("30000000-0000-4000-8000-0000000000a1");
        private static readonly Guid Module = Guid.Parse("30000000-0000-4000-8000-0000000000c1");

        [Test]
        public void 再生の設定と位置が往復し通常の位置と取り違えない()
        {
            var regeneration = ProcessKey.Regeneration(Zeolite, Recipe);
            var plan = new ProductionPlanSnapshot(Guid.Parse("30000000-0000-4000-8000-0000000000d1"), "再生", new[] { new PlanTarget(Zeolite.Guid, 10) }, AutoBeltChoice.Instance,
                Array.Empty<PlanProcessSetting>(),
                new[] { new PlanRegenerationSetting(regeneration, new[] { Module, Guid.Empty }), PlanRegenerationSetting.Default(ProcessKey.Regeneration(Zeolite, Guid.NewGuid())) },
                new[] { new PlanNodePosition(ProcessKey.Standard(Zeolite), new Vector2(1f, 2f)), new PlanNodePosition(regeneration, new Vector2(-3f, 4f)) });

            var wire = ProductionPlanWireWriter.ToWire(plan);
            Assert.AreEqual(1, wire.RegenerationProcesses.Count, "既定のままの再生の設定は送らない");
            var payload = MessagePackSerializer.Serialize(wire);
            var received = MessagePackSerializer.Deserialize<ProductionPlanMessagePack>(payload);
            var back = ProductionPlanSnapshotConverter.FromWire(new[] { received }).Single();

            CollectionAssert.AreEqual(new[] { Module, Guid.Empty }, back.ModulesOf(regeneration).ToArray());
            CollectionAssert.IsEmpty(back.ModulesOf(ProcessKey.Standard(Zeolite)));
            Assert.IsTrue(back.TryGetNodePosition(regeneration, out var regenerationPosition));
            Assert.AreEqual(new Vector2(-3f, 4f), regenerationPosition);
            Assert.IsTrue(back.TryGetNodePosition(ProcessKey.Standard(Zeolite), out var standardPosition));
            Assert.AreEqual(new Vector2(1f, 2f), standardPosition);
        }

        [Test]
        public void 工程キーは役割と再生レシピで区別する()
        {
            Assert.AreEqual(ProcessKey.Standard(Zeolite), ProcessKey.Standard(Zeolite));
            Assert.AreNotEqual(ProcessKey.Standard(Zeolite), ProcessKey.Regeneration(Zeolite, Recipe));
            Assert.AreNotEqual(ProcessKey.Regeneration(Zeolite, Recipe), ProcessKey.Regeneration(Zeolite, Guid.NewGuid()));
            Assert.AreEqual(Zeolite.ToNodeKey(), ProcessKey.Standard(Zeolite).ToNodeKey(), "通常工程の箱のキーは素材のキーのまま");
            StringAssert.EndsWith($"/regeneration:{Recipe:N}", ProcessKey.Regeneration(Zeolite, Recipe).ToNodeKey());
        }
    }
}
