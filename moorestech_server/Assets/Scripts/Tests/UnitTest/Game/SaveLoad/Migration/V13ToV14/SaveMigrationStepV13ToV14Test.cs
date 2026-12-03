using System.Text.RegularExpressions;
using Game.ProductionPlan;
using Game.SaveLoad.Migration;
using Game.SaveLoad.Migration.Steps.V13ToV14;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.UnitTest.Game.SaveLoad.Migration.V13ToV14
{
    public class SaveMigrationStepV13ToV14Test
    {
        private const string Plan = "{\"planGuid\":\"10000000-0000-4000-8000-000000000001\",\"name\":\"鉄\",\"targets\":[],\"belt\":{\"mode\":0},\"processes\":[],\"nodePositions\":[]}";

        [Test]
        public void 計画に再生の欄が無ければ空の配列で足すTest()
        {
            var result = new SaveMigrationStepV13ToV14().Migrate(JObject.Parse($"{{\"worldVersion\":13,\"productionPlans\":[{Plan}]}}"));
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            var plan = (JObject)result.Save["productionPlans"][0];
            Assert.AreEqual(0, ((JArray)plan["regenerationProcesses"]).Count);
            Assert.AreEqual(0, ((JArray)plan["regenerationNodePositions"]).Count);
            // 変換後の計画はロードと同じ型変換と検証を通る
            // The converted plan passes the same deserialization and validation as load
            Assert.IsTrue(ProductionPlanValidator.TryValidate(plan.ToObject<ProductionPlanJsonObject>(), out var reason), reason);
        }

        [Test]
        public void 明示nullも空の配列で足すTest()
        {
            var plan = JObject.Parse(Plan);
            plan["regenerationProcesses"] = JValue.CreateNull();
            var result = new SaveMigrationStepV13ToV14().Migrate(new JObject { ["worldVersion"] = 13, ["productionPlans"] = new JArray(plan) });
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.AreEqual(0, ((JArray)result.Save["productionPlans"][0]["regenerationProcesses"]).Count);
        }

        [Test]
        public void 二度流しても既にある欄は変えないTest()
        {
            var save = JObject.Parse($"{{\"worldVersion\":13,\"productionPlans\":[{Plan}]}}");
            var once = new SaveMigrationStepV13ToV14().Migrate(save).Save;
            ((JArray)once["productionPlans"][0]["regenerationProcesses"]).Add(new JObject { ["materialKind"] = 0 });
            var twice = new SaveMigrationStepV13ToV14().Migrate((JObject)once.DeepClone());
            Assert.IsTrue(twice.IsConverted, twice.FailureReason);
            Assert.AreEqual(1, ((JArray)twice.Save["productionPlans"][0]["regenerationProcesses"]).Count);
        }

        [Test]
        public void 配列でない欄は変換を拒むTest()
        {
            var plan = JObject.Parse(Plan);
            plan["regenerationNodePositions"] = 5;
            var save = new JObject { ["worldVersion"] = 13, ["productionPlans"] = new JArray(plan) };
            var original = save.DeepClone();
            LogAssert.Expect(LogType.Warning, new Regex("版13から版14へ変換できません"));
            var result = new SaveMigrationStepV13ToV14().Migrate(save);
            Assert.IsFalse(result.IsConverted);
            StringAssert.Contains("regenerationNodePositions", result.FailureReason);
            Assert.IsTrue(JToken.DeepEquals(original, save));
        }

        [Test]
        public void 計画でない要素と計画0件は素通しするTest()
        {
            var result = new SaveMigrationStepV13ToV14().Migrate(JObject.Parse("{\"worldVersion\":13,\"productionPlans\":[5]}"));
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.AreEqual(5, result.Save["productionPlans"][0].Value<int>());
            Assert.IsTrue(new SaveMigrationStepV13ToV14().Migrate(JObject.Parse("{\"worldVersion\":13,\"productionPlans\":[]}")).IsConverted);
        }

        [Test]
        public void FromVersionは13Test()
        {
            Assert.AreEqual(13, new SaveMigrationStepV13ToV14().FromVersion);
        }
    }
}
