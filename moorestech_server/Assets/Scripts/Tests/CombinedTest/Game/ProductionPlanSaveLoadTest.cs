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
        public void 生JSONで名前が重複した計画だけを除外する(bool useArrayAlias)
        {
            var (_, source) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            source.GetRequiredService<IProductionPlanMutation>().Create(ProductionPlanDatastoreTest.Plan(Guid.NewGuid(), "鉄", 30));
            var save = JObject.Parse(source.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
            save["currentTick"] = 103;
            var plans = save["productionPlans"].ToString(Newtonsoft.Json.Formatting.None);
            var valid = save["productionPlans"][0].ToString(Newtonsoft.Json.Formatting.None);
            var broken = valid.Replace("\"name\":", "\"name\":23,\"name\":");
            var raw = save.ToString(Newtonsoft.Json.Formatting.None).Replace(plans, $"[{broken},{valid}]");

            if (useArrayAlias) raw = raw.Replace("\"productionPlans\":[", "\"productionPlans\":[],\"ProductionPlans\":[");

            var (_, loaded) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var loader = (WorldLoaderFromJson)loaded.GetRequiredService<IWorldSaveDataLoader>();
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlans.*Required property 'name' occurs more than once"));
            StringAssert.Contains("productionPlans[0]", loader.Load(raw).Single());
            Assert.AreEqual("鉄", loaded.GetRequiredService<IProductionPlanLookup>().Plans.Single().Name);
            Assert.AreEqual(103UL, GameUpdater.CurrentTick);
        }

        [Test]
        public void 範囲外の列挙値を持つ計画だけを除外し参加者向けの理由を残す()
        {
            var (_, services) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var save = JObject.Parse(services.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
            var valid = JToken.FromObject(ProductionPlanDatastoreTest.Plan(Guid.NewGuid(), "鉄", 30));
            var broken = valid.DeepClone();
            broken["belt"]["mode"] = 4294967296L;
            save["productionPlans"] = new JArray(broken, valid);

            var loader = (WorldLoaderFromJson)services.GetRequiredService<IWorldSaveDataLoader>();
            var issues = loader.Load(save);
            StringAssert.Contains("productionPlans[0]", issues.Single());
            StringAssert.Contains("4294967296", issues.Single());
            CollectionAssert.AreEqual(issues, services.GetRequiredService<IMissingMasterPruneReportLookup>().SkippedProductionPlans);
            Assert.AreEqual("鉄", services.GetRequiredService<IProductionPlanLookup>().Plans.Single().Name);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 自動選定に添えられたIDだけを保存から除く(bool load)
        {
            var id = Guid.NewGuid();
            var (_, services) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var plan = ProductionPlanDatastoreTest.Plan(id, "鉄", 30);
            plan.Belt.BlockGuidStr = "unused belt";
            plan.StandardProcesses.Add(new ProductionPlanStandardProcessJsonObject(PlanMaterialKindJson.Item, id, PlanMachineModeJson.Auto, "unused choice", new System.Collections.Generic.List<string> { Guid.Empty.ToString() }, PlanEndpointJson.Supply));

            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("discarded blockGuid from automatic belt"));
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("discarded choiceGuid for automatic process"));
            if (load)
            {
                var save = JObject.Parse(services.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
                save["productionPlans"] = new JArray(JToken.FromObject(plan));
                ((WorldLoaderFromJson)services.GetRequiredService<IWorldSaveDataLoader>()).Load(save.ToString());
            }
            else
            {
                Assert.AreEqual(ProductionPlanEditResult.Success, services.GetRequiredService<IProductionPlanMutation>().Create(plan));
            }

            var result = services.GetRequiredService<IProductionPlanLookup>().Plans.Single();
            Assert.IsNull(result.Belt.BlockGuidStr);
            Assert.IsNull(result.StandardProcesses.Single().ChoiceGuidStr);
            Assert.AreEqual(30d, result.Targets.Single().PerMinute);
            Assert.AreEqual(PlanEndpointJson.Supply, result.StandardProcesses.Single().Endpoint);
            Assert.AreEqual(Guid.Empty.ToString(), result.StandardProcesses.Single().ModuleItemGuidStrs.Single());
            Assert.AreEqual("unused choice", plan.StandardProcesses.Single().ChoiceGuidStr);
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
            plan.StandardProcesses.Add(new ProductionPlanStandardProcessJsonObject(PlanMaterialKindJson.Item, planGuid, PlanMachineModeJson.Recipe, Guid.NewGuid().ToString(), new System.Collections.Generic.List<string> { Guid.NewGuid().ToString(), Guid.Empty.ToString() }, PlanEndpointJson.Supply));
            plan.Belt = ProductionPlanBeltJsonObject.Fixed(Guid.NewGuid());
            plan.StandardNodePositions.Add(new ProductionPlanStandardNodePositionJsonObject(PlanMaterialKindJson.Item, planGuid, 12.5f, -3f));
            var recipeGuid = Guid.Parse("10000000-0000-4000-8000-0000000000a1");
            var moduleGuid = Guid.Parse("10000000-0000-4000-8000-0000000000c1");
            plan.RegenerationProcesses.Add(new ProductionPlanRegenerationProcessJsonObject(PlanMaterialKindJson.Fluid, planGuid, recipeGuid, new System.Collections.Generic.List<string> { moduleGuid.ToString() }));
            plan.RegenerationNodePositions.Add(new ProductionPlanRegenerationNodePositionJsonObject(PlanMaterialKindJson.Fluid, planGuid, recipeGuid, -40f, 8f));
            Assert.AreEqual(ProductionPlanEditResult.Success, serviceProvider.GetService<IProductionPlanMutation>().Create(plan));
            var saveJson = serviceProvider.GetService<AssembleSaveJsonText>().AssembleSaveJson();
            StringAssert.Contains("\"productionPlans\"", saveJson);

            // 保存ファイルのキーと座標はモデルの再シリアライズを介さず確かめる
            // Check the saved keys and coordinates directly in the JSON
            var json = JObject.Parse(saveJson)["productionPlans"].Single();
            var savedSetting = json["regenerationProcesses"].Single();
            Assert.AreEqual((int)PlanMaterialKindJson.Fluid, savedSetting["materialKind"].Value<int>());
            Assert.AreEqual(planGuid.ToString(), savedSetting["materialGuid"].Value<string>());
            Assert.AreEqual(recipeGuid.ToString(), savedSetting["recipeGuid"].Value<string>());
            Assert.AreEqual(moduleGuid.ToString(), savedSetting["moduleItemGuids"].Single().Value<string>());
            var savedPosition = json["regenerationNodePositions"].Single();
            Assert.AreEqual((int)PlanMaterialKindJson.Fluid, savedPosition["materialKind"].Value<int>());
            Assert.AreEqual(planGuid.ToString(), savedPosition["materialGuid"].Value<string>());
            Assert.AreEqual(recipeGuid.ToString(), savedPosition["recipeGuid"].Value<string>());
            Assert.AreEqual(-40f, savedPosition["x"].Value<float>());
            Assert.AreEqual(8f, savedPosition["y"].Value<float>());

            var (_, loaded) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            (loaded.GetService<IWorldSaveDataLoader>() as WorldLoaderFromJson).Load(saveJson);

            var restored = loaded.GetService<IProductionPlanLookup>().Plans;
            Assert.AreEqual(1, restored.Count);
            var loadedPlan = restored.Single();
            Assert.IsTrue(JToken.DeepEquals(JToken.FromObject(plan), JToken.FromObject(loadedPlan)));
            var loadedSetting = loadedPlan.RegenerationProcesses.Single();
            Assert.AreEqual(PlanMaterialKindJson.Fluid, loadedSetting.MaterialKind);
            Assert.AreEqual(planGuid.ToString(), loadedSetting.MaterialGuidStr);
            Assert.AreEqual(recipeGuid.ToString(), loadedSetting.RecipeGuidStr);
            Assert.AreEqual(moduleGuid.ToString(), loadedSetting.ModuleItemGuidStrs.Single());
            var loadedPosition = loadedPlan.RegenerationNodePositions.Single();
            Assert.AreEqual(PlanMaterialKindJson.Fluid, loadedPosition.MaterialKind);
            Assert.AreEqual(planGuid.ToString(), loadedPosition.MaterialGuidStr);
            Assert.AreEqual(recipeGuid.ToString(), loadedPosition.RecipeGuidStr);
            Assert.AreEqual(-40f, loadedPosition.X);
            Assert.AreEqual(8f, loadedPosition.Y);
        }
    }
}
