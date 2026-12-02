using System;
using Game.ProductionPlan;
using Game.SaveLoad.Interface;
using Game.SaveLoad.Json;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using System.Linq;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.UnitTest.Game.ProductionPlan;

namespace Tests.CombinedTest.Game
{
    public class ProductionPlanSaveLoadTest
    {
        [Test]
        public void JSONで名前を失った計画だけを取り除き正常な計画を復元する()
        {
            var (_, source) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            source.GetRequiredService<IProductionPlanMutation>().Upsert(ProductionPlanDatastoreTest.Plan(Guid.NewGuid(), "鉄", 30));
            var save = JObject.Parse(source.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
            var plans = (JArray)save["productionPlans"];
            var broken = (JObject)plans[0].DeepClone();
            broken.Remove("name");
            plans.Insert(0, broken);

            var (_, loaded) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var loader = (WorldLoaderFromJson)loaded.GetRequiredService<IWorldSaveDataLoader>();
            loader.Load(save.ToString());

            Assert.AreEqual("鉄", loaded.GetRequiredService<IProductionPlanLookup>().Plans.Single().Name);
        }

        [Test]
        public void セーブとロードで計画が戻る()
        {
            var planGuid = Guid.Parse("10000000-0000-4000-8000-000000000001");
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var plan = ProductionPlanDatastoreTest.Plan(planGuid, "鉄", 30);
            plan.Processes.Add(new ProductionPlanProcessJsonObject(PlanMaterialKindJson.Item, planGuid, PlanMachineModeJson.Auto, null, new System.Collections.Generic.List<string>(), PlanEndpointJson.Supply));
            plan.NodePositions.Add(new ProductionPlanNodePositionJsonObject(PlanMaterialKindJson.Item, planGuid, 12.5f, -3f));
            serviceProvider.GetService<IProductionPlanMutation>().Upsert(plan);
            var saveJson = serviceProvider.GetService<AssembleSaveJsonText>().AssembleSaveJson();
            StringAssert.Contains("\"productionPlans\"", saveJson);

            var (_, loaded) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            (loaded.GetService<IWorldSaveDataLoader>() as WorldLoaderFromJson).Load(saveJson);

            var restored = loaded.GetService<IProductionPlanLookup>().Plans;
            Assert.AreEqual(1, restored.Count);
            Assert.AreEqual("鉄", restored[0].Name);
            Assert.AreEqual(PlanEndpointJson.Supply, restored[0].Processes[0].Endpoint);
            Assert.AreEqual(12.5f, restored[0].NodePositions[0].X);
        }
    }
}
