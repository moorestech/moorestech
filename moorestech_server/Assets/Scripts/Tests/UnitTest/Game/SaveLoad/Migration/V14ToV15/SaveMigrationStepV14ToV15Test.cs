using System.Text.RegularExpressions;
using Game.SaveLoad.Migration.Steps.V14ToV15;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.UnitTest.Game.SaveLoad.Migration.V14ToV15
{
    // 版14の打ち上げ中の発射台は待機へ直り、他の段階は変わらないことを検証
    // Verify version-14 launching pads become idle while other phases stay unchanged
    public class SaveMigrationStepV14ToV15Test
    {
        private const string LaunchPadSaveKey = "Game.Block.Blocks.RocketLaunchPad.RocketLaunchPadProcessorComponent";
        private const string PayloadGuid = "00000000-0000-0000-0000-000000000777";

        [Test]
        public void 積荷を持たない打ち上げ中は待機へ直すTest()
        {
            var output = new JArray(new JObject { ["itemGuid"] = PayloadGuid, ["count"] = 20 });
            var padState = PadState(5, 12.5, 0, output);
            var save = new JObject { ["worldVersion"] = 14, ["world"] = new JArray(WorldBlock(new JObject { [LaunchPadSaveKey] = padState })) };
            LogAssert.Expect(LogType.Log, new Regex("版14から版15へ変換しました"));

            var result = new SaveMigrationStepV14ToV15().Migrate(save);

            // 段階と残り時間だけが変わり、出力口の成果は残る
            // Only phase and remaining time change; outputs stay
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            var migrated = (JObject)result.Save["world"][0]["state"][LaunchPadSaveKey];
            Assert.AreEqual(0, migrated["phase"].Value<int>());
            Assert.AreEqual(0d, migrated["remainingSeconds"].Value<double>());
            Assert.IsTrue(JToken.DeepEquals(output, migrated["outputItems"]));
        }

        [TestCase(2, 1)]
        [TestCase(0, 0)]
        public void 打ち上げ中以外の段階は変えないTest(int phase, int payloadCount)
        {
            var save = new JObject { ["worldVersion"] = 14, ["world"] = new JArray(WorldBlock(new JObject { [LaunchPadSaveKey] = PadState(phase, 3.0, payloadCount, new JArray()) })) };
            var expected = save.DeepClone();
            LogAssert.Expect(LogType.Log, new Regex("版14から版15へ変換しました"));

            var result = new SaveMigrationStepV14ToV15().Migrate(save);

            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.IsTrue(JToken.DeepEquals(expected, result.Save));
        }

        [Test]
        public void intに収まらない段階値の発射台は例外にせず素通りするTest()
        {
            var save = new JObject { ["worldVersion"] = 14, ["world"] = new JArray(WorldBlock(new JObject { [LaunchPadSaveKey] = new JObject { ["phase"] = 2147483648L } })) };
            var expected = save.DeepClone();
            LogAssert.Expect(LogType.Log, new Regex("版14から版15へ変換しました"));

            var result = new SaveMigrationStepV14ToV15().Migrate(save);

            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.IsTrue(JToken.DeepEquals(expected, result.Save));
        }

        [Test]
        public void 発射台のstateがオブジェクトでなければ変換を失敗で返すTest()
        {
            // 変換できない形は例外でなく失敗理由で返す
            // An unconvertible shape is returned as a failure reason, not an exception
            var save = new JObject { ["worldVersion"] = 14, ["world"] = new JArray(WorldBlock(new JObject { [LaunchPadSaveKey] = "broken" })) };
            LogAssert.Expect(LogType.Warning, new Regex("版14から版15へ変換できません"));

            var result = new SaveMigrationStepV14ToV15().Migrate(save);

            Assert.IsFalse(result.IsConverted);
        }

        [Test]
        public void 発射台の無いセーブは内容を変えないTest()
        {
            var save = new JObject { ["worldVersion"] = 14, ["world"] = new JArray(WorldBlock(null)) };
            var expected = save.DeepClone();

            var result = new SaveMigrationStepV14ToV15().Migrate(save);

            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.IsTrue(JToken.DeepEquals(expected, result.Save));
        }

        private static JObject PadState(int phase, double remainingSeconds, int payloadCount, JArray outputItems)
        {
            var payloadGuid = payloadCount == 0 ? "00000000-0000-0000-0000-000000000000" : PayloadGuid;
            return new JObject
            {
                ["phase"] = phase,
                ["remainingSeconds"] = remainingSeconds,
                ["cargoPayload"] = new JObject { ["itemGuid"] = payloadGuid, ["count"] = payloadCount },
                ["cargoMaterials"] = new JArray(),
                ["inputItems"] = new JArray(),
                ["outputItems"] = outputItems,
            };
        }

        private static JObject WorldBlock(JObject state)
        {
            return new JObject { ["blockGuid"] = "00000000-0000-0000-0000-000000000124", ["instanceId"] = 1, ["X"] = 0, ["Y"] = 0, ["Z"] = 0, ["direction"] = 0, ["state"] = state };
        }
    }
}
