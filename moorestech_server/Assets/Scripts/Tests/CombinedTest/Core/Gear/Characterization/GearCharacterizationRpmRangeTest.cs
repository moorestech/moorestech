using System.Collections.Generic;
using System.Linq;
using Game.Gear.Common;
using NUnit.Framework;
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 要求トルクの累乗が効く範囲と過負荷からの復帰の記録が、作り直す前と同じであることを確かめる
    // Verifies the records over the rpm range where the power matters, and of the overload recovery, stay the same as before the rewrite
    public class GearCharacterizationRpmRangeTest
    {
        [Test]
        public void 発電機の回転数を基準の前後へ変えた記録が変わらない()
        {
            Check("GeneratorRpmSweep", GearCharacterizationRpmRangeGolden.GeneratorRpmSweep, GearCharacterizationRpmRangeScenarios.GeneratorRpmSweep());
        }

        [Test]
        public void 過負荷停止から復帰する記録が変わらない()
        {
            var lines = GearCharacterizationRpmRangeScenarios.OverloadRecovery();
            Check("OverloadRecovery", GearCharacterizationRpmRangeGolden.OverloadRecovery, lines);
            // 過負荷で止まり、その後に動き出すこと(正解の記録が空振りでないこと)
            // It must stop on overload and run again afterwards, so the reference is not a no-op record
            Assert.IsTrue(lines.First().EndsWith(GearNetworkStopReason.OverRequirePower.ToString()), "overload stop reached");
            Assert.IsTrue(lines.Last().EndsWith(GearNetworkStopReason.None.ToString()), "recovered");
        }

        [Test]
        public void 要求トルクの式の記録が変わらない()
        {
            var lines = GearCharacterizationRpmRangeScenarios.RequiredTorqueFormula();
            Check("RequiredTorqueFormula", GearCharacterizationRpmRangeGolden.RequiredTorqueFormula, lines);
            // 下限未満は0、下限以上は正の値になっていること
            // Below the minimum the torque is 0, at or above it the torque is positive
            Assert.AreEqual("0", lines.First(line => line.StartsWith("standard@1.999|")).Split('|')[1]);
            Assert.AreNotEqual("0", lines.First(line => line.StartsWith("standard@2|")).Split('|')[1]);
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
