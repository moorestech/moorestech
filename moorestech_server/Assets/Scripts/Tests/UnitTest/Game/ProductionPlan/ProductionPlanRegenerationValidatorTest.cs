using System;
using System.Collections.Generic;
using Game.ProductionPlan;
using NUnit.Framework;

namespace Tests.UnitTest.Game.ProductionPlan
{
    /// <summary>
    /// 再生工程の欄の形の検証（素材＋再生レシピで一意・通常と合わせた件数の上限）
    /// Shape checks for the regeneration sections (unique per material and recycling recipe, size cap shared with standard)
    /// </summary>
    public class ProductionPlanRegenerationValidatorTest
    {
        private static readonly Guid Material = Guid.Parse("20000000-0000-4000-8000-000000000001");
        private static readonly Guid RecipeA = Guid.Parse("20000000-0000-4000-8000-0000000000a1");
        private static readonly Guid RecipeB = Guid.Parse("20000000-0000-4000-8000-0000000000b1");

        [Test]
        public void 同じ素材でも再生レシピが違えば並べられ同じ組は重複で拒む()
        {
            var plan = ProductionPlanDatastoreTest.Plan(Guid.NewGuid(), "再生", 10);
            plan.RegenerationProcesses.Add(Process(RecipeA));
            plan.RegenerationProcesses.Add(Process(RecipeB));
            plan.RegenerationNodePositions.Add(new ProductionPlanRegenerationNodePositionJsonObject(PlanMaterialKindJson.Item, Material, RecipeA, 1f, 2f));
            plan.RegenerationNodePositions.Add(new ProductionPlanRegenerationNodePositionJsonObject(PlanMaterialKindJson.Item, Material, RecipeB, 2f, 3f));
            plan.StandardNodePositions.Add(new ProductionPlanStandardNodePositionJsonObject(PlanMaterialKindJson.Item, Material, 3f, 4f));
            Assert.IsTrue(ProductionPlanValidator.TryValidate(plan, out var reason), reason);

            plan.RegenerationProcesses.Add(Process(RecipeA));
            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out reason));
            StringAssert.Contains("regeneration process", reason);
            StringAssert.Contains("duplicated", reason);

            plan.RegenerationProcesses.RemoveAt(2);
            plan.RegenerationNodePositions.Add(new ProductionPlanRegenerationNodePositionJsonObject(PlanMaterialKindJson.Item, Material, RecipeA, 4f, 5f));
            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out reason));
            StringAssert.Contains("regeneration node position", reason);
            StringAssert.Contains("duplicated", reason);
        }

        [Test]
        public void 再生レシピの無い欄と壊れたモジュールは拒む()
        {
            var plan = ProductionPlanDatastoreTest.Plan(Guid.NewGuid(), "再生", 10);
            plan.RegenerationProcesses.Add(new ProductionPlanRegenerationProcessJsonObject(PlanMaterialKindJson.Item, Material, Guid.Empty, new List<string>()));
            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out _));

            plan.RegenerationProcesses.Clear();
            plan.RegenerationProcesses.Add(new ProductionPlanRegenerationProcessJsonObject(PlanMaterialKindJson.Item, Material, RecipeA, new List<string> { "x" }));
            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out _));
        }

        [Test]
        public void 件数の上限は通常と再生の合計で数える()
        {
            var plan = ProductionPlanDatastoreTest.Plan(Guid.NewGuid(), "再生", 10);
            for (var i = 0; i < ProductionPlanValidator.MaxProcesses; i++)
            {
                var recipe = Guid.NewGuid();
                plan.RegenerationProcesses.Add(Process(recipe));
                plan.RegenerationNodePositions.Add(new ProductionPlanRegenerationNodePositionJsonObject(PlanMaterialKindJson.Item, Material, recipe, i, 0f));
            }
            Assert.IsTrue(ProductionPlanValidator.TryValidate(plan, out var reason), reason);

            plan.StandardNodePositions.Add(new ProductionPlanStandardNodePositionJsonObject(PlanMaterialKindJson.Item, Material, 0f, 0f));
            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out reason));
            StringAssert.Contains("nodePositions", reason);

            plan.StandardNodePositions.Clear();
            plan.StandardProcesses.Add(new ProductionPlanStandardProcessJsonObject(PlanMaterialKindJson.Item, Material, PlanMachineModeJson.Auto, null, new List<string>(), PlanEndpointJson.Produce));
            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out reason));
            StringAssert.Contains("processes", reason);
        }

        private static ProductionPlanRegenerationProcessJsonObject Process(Guid recipe) =>
            new(PlanMaterialKindJson.Item, Material, recipe, new List<string> { Guid.Empty.ToString() });
    }
}
