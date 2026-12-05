using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Paths;
using Game.ProductionPlan;
using Game.SaveLoad.Interface;
using Game.SaveLoad.Json;
using Game.SaveLoad.Json.WorldVersions;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.UnitTest.Game.ProductionPlan;

namespace Tests.CombinedTest.Game.SaveLoad
{
    // 版13を実ロードで版14へ移行し再生欄の空を確認
    // Checks that a real v13 load migrates to v14 and initializes empty regeneration fields.
    public class ProductionPlanRegenerationMigrationLoadTest
    {
        private static readonly Guid PlanGuid = Guid.Parse("10000000-0000-4000-8000-000000000013");
        private string _archiveRoot;

        [SetUp]
        public void SetUp()
        {
            _archiveRoot = SaveLoadPreparerTestFixture.ArchiveRootForThisRun();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_archiveRoot)) Directory.Delete(_archiveRoot, true);
        }

        [TestCase("productionPlans", null)]
        [TestCase("productionPlans", "regenerationNodePositions")]
        [TestCase("productionPlans", "RegenerationProcesses")]
        [TestCase("ProductionPlans", null)]
        public void 版13の計画は再生の空欄を足してロードされる(string sectionName, string invalidField)
        {
            var original = BuildVersion13Save().ToString();

            // 一時セーブをゲーム起動と同じ経路で読む
            // Load the temporary save through the game startup path.
            Directory.CreateDirectory(_archiveRoot);
            var sourcePath = WorldDataDirectory.FromWorldRoot(_archiveRoot).SaveJsonFilePath;
            File.WriteAllText(sourcePath, original);
            var options = new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory)
            {
                worldDataDirectory = WorldDataDirectory.FromServerDataMap(TestModDirectory.ForUnitTestModDirectory, sourcePath),
            };
            var (_, loadProvider) = new MoorestechServerDIContainerGenerator().Create(options);
            var configuredDirectory = loadProvider.GetRequiredService<WorldDataDirectory>();
            Assert.AreEqual(sourcePath, configuredDirectory.SaveJsonFilePath);
            loadProvider.GetRequiredService<IWorldSaveDataLoader>().LoadOrInitialize();

            // 既存設定を維持し再生欄は空
            // Preserve existing plan data and leave regeneration fields empty.
            var plan = loadProvider.GetRequiredService<IProductionPlanLookup>().Plans.Single();
            Assert.AreEqual(PlanGuid, plan.PlanGuid);
            Assert.AreEqual("鉄", plan.Name);
            Assert.AreEqual(30d, plan.Targets.Single().PerMinute);
            Assert.AreEqual(12.5f, plan.StandardNodePositions.Single().X);
            Assert.AreEqual(-3f, plan.StandardNodePositions.Single().Y);
            Assert.AreEqual(PlanGuid.ToString(), plan.StandardProcesses.Single().MaterialGuidStr);
            Assert.AreEqual(PlanEndpointJson.Supply, plan.StandardProcesses.Single().Endpoint);
            Assert.AreEqual(0, plan.RegenerationProcesses.Count);
            Assert.AreEqual(0, plan.RegenerationNodePositions.Count);

            // 版13の原本を退避し現行版で再保存
            // Archive the v13 original and re-save at the current version.
            Assert.AreEqual(original, File.ReadAllText(configuredDirectory.BackupSaveJsonPath(13)));
            var resaved = JObject.Parse(loadProvider.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
            Assert.AreEqual(WorldSaveAllInfo.CurrentVersion, resaved["worldVersion"].Value<int>());
            var resavedPlan = resaved["productionPlans"][0];
            Assert.IsEmpty((JArray)resavedPlan["regenerationProcesses"]);
            Assert.IsEmpty((JArray)resavedPlan["regenerationNodePositions"]);

            #region Internal

            // 現行のセーブに計画を1件作り、再生の欄を消して版13へ戻す
            // Create one plan in a current save, then drop the regeneration sections and stamp version 13
            JObject BuildVersion13Save()
            {
                var (_, provider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
                var plan = ProductionPlanDatastoreTest.Plan(PlanGuid, "鉄", 30);
                plan.StandardNodePositions.Add(new ProductionPlanStandardNodePositionJsonObject(PlanMaterialKindJson.Item, PlanGuid, 12.5f, -3f));
                plan.StandardProcesses.Add(new ProductionPlanStandardProcessJsonObject(PlanMaterialKindJson.Item, PlanGuid, PlanMachineModeJson.Auto, null, new List<string>(), PlanEndpointJson.Supply));
                Assert.AreEqual(ProductionPlanEditResult.Success, provider.GetRequiredService<IProductionPlanMutation>().Create(plan));
                var save = JObject.Parse(provider.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
                var plans = (JArray)save["productionPlans"];
                var entry = (JObject)plans.Single();
                entry.Remove("regenerationProcesses");
                entry.Remove("regenerationNodePositions");
                if (invalidField != null)
                {
                    var invalid = (JObject)entry.DeepClone();
                    invalid["planGuid"] = Guid.NewGuid().ToString();
                    invalid[invalidField] = new JObject();
                    plans.Insert(0, invalid);
                }
                save.Remove("productionPlans");
                save[sectionName] = plans;
                save["worldVersion"] = 13;
                return save;
            }

            #endregion
        }
    }
}
