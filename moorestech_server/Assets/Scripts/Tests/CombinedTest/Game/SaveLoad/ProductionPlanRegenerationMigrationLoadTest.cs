using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Game.Paths;
using Game.ProductionPlan;
using Game.SaveLoad.Interface;
using Game.SaveLoad.Json;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.UnitTest.Game.ProductionPlan;

namespace Tests.CombinedTest.Game.SaveLoad
{
    // 版13の計画入りセーブが実ロードで版14へ上がり、計画が再生の空欄つきで戻ることを検証
    // Verify a version-13 save with a plan loads as version 14 and the plan returns with empty regeneration sections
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

        [TestCase("productionPlans")]
        [TestCase("ProductionPlans")]
        public void 版13の計画は再生の空欄を足してロードされる(string sectionName)
        {
            var original = BuildVersion13Save().ToString();

            // 一時ファイルをセーブパスにしてゲーム起動と同じ経路でロード
            // Load through the same path as game start with a temporary file as the save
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

            // 計画は目標と工程の設定を保ったまま、再生の欄は空で戻る
            // The plan keeps its targets and process settings; regeneration sections come back empty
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

            // 原本は版13として退避され、再保存は現在版
            // The original is archived as version 13 and the re-save is at the current version
            Assert.AreEqual(original, File.ReadAllText(configuredDirectory.BackupSaveJsonPath(13)));
            var resaved = JObject.Parse(loadProvider.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
            Assert.AreEqual(14, resaved["worldVersion"].Value<int>());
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
                save.Remove("productionPlans");
                save[sectionName] = plans;
                save["worldVersion"] = 13;
                return save;
            }

            #endregion
        }
    }
}
