using System.Collections.Generic;
using System.IO;
using System.Linq;
using Core.Update;
using Game.Block.Blocks.RocketLaunchPad;
using Game.Block.Interface.Extension;
using Game.Block.Interface.State;
using Game.Context;
using Game.Orbit;
using Game.Paths;
using Game.SaveLoad.Interface;
using Game.SaveLoad.Json;
using Game.SaveLoad.Json.WorldVersions;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Server.Boot;
using Tests.CombinedTest.Game.SaveLoad;
using Tests.Module.TestMod;
using Tests.Util;
using Tests.Util.Rocket;
using UniRx;
using UnityEngine;

namespace Tests.CombinedTest.Game.RocketLaunchPad.Regression
{
    // 版14で打ち上げ中のまま保存された発射台が、移行連鎖と復元を通って警告なしで待機になり成果を保つことを検証
    // Verify a pad saved mid-launch at version 14 loads through migration and restore as idle without warnings, keeping its outputs
    public class RocketLaunchPadV14LaunchingMigrationLoadTest
    {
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

        [Test]
        public void 版14の打ち上げ中セーブは警告なしで待機になり成果が残り二重に出ないTest()
        {
            // 到着済みで成果が出力口にある現行セーブを、版14の打ち上げ中（成果を出し終え積荷なし）の形へ書き換える
            // Rewrite a current save with arrived outputs into the version-14 launching shape: outputs delivered, no cargo
            var save = BuildArrivedSave();
            var padState = RocketLaunchPadSaveTestUtil.State(save);
            var outputsBefore = (JArray)padState["outputItems"].DeepClone();
            Assert.Greater(outputsBefore.Sum(item => item["count"].Value<int>()), 0);
            padState["phase"] = 5;
            padState["remainingSeconds"] = 12.5;
            padState["cargoPayload"] = new JObject { ["itemGuid"] = "00000000-0000-0000-0000-000000000000", ["count"] = 0 };
            padState["cargoMaterials"] = new JArray();
            save["worldVersion"] = 14;

            // 一時ファイルを実セーブパスに指定し、本番と同じ入口で読む。到着の購読は読込前から張る
            // Load through the production entry point from a temporary file, subscribing to arrivals before the load
            Directory.CreateDirectory(_archiveRoot);
            var sourcePath = WorldDataDirectory.FromWorldRoot(_archiveRoot).SaveJsonFilePath;
            File.WriteAllText(sourcePath, save.ToString());
            var options = new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory)
            {
                worldDataDirectory = WorldDataDirectory.FromServerDataMap(TestModDirectory.ForUnitTestModDirectory, sourcePath),
            };
            var (_, loadProvider) = new MoorestechServerDIContainerGenerator().Create(options);
            var arrivals = 0;
            using var subscription = loadProvider.GetRequiredService<IOrbitalArrivalService>().OnOrbitalArrival.Subscribe(_ => arrivals++);
            var problems = new List<string>();
            void Collect(string message, string stackTrace, LogType type)
            {
                // 合成セーブに世界作成日時が無いことの警告は発射台と無関係なので除く
                // Skip the world-creation-time warning, which is unrelated to the pad and caused by the synthetic save
                if (type != LogType.Log && !message.Contains("世界作成日時")) problems.Add($"{type}: {message}");
            }
            Application.logMessageReceived += Collect;
            loadProvider.GetRequiredService<IWorldSaveDataLoader>().LoadOrInitialize();
            Application.logMessageReceived -= Collect;

            // 警告ゼロで待機になり、出力口の成果は保存のまま
            // Idle with zero warnings, and the output slots are exactly as saved
            Assert.IsEmpty(problems, string.Join("\n", problems));
            var pad = ServerContext.WorldBlockDatastore.GetBlock(Vector3Int.zero);
            var processor = pad.GetComponent<RocketLaunchPadProcessorComponent>();
            Assert.AreEqual(RocketLaunchPadPhase.Idle, RocketLaunchPadTestUtil.ReadState(processor).Phase);
            var resaved = JObject.Parse(loadProvider.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
            Assert.AreEqual(WorldSaveAllInfo.CurrentVersion, resaved["worldVersion"].Value<int>());
            Assert.IsTrue(JToken.DeepEquals(outputsBefore, RocketLaunchPadSaveTestUtil.State(resaved)["outputItems"]));

            // その後いくらtickを回しても到着は再通知されず、成果も増えない
            // However long it runs afterwards, no arrival is re-announced and the outputs never grow
            GameUpdater.RunFrames(300);
            var outputsAfter = RocketLaunchPadSaveTestUtil.Capture(pad).OutputItems.Sum(item => item.Count);
            Assert.AreEqual(0, arrivals);
            Assert.AreEqual(outputsBefore.Sum(item => item["count"].Value<int>()), outputsAfter);
        }

        private static JObject BuildArrivedSave()
        {
            var (_, services) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var pad = RocketLaunchPadTestUtil.PlacePoweredPad(Vector3Int.zero, 100);
            RocketLaunchPadTestUtil.SelectCargoAndFillOneLaunch(pad, ForUnitTestItemId.SatellitePayloadId, 1);
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.AwaitingBuildCommand, 5));
            var processor = pad.GetComponent<RocketLaunchPadProcessorComponent>();
            processor.RequestBuild();
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.AwaitingLaunchCommand, 40));
            processor.RequestLaunch();
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Launching, 5));
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Idle, 5000));
            return JObject.Parse(SaveLoadJsonTestHelper.AssembleSaveJson(services));
        }
    }
}
