using System;
using Game.ProductionPlan;
using Game.SaveLoad.Interface;
using Game.SaveLoad.Json;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using System.Linq;
using Core.Update;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.UnitTest.Game.ProductionPlan;

namespace Tests.CombinedTest.Game
{
    public class ProductionPlanSaveLoadTest
    {
        [TestCase(null, "name")]
        [TestCase(23, "name")]
        [TestCase(true, "name")]
        [TestCase(23, "Name")]
        [TestCase(false, "NAME")]
        [TestCase("別名", "Name")]
        public void JSONの名前が不正な計画だけを取り除き正常な計画を復元する(object invalidName, string propertyName)
        {
            var (_, source) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            source.GetRequiredService<IProductionPlanMutation>().Create(ProductionPlanDatastoreTest.Plan(Guid.NewGuid(), "鉄", 30));
            var save = JObject.Parse(source.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
            var plans = (JArray)save["productionPlans"];
            var broken = (JObject)plans[0].DeepClone();
            if (invalidName == null) broken.Remove("name");
            else broken[propertyName] = JToken.FromObject(invalidName);
            plans.Insert(0, broken);
            save["currentTick"] = 103;

            var (_, loaded) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var loader = (WorldLoaderFromJson)loaded.GetRequiredService<IWorldSaveDataLoader>();
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("saved plan .* Required property 'name'"));
            var skipped = loader.Load(save.ToString());
            StringAssert.Contains("productionPlans[0]", skipped.Single());

            Assert.AreEqual("鉄", loaded.GetRequiredService<IProductionPlanLookup>().Plans.Single().Name);
            Assert.AreEqual(103UL, GameUpdater.CurrentTick);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 生産計画の必須節が無ければ復元前に停止する(bool explicitNull)
        {
            var (_, services) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var save = JObject.Parse(services.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
            if (explicitNull) save["productionPlans"] = JValue.CreateNull();
            else save.Remove("productionPlans");

            var loader = (WorldLoaderFromJson)services.GetRequiredService<IWorldSaveDataLoader>();
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, new System.Text.RegularExpressions.Regex("セーブに productionPlans がありません"));
            var error = Assert.Throws<InvalidOperationException>(() => loader.Load(save.ToString()));
            StringAssert.Contains("productionPlans", error.Message);
        }

        [Test]
        public void セーブとロードで計画が戻る()
        {
            var planGuid = Guid.Parse("10000000-0000-4000-8000-000000000001");
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var plan = ProductionPlanDatastoreTest.Plan(planGuid, "鉄", 30);
            plan.Processes.Add(new ProductionPlanProcessJsonObject(PlanMaterialKindJson.Item, planGuid, PlanMachineModeJson.Recipe, Guid.NewGuid().ToString(), new System.Collections.Generic.List<string> { Guid.NewGuid().ToString(), Guid.Empty.ToString() }, PlanEndpointJson.Supply));
            plan.Belt = ProductionPlanBeltJsonObject.Fixed(Guid.NewGuid());
            plan.NodePositions.Add(new ProductionPlanNodePositionJsonObject(PlanMaterialKindJson.Item, planGuid, 12.5f, -3f));
            serviceProvider.GetService<IProductionPlanMutation>().Create(plan);
            var saveJson = serviceProvider.GetService<AssembleSaveJsonText>().AssembleSaveJson();
            StringAssert.Contains("\"productionPlans\"", saveJson);

            var (_, loaded) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            (loaded.GetService<IWorldSaveDataLoader>() as WorldLoaderFromJson).Load(saveJson);

            var restored = loaded.GetService<IProductionPlanLookup>().Plans;
            Assert.AreEqual(1, restored.Count);
            Assert.IsTrue(JToken.DeepEquals(JToken.FromObject(plan), JToken.FromObject(restored.Single())));
        }
    }
}
