using System;
using System.Text.RegularExpressions;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using MessagePack;
using NUnit.Framework;
using Server.Event.EventReceive.ProductionPlan;
using UnityEngine;
using UnityEngine.TestTools;

namespace Client.Tests.ProductionPlan
{
    public class ProductionPlanSnapshotConverterTest
    {
        private static readonly Guid PlanGuid = Guid.Parse("10000000-0000-4000-8000-000000000001");
        private static readonly MaterialKey Ingot = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a003"));
        private static readonly MaterialKey Water = MaterialKey.Fluid(Guid.Parse("00000000-0000-0000-0000-00000000a005"));
        private static readonly Guid Recipe = Guid.Parse("00000000-0000-0000-0000-00000000b002");
        private static readonly Guid Belt = Guid.Parse("00000000-0000-0000-0000-0000000c0001");
        private static readonly Guid Module = Guid.Parse("00000000-0000-0000-1234-000000000001");

        [Test]
        public void 書いて読むと同じ計画に戻る()
        {
            var plan = new ProductionPlanSnapshot(PlanGuid, "鉄", new[] { new PlanTarget(Ingot.Guid, 30) }, new FixedBeltChoice(Belt),
                new[]
                {
                    new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(Recipe), new[] { Module }, ProcessEndpoint.Produce),
                    new PlanStandardProcessSetting(Water, new ManualSourceChoice(Recipe), new[] { Guid.Empty, Module }, ProcessEndpoint.Supply),
                },
                Array.Empty<PlanRegenerationSetting>(),
                new[] { new PlanNodePosition(ProcessKey.Standard(Ingot), new Vector2(12.5f, -3f)) });

            var payload = MessagePackSerializer.Serialize(ProductionPlanWireWriter.ToWire(plan));
            var wire = MessagePackSerializer.Deserialize<ProductionPlanMessagePack>(payload);
            var restored = ProductionPlanSnapshotConverter.FromWire(new[] { wire })[0];

            Assert.AreEqual(PlanGuid, restored.PlanGuid);
            Assert.AreEqual("鉄", restored.Name);
            Assert.AreEqual(Ingot.Guid, restored.Targets[0].ItemGuid);
            Assert.AreEqual(30d, restored.Targets[0].PerMinute);
            Assert.AreEqual(Belt, ((FixedBeltChoice)restored.Belt).BlockGuid);
            Assert.AreEqual(Recipe, ((ManualRecipeChoice)restored.GetStandardProcessSetting(Ingot).Machine).RecipeGuid);
            Assert.AreEqual(Module, restored.GetStandardProcessSetting(Ingot).ModuleItemGuids[0]);
            var water = restored.GetStandardProcessSetting(Water);
            Assert.AreEqual(Recipe, ((ManualSourceChoice)water.Machine).BlockGuid);
            CollectionAssert.AreEqual(new[] { Guid.Empty, Module }, water.ModuleItemGuids);
            Assert.AreEqual(ProcessEndpoint.Supply, water.Endpoint);
            Assert.IsTrue(restored.TryGetNodePosition(ProcessKey.Standard(Ingot), out var position));
            Assert.AreEqual(new Vector2(12.5f, -3f), position);
        }

        [Test]
        public void 既定のままの工程は書かない()
        {
            var plan = new ProductionPlanSnapshot(PlanGuid, "鉄", Array.Empty<PlanTarget>(), AutoBeltChoice.Instance, new[] { PlanStandardProcessSetting.Default(Ingot) }, Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());
            Assert.AreEqual(0, ProductionPlanWireWriter.ToWire(plan).StandardProcesses.Count);
        }

        [Test]
        public void 形の悪い計画は捨ててログに出す()
        {
            var broken = ProductionPlanWireWriter.ToWire(new ProductionPlanSnapshot(PlanGuid, "鉄", Array.Empty<PlanTarget>(), AutoBeltChoice.Instance, Array.Empty<PlanStandardProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>()));
            broken.PlanGuidStr = "not-a-guid";
            LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanSnapshotConverter"));
            Assert.AreEqual(0, ProductionPlanSnapshotConverter.FromWire(new[] { broken }).Count);
        }
    }
}
