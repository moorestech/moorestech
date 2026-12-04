using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Game.ProductionPlan;
using NUnit.Framework;
using UniRx;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.UnitTest.Game.ProductionPlan
{
    public class ProductionPlanDatastoreTest
    {
        private static readonly Guid PlanA = Guid.Parse("10000000-0000-4000-8000-000000000001");
        private static readonly Guid ItemA = Guid.Parse("00000000-0000-0000-1234-000000000001");

        [Test]
        public void 追加と同じGuidでの上書きと削除が一覧と通知に出る()
        {
            var datastore = new ProductionPlanDatastore();
            var changes = 0;
            datastore.OnPlansChanged.Subscribe(_ => changes++);

            Assert.AreEqual(ProductionPlanEditResult.Success, datastore.Create(Plan(PlanA, "鉄", 30)));
            Assert.AreEqual(ProductionPlanEditResult.Success, datastore.Update(Plan(PlanA, "鉄板", 60)));
            Assert.AreEqual(1, datastore.Plans.Count);
            Assert.AreEqual("鉄板", datastore.Plans[0].Name);
            Assert.AreEqual(60d, datastore.Plans[0].Targets[0].PerMinute);

            Assert.AreEqual(ProductionPlanEditResult.Success, datastore.Delete(PlanA));
            Assert.AreEqual(0, datastore.Plans.Count);
            Assert.AreEqual(3, changes);
        }

        [Test]
        public void 無いGuidの削除はNotFoundで通知しない()
        {
            var datastore = new ProductionPlanDatastore();
            var changes = 0;
            datastore.OnPlansChanged.Subscribe(_ => changes++);
            LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanDatastore"));
            Assert.AreEqual(ProductionPlanEditResult.NotFound, datastore.Delete(PlanA));
            Assert.AreEqual(0, changes);
        }

        [TestCase("", 30d)]
        [TestCase("名前", 0d)]
        [TestCase("名前", double.NaN)]
        public void 形の悪い計画は拒否して理由をログに出す(string name, double perMinute)
        {
            var datastore = new ProductionPlanDatastore();
            LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanDatastore"));
            Assert.AreEqual(ProductionPlanEditResult.Invalid, datastore.Create(Plan(PlanA, name, perMinute)));
            Assert.AreEqual(0, datastore.Plans.Count);
        }

        [TestCase(40, 32, true)]
        [TestCase(41, 32, false)]
        [TestCase(40, 33, false)]
        public void 作成と更新は名前と目標の上限を検証する(int nameLength, int targetCount, bool accepted)
        {
            var store = new ProductionPlanDatastore();
            var plan = Plan(PlanA, new string('a', nameLength), 30);
            while (plan.Targets.Count < targetCount) plan.Targets.Add(new ProductionPlanTargetJsonObject(Guid.NewGuid(), 1));
            var expected = accepted ? ProductionPlanEditResult.Success : ProductionPlanEditResult.Invalid;
            if (!accepted) LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanDatastore"));
            Assert.AreEqual(expected, store.Create(plan));
            if (!accepted) Assert.AreEqual(ProductionPlanEditResult.Success, store.Create(Plan(PlanA, "元", 1)));
            if (!accepted) LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanDatastore"));
            Assert.AreEqual(expected, store.Update(plan));
        }

        [Test]
        public void 上限を超える新しい計画は拒否する()
        {
            var datastore = new ProductionPlanDatastore();
            for (var i = 0; i < ProductionPlanValidator.MaxPlans; i++) datastore.Create(Plan(Guid.NewGuid(), $"p{i}", 1));
            LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanDatastore"));
            Assert.AreEqual(ProductionPlanEditResult.TooManyPlans, datastore.Create(Plan(Guid.NewGuid(), "over", 1)));
        }

        [Test]
        public void モジュールの空の枠を含む工程は通る()
        {
            // 4 枠の機械で枠 0 だけにモジュールを入れた形（残りは Guid.Empty）。クライアントの受信も同じ検証を通る
            // A 4-slot machine with only slot 0 filled (the rest Guid.Empty); the client's receive path runs the same validation
            var datastore = new ProductionPlanDatastore();
            var plan = Plan(PlanA, "鉄", 30);
            var empty = Guid.Empty.ToString();
            plan.StandardProcesses.Add(new ProductionPlanStandardProcessJsonObject(PlanMaterialKindJson.Item, ItemA, PlanMachineModeJson.Auto, null, new List<string> { ItemA.ToString(), empty, empty, empty }, PlanEndpointJson.Produce));
            Assert.AreEqual(ProductionPlanEditResult.Success, datastore.Create(plan));
            Assert.IsTrue(ProductionPlanValidator.TryValidate(plan, out var reason), reason);
        }

        [Test]
        public void ロードは形の悪い計画だけを捨ててログに出す()
        {
            var datastore = new ProductionPlanDatastore();
            LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanDatastore"));
            datastore.LoadPlans(new List<ProductionPlanJsonObject> { Plan(PlanA, "鉄", 30), Plan(Guid.NewGuid(), "", 30) }, new Dictionary<int, string>());
            Assert.AreEqual(1, datastore.Plans.Count);
        }

        [Test]
        public void 表記だけが違う同一素材への目標は拒否する()
        {
            var plan = Plan(PlanA, "鉄", 30);
            var duplicate = new ProductionPlanTargetJsonObject(ItemA, 60);
            duplicate.ItemGuidStr = ItemA.ToString("N");
            plan.Targets.Add(duplicate);

            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out var reason));
            StringAssert.Contains("duplicated", reason);
        }

        [Test]
        public void 同一素材の箱位置を二重に設定できない()
        {
            var plan = Plan(PlanA, "鉄", 30);
            plan.StandardNodePositions.Add(new ProductionPlanStandardNodePositionJsonObject(PlanMaterialKindJson.Item, ItemA, 1f, 2f));
            plan.StandardNodePositions.Add(new ProductionPlanStandardNodePositionJsonObject(PlanMaterialKindJson.Item, ItemA, 3f, 4f));

            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out var reason));
            StringAssert.Contains("duplicated", reason);
        }

        [Test]
        public void 異なる有効な65件をロードしても先頭64件を保持する()
        {
            var datastore = new ProductionPlanDatastore();
            var plans = Enumerable.Range(0, 65).Select(i => Plan(Guid.NewGuid(), $"計画{i}", 30)).ToList();

            LogAssert.Expect(LogType.Warning, new Regex("saved plan .* already has 64 plans"));
            datastore.LoadPlans(plans, new Dictionary<int, string>());

            CollectionAssert.AreEqual(plans.Take(64).Select(plan => plan.PlanGuid), datastore.Plans.Select(plan => plan.PlanGuid));
        }

        public static ProductionPlanJsonObject Plan(Guid planGuid, string name, double perMinute)
        {
            return new ProductionPlanJsonObject(planGuid, name,
                new List<ProductionPlanTargetJsonObject> { new(ItemA, perMinute) },
                ProductionPlanBeltJsonObject.Auto(),
                new List<ProductionPlanStandardProcessJsonObject>(),
                new List<ProductionPlanStandardNodePositionJsonObject>(),
                new List<ProductionPlanRegenerationProcessJsonObject>(),
                new List<ProductionPlanRegenerationNodePositionJsonObject>());
        }
    }
}
