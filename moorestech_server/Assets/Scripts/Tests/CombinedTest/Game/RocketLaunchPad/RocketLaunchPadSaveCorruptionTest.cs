using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Core.Item.Interface;
using Core.Update;
using Core.Master;
using Game.Block.Blocks.RocketLaunchPad;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Block.Interface.State;
using Game.Context;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Tests.Module.TestMod;
using Tests.Util.Rocket;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.CombinedTest.Game.RocketLaunchPad
{
    public class RocketLaunchPadSaveCorruptionTest
    {
        [Test]
        public void 入れ口の無い実在品は回収欄に保持する()
        {
            var save = RocketLaunchPadSaveTestUtil.CreateSavedWorld(RocketLaunchPadPhase.Building);
            var state = RocketLaunchPadSaveTestUtil.State(save);
            var item = new ItemStackSaveJsonObject(ServerContext.ItemStackFactory.Create(ForUnitTestItemId.ComputeDataId, 1));
            ((JArray)state["inputItems"]).Add(JObject.FromObject(item));
            var loaded = RocketLaunchPadSaveTestUtil.Load(save);
            Assert.AreEqual(1, loaded.GetComponent<IOpenableBlockInventoryComponent>().InventoryItems.Where(stack => stack.Id == ForUnitTestItemId.ComputeDataId).Sum(stack => stack.Count));
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(3)]
        [TestCase(10)]
        public void 空か未登録か一便と異なる個数の積荷は警告して待機に戻す(int count)
        {
            var save = RocketLaunchPadSaveTestUtil.CreateSavedWorld(RocketLaunchPadPhase.Building);
            var state = RocketLaunchPadSaveTestUtil.State(save);
            var itemId = count == 0 ? ItemMaster.EmptyItemId : count == 1 ? ForUnitTestItemId.ComputeDataId : ForUnitTestItemId.CablePayloadId;
            state["cargoPayload"] = JObject.FromObject(new ItemStackSaveJsonObject(ServerContext.ItemStackFactory.Create(itemId, count)));
            LogAssert.Expect(LogType.Warning, new Regex("現在の表に合わない"));
            LogAssert.Expect(LogType.Warning, new Regex("スロットへ戻します"));
            var loaded = RocketLaunchPadSaveTestUtil.Load(save);
            Assert.AreEqual(RocketLaunchPadPhase.Idle, RocketLaunchPadTestUtil.ReadState(loaded.GetComponent<RocketLaunchPadProcessorComponent>()).Phase);
            Assert.IsEmpty(loaded.GetComponent<RocketLaunchPadProcessorComponent>().GetRefundItems());
            if (0 < count) Assert.IsTrue(loaded.GetComponent<IOpenableBlockInventoryComponent>().InventoryItems.Any(stack => stack.Id == itemId && stack.Count == count));
        }


        [Test]
        public void 不明な段階は警告して待機へ戻る()
        {
            var save = RocketLaunchPadSaveTestUtil.CreateSavedWorld(RocketLaunchPadPhase.Building);
            RocketLaunchPadSaveTestUtil.State(save)["phase"] = 99;
            LogAssert.Expect(LogType.Warning, new Regex("段階の値が不明"));
            var loaded = RocketLaunchPadSaveTestUtil.Load(save);
            Assert.AreEqual(RocketLaunchPadPhase.Idle, RocketLaunchPadTestUtil.ReadState(loaded.GetComponent<RocketLaunchPadProcessorComponent>()).Phase);
        }

        [TestCase("cargoPayload")]
        [TestCase("cargoMaterials")]
        [TestCase("inputItems")]
        [TestCase("outputItems")]
        public void 上限超過の実在品は生成前に拒否する(string field)
        {
            var save = RocketLaunchPadSaveTestUtil.CreateSavedWorld(RocketLaunchPadPhase.Building);
            var state = RocketLaunchPadSaveTestUtil.State(save);
            if (field == "cargoPayload") state[field]["count"] = 101;
            else if (field == "cargoMaterials") state[field][0]["count"] = 101;
            else
            {
                var item = JObject.FromObject(new ItemStackSaveJsonObject(ServerContext.ItemStackFactory.Create(ForUnitTestItemId.ComputeDataId, 1)));
                item["count"] = 101;
                if (field == "outputItems") { state[field][0] = item.DeepClone(); state[field][1] = item.DeepClone(); }
                ((JArray)state[field]).Add(item);
            }
            LogAssert.Expect(LogType.Error, new Regex("実在品.*ロードを拒否"));
            Assert.Throws<Exception>(() => RocketLaunchPadSaveTestUtil.Load(save));
        }

        // 個数ゼロでも実体化前にGUID構文を検証する
        // Validate GUID syntax before materialization even for zero counts
        [TestCase("cargoMaterials", "broken-guid")]
        [TestCase("cargoMaterials", null)]
        [TestCase("outputItems", "broken-guid")]
        [TestCase("outputItems", null)]
        [TestCase("cargoMaterials", "00000000-0000-0000-0000-000000000000")]
        [TestCase("outputItems", "00000000-0000-0000-0000-000000000000")]
        public void 個数ゼロのGUIDを生成前に検証する(string field, string guid)
        {
            var save = RocketLaunchPadSaveTestUtil.CreateSavedWorld(RocketLaunchPadPhase.Building);
            var item = new JObject { ["count"] = 0 };
            if (guid != null) item["itemGuid"] = guid;
            RocketLaunchPadSaveTestUtil.State(save)[field][0] = item;
            var valid = guid == "00000000-0000-0000-0000-000000000000";
            if (field == "cargoMaterials")
            {
                LogAssert.Expect(LogType.Warning, new Regex("現在の表に合わない"));
                LogAssert.Expect(LogType.Warning, new Regex("打ち上げられない"));
            }
            else if (!valid) LogAssert.Expect(LogType.Warning, new Regex("復元できない品"));
            var loaded = RocketLaunchPadSaveTestUtil.Load(save);
            Assert.AreEqual(field == "cargoMaterials" ? RocketLaunchPadPhase.Idle : RocketLaunchPadPhase.Building,
                RocketLaunchPadTestUtil.ReadState(loaded.GetComponent<RocketLaunchPadProcessorComponent>()).Phase);
            var restored = JObject.FromObject(RocketLaunchPadSaveTestUtil.Capture(loaded));
            if (field == "outputItems") Assert.AreEqual(0, (int)restored[field][0]["count"]);
            if (!valid && field == "cargoMaterials") Assert.IsEmpty(loaded.GetComponent<RocketLaunchPadProcessorComponent>().GetRefundItems());
        }

        [Test]
        public void 段階の欠落を警告して待機へ戻る()
        {
            var save = RocketLaunchPadSaveTestUtil.CreateSavedWorld(RocketLaunchPadPhase.Building);
            var state = RocketLaunchPadSaveTestUtil.State(save);
            state["cargoPayload"] = JObject.FromObject(new ItemStackSaveJsonObject(ServerContext.ItemStackFactory.CreatEmpty()));
            state["cargoMaterials"] = new JArray();
            state.Property("phase").Remove();
            LogAssert.Expect(LogType.Warning, new Regex("段階の値が不明"));
            var loaded = RocketLaunchPadSaveTestUtil.Load(save);
            Assert.AreEqual(RocketLaunchPadPhase.Idle, RocketLaunchPadTestUtil.ReadState(loaded.GetComponent<RocketLaunchPadProcessorComponent>()).Phase);
        }

        [Test]
        public void 打ち上げ中の残り時間が負なら警告して一tickへ直す()
        {
            var loaded = LoadLaunchingSave(-1d, "残り時間が0以下のため1tick");
            Assert.AreEqual(GameUpdater.SecondsPerTick, RocketLaunchPadSaveTestUtil.Capture(loaded).RemainingSeconds);
            GameUpdater.RunFrames(1);
            Assert.AreEqual(RocketLaunchPadPhase.Idle, RocketLaunchPadTestUtil.ReadState(loaded.GetComponent<RocketLaunchPadProcessorComponent>()).Phase);
        }

        [Test]
        public void 打ち上げ中の残り0は警告せず到着待ちとして復元し次のtickで到着する()
        {
            // 残り0は上昇し終えた到着待ち。進捗は1で、出力口が空いているので次のtickで到着する
            // Zero remaining is the post-ascent arrival wait; progress is 1 and the empty outputs let it arrive on the next tick
            var loaded = LoadLaunchingSave(0d, null);
            Assert.AreEqual(0d, RocketLaunchPadSaveTestUtil.Capture(loaded).RemainingSeconds);
            Assert.AreEqual(1f, RocketLaunchPadTestUtil.ReadState(loaded.GetComponent<RocketLaunchPadProcessorComponent>()).Progress);
            GameUpdater.RunFrames(1);
            Assert.AreEqual(RocketLaunchPadPhase.Idle, RocketLaunchPadTestUtil.ReadState(loaded.GetComponent<RocketLaunchPadProcessorComponent>()).Phase);
        }

        // 建造中のセーブを、積荷表どおりの積荷だけを持つ打ち上げ中へ書き換えて読む
        // Rewrite a building save into launching with only the table-valid payload, then load it
        private static IBlock LoadLaunchingSave(double remainingSeconds, string expectedWarning)
        {
            var save = RocketLaunchPadSaveTestUtil.CreateSavedWorld(RocketLaunchPadPhase.Building);
            var state = RocketLaunchPadSaveTestUtil.State(save);
            state["phase"] = (int)RocketLaunchPadPhase.Launching;
            state["remainingSeconds"] = remainingSeconds;
            state["cargoMaterials"] = new JArray();
            if (expectedWarning != null) LogAssert.Expect(LogType.Warning, new Regex(expectedWarning));
            var padWarnings = new List<string>();
            void Collect(string message, string stackTrace, LogType type) { if (type != LogType.Log && message.Contains("発射台")) padWarnings.Add(message); }
            Application.logMessageReceived += Collect;
            var loaded = RocketLaunchPadSaveTestUtil.Load(save);
            Application.logMessageReceived -= Collect;
            if (expectedWarning == null) Assert.IsEmpty(padWarnings, string.Join("\n", padWarnings));
            Assert.AreEqual(RocketLaunchPadPhase.Launching, RocketLaunchPadTestUtil.ReadState(loaded.GetComponent<RocketLaunchPadProcessorComponent>()).Phase);
            return loaded;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void 打ち上げ中に資材が残るか積荷の個数が違えば警告して待機へ戻し実在品をスロットへ戻す(bool leaveMaterials)
        {
            // 上昇中は資材を使い切り積荷表どおりの積荷だけを持つので、どちらに外れても壊れたセーブ
            // Ascent holds only a table-valid payload with no materials, so either deviation marks a broken save
            var save = RocketLaunchPadSaveTestUtil.CreateSavedWorld(RocketLaunchPadPhase.Building);
            var state = RocketLaunchPadSaveTestUtil.State(save);
            state["phase"] = (int)RocketLaunchPadPhase.Launching;
            state["remainingSeconds"] = 1d;
            if (!leaveMaterials)
            {
                state["cargoPayload"] = JObject.FromObject(new ItemStackSaveJsonObject(ServerContext.ItemStackFactory.Create(ForUnitTestItemId.CablePayloadId, 3)));
                state["cargoMaterials"] = new JArray();
            }
            var savedTotal = state["inputItems"].Concat(state["outputItems"]).Concat(state["cargoMaterials"]).Append(state["cargoPayload"]).Sum(item => item["count"].Value<int>());
            LogAssert.Expect(LogType.Warning, new Regex("現在の表に合わない"));
            LogAssert.Expect(LogType.Warning, new Regex("発射台のセーブを待機として読み込みます"));
            var loaded = RocketLaunchPadSaveTestUtil.Load(save);

            // 待機に戻り、積荷と資材は失われずスロットへ戻る
            // It returns to idle, and payload and materials go back to slots without loss
            Assert.AreEqual(RocketLaunchPadPhase.Idle, RocketLaunchPadTestUtil.ReadState(loaded.GetComponent<RocketLaunchPadProcessorComponent>()).Phase);
            Assert.IsEmpty(loaded.GetComponent<RocketLaunchPadProcessorComponent>().GetRefundItems());
            Assert.AreEqual(savedTotal, loaded.GetComponent<IOpenableBlockInventoryComponent>().InventoryItems.Sum(stack => stack.Count));
            if (!leaveMaterials) Assert.IsTrue(loaded.GetComponent<IOpenableBlockInventoryComponent>().InventoryItems.Any(stack => stack.Id == ForUnitTestItemId.CablePayloadId && stack.Count == 3));
        }
    }
}
