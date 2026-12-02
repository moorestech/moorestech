using System;
using System.IO;
using System.Linq;
using Core.Master;
using Mod.Config;
using Mod.Loader;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Tests.Module.TestMod;

namespace Tests.UnitTest.Core.Block.SpaceElevator
{
    public class SpaceElevatorBaseMasterValidationTest
    {
        private const string BaseGuid = "5e1ea7a0-0001-4000-8000-000000000001";
        private const string CableGuid = "5e1ea7a0-0002-4000-8000-000000000001";
        private MasterJsonFileContainer _original;

        [SetUp]
        public void Setup()
        {
            // 実テストModを毎回独立に読み、変更前のマスタを保持する
            // Read the actual test mod independently and keep the unchanged masters
            _original = new MasterJsonFileContainer(ModJsonStringLoader.GetMasterString(CreateResource()));
            MasterHolder.Load(_original);
        }

        [TearDown]
        public void RestoreMaster()
        {
            MasterHolder.Load(_original);
        }

        [Test]
        public void テストmodの拠点はそのまま読める()
        {
            var param = (Mooresmaster.Model.BlocksModule.SpaceElevatorBaseBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.TestSpaceElevatorBase).BlockParam;
            Assert.AreEqual(100, param.FirstElevatorCableCount);
            Assert.AreEqual(2, param.CableCountMultiplierPerConnectedElevator);
        }

        [Test]
        public void 運ぶ積荷にケーブルを入れるとマスタ読込で止まる()
        {
            var container = CreateWith(param => param["carriedPayloads"] = new JArray(new JObject { ["payloadItemGuid"] = CableGuid, ["countPerClimb"] = 50 }));
            var error = Assert.Throws<InvalidOperationException>(() => MasterHolder.Load(container));
            StringAssert.Contains("must not carry its own cable item", error.Message);
        }

        [Test]
        public void どの発射台も運ばないケーブルの拠点はマスタ読込で止まる()
        {
            // launchPayloadsからケーブル行を外す
            // Drop the cable row from launchPayloads
            var configs = ModJsonStringLoader.GetMasterString(CreateResource());
            var fileName = new JsonFileName("blocks");
            var json = JObject.Parse(configs[0].JsonContents[fileName]);
            var pad = json["data"].Single(block => block["blockParam"]?["launchPayloads"] != null);
            var launchPayloads = (JArray)pad["blockParam"]["launchPayloads"];
            launchPayloads.Where(row => (string)row["payloadItemGuid"] == CableGuid).ToList().ForEach(row => row.Remove());
            configs[0].JsonContents[fileName] = json.ToString();

            var error = Assert.Throws<InvalidOperationException>(() => MasterHolder.Load(new MasterJsonFileContainer(configs)));
            StringAssert.Contains("is not in any RocketLaunchPad launchPayloads", error.Message);
        }

        // 4番目の積荷（単位3・報酬7）の個数を変える。出口は1枠
        // Edits the 4th payload (unit 3, reward 7) count; one outlet slot
        [TestCase(4, "count 4 must be a positive multiple of unitCount 3")]
        [TestCase(0, "count 0 must be a positive multiple of unitCount 3")]
        [TestCase(102, "count 102 exceeds level-1 stack 100")]
        [TestCase(45, "outputSlotCount 1 cannot hold one trip of payload")]
        public void 拠点の1回の個数がレートや枠に合わないとマスタ読込で止まる(int countPerClimb, string message)
        {
            var container = CreateWith(param => param["carriedPayloads"][3]["countPerClimb"] = countPerClimb);
            var error = Assert.Throws<InvalidOperationException>(() => MasterHolder.Load(container));
            StringAssert.Contains(message, error.Message);
        }

        [TestCase("firstElevatorCableCount", 0, "firstElevatorCableCount must be >= 1")]
        [TestCase("cableCountMultiplierPerConnectedElevator", 0, "cableCountMultiplierPerConnectedElevator must be >= 1")]
        [TestCase("climbSeconds", 0, "climbSeconds must be finite and >= 1")]
        [TestCase("requiredPower", 0, "requiredPower must be finite and > 0")]
        [TestCase("outputSlotCount", 0, "outputSlotCount must be >= 1")]
        public void 数値が範囲外だとマスタ読込で止まる(string key, int value, string message)
        {
            var container = CreateWith(param => param[key] = value);
            var error = Assert.Throws<InvalidOperationException>(() => MasterHolder.Load(container));
            StringAssert.Contains(message, error.Message);
        }

        [Test]
        public void 拠点ごとに1基目の本数か倍率が違うとマスタ読込で止まる()
        {
            // 拠点を複製し、複製だけ倍率を変える
            // Duplicate the base and change only the copy's multiplier
            var configs = ModJsonStringLoader.GetMasterString(CreateResource());
            var fileName = new JsonFileName("blocks");
            var json = JObject.Parse(configs[0].JsonContents[fileName]);
            var copy = (JObject)json["data"].Single(block => (string)block["blockGuid"] == BaseGuid).DeepClone();
            copy["blockGuid"] = "5e1ea7a0-0002-4000-8000-0000000000ff";
            copy["name"] = "TestSpaceElevatorBaseCopy";
            copy["blockParam"]["cableCountMultiplierPerConnectedElevator"] = 3;
            ((JArray)json["data"]).Add(copy);
            configs[0].JsonContents[fileName] = json.ToString();

            var error = Assert.Throws<InvalidOperationException>(() => MasterHolder.Load(new MasterJsonFileContainer(configs)));
            StringAssert.Contains("must share firstElevatorCableCount and cableCountMultiplierPerConnectedElevator", error.Message);
        }

        private static MasterJsonFileContainer CreateWith(Action<JObject> edit)
        {
            // 拠点JSON変更を通常ロードで検証
            // Verify edited base JSON through the normal loader and its validator
            var configs = ModJsonStringLoader.GetMasterString(CreateResource());
            var fileName = new JsonFileName("blocks");
            var json = JObject.Parse(configs[0].JsonContents[fileName]);
            var elevatorBase = json["data"].Single(block => (string)block["blockGuid"] == BaseGuid);
            edit((JObject)elevatorBase["blockParam"]);
            configs[0].JsonContents[fileName] = json.ToString();
            return new MasterJsonFileContainer(configs);
        }

        private static ModsResource CreateResource()
        {
            return new ModsResource(Path.Combine(TestModDirectory.ForUnitTestModDirectory, "mods"));
        }
    }
}
