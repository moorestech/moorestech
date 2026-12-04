using System.Collections.Generic;
using System.Linq;
using Game.Gear.Common;
using NUnit.Framework;
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 歯車網の計算を作り直しても、場面ごとの記録が作り直す前と同じであることを確かめる
    // Verifies each scenario's record stays the same as before the gear computation rewrite
    public class GearCharacterizationTest
    {
        [Test]
        public void 発電機の起動と停止の記録が変わらない()
        {
            Check("GeneratorStartStop", GearCharacterizationGolden.GeneratorStartStop, GearCharacterizationScenarios.GeneratorStartStop());
        }

        [Test]
        public void 消費側の要求変化と過負荷停止の記録が変わらない()
        {
            var lines = GearCharacterizationScenarios.ConsumerDemandChange();
            Check("ConsumerDemandChange", GearCharacterizationGolden.ConsumerDemandChange, lines);
            // 場面が狙いどおり過負荷停止まで進んでいること(正解の記録が空振りでないこと)
            // The scenario must actually reach the overload stop, so the reference is not a no-op record
            Assert.IsTrue(lines.Any(line => line.EndsWith(GearNetworkStopReason.OverRequirePower.ToString())), "overload stop reached");
        }

        [Test]
        public void 撤去と設置による再構築の記録が変わらない()
        {
            var lines = GearCharacterizationScenarios.RebuildOnRemoveAndAdd();
            Check("RebuildOnRemoveAndAdd", GearCharacterizationGolden.RebuildOnRemoveAndAdd, lines);
            Assert.IsTrue(lines.Any(line => line.EndsWith(GearNetworkStopReason.NoGenerator.ToString())), "gears cut off from the generator");
        }

        [Test]
        public void ロック停止の記録が変わらない()
        {
            var lines = GearCharacterizationScenarios.LockedByRatioConflict();
            Check("LockedByRatioConflict", GearCharacterizationGolden.LockedByRatioConflict, lines);
            Assert.IsTrue(lines.Any(line => line.EndsWith(GearNetworkStopReason.Rocked.ToString())), "locked");
        }

        // 記録をそのまま貼れる形でログへ出してから照合する
        // Logs the record in a paste-ready form, then compares
        private static void Check(string name, string[] golden, IReadOnlyList<string> actual)
        {
            Debug.Log($"[GearCharacterization] {name}\n" + string.Join("\n", actual.Select(line => $"            \"{line}\",")));
            GearCharacterizationTrace.AssertMatches(golden, actual);
        }
    }
}
