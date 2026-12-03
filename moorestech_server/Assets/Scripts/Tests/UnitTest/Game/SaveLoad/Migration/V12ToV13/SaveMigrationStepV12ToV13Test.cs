using System.Text.RegularExpressions;
using Game.SaveLoad.Migration.Steps.V12ToV13;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.UnitTest.Game.SaveLoad.Migration.V12ToV13
{
    public class SaveMigrationStepV12ToV13Test
    {
        [Test]
        public void 節が無ければ空の配列で足すTest()
        {
            var result = new SaveMigrationStepV12ToV13().Migrate(JObject.Parse("{\"worldVersion\":12,\"world\":[]}"));
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.AreEqual(0, ((JArray)result.Save["productionPlans"]).Count);
        }

        [Test]
        public void 明示nullも空の配列で足すTest()
        {
            var result = new SaveMigrationStepV12ToV13().Migrate(JObject.Parse("{\"worldVersion\":12,\"productionPlans\":null}"));
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.AreEqual(0, ((JArray)result.Save["productionPlans"]).Count);
        }

        [Test]
        public void 配列があれば素通しするTest()
        {
            var result = new SaveMigrationStepV12ToV13().Migrate(JObject.Parse("{\"worldVersion\":12,\"productionPlans\":[{\"name\":\"x\"}]}"));
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.AreEqual("x", result.Save["productionPlans"][0]["name"].Value<string>());
        }

        [Test]
        public void 配列でない節は変換を拒むTest()
        {
            var save = JObject.Parse("{\"worldVersion\":12,\"productionPlans\":5}");
            var original = save.DeepClone();
            LogAssert.Expect(LogType.Warning, new Regex("版12から版13へ変換できません"));
            var result = new SaveMigrationStepV12ToV13().Migrate(save);
            Assert.IsFalse(result.IsConverted);
            StringAssert.Contains("productionPlans", result.FailureReason);
            Assert.IsTrue(JToken.DeepEquals(original, save));
        }

        [Test]
        public void FromVersionは12Test()
        {
            Assert.AreEqual(12, new SaveMigrationStepV12ToV13().FromVersion);
        }
    }
}
