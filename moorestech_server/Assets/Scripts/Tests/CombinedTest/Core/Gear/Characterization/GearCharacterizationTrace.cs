using System.Collections.Generic;
using System.Globalization;
using Game.Block.Interface;
using Game.Block.Interface.Extension;
using Game.Gear.Common;
using NUnit.Framework;
using Tests.Util;
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 歯車1つの今の値と、その歯車が属する網の集計を1行に記録する
    // Records one gear's current values and the aggregate of its network as one line
    public sealed class GearCharacterizationTrace
    {
        // 計算の書き換えで浮動小数の丸めが最下位ビットだけ動くことは許す(値そのものが変わるのは許さない)。float の丸め(約6e-8)の百倍程度に絞る
        // A rewrite may move the last bits of float rounding, but never the value itself; kept to about a hundred times float rounding (about 6e-8)
        // 絶対許容差は 1.8e-5 のような小さい稼働率も相対で検査されるよう 1e-9 にする
        // The absolute tolerance is 1e-9 so small values such as a 1.8e-5 operating rate are still checked relatively
        private const float RelativeTolerance = 1e-5f;
        private const float AbsoluteTolerance = 1e-9f;

        private readonly List<string> _lines = new();
        public IReadOnlyList<string> Lines => _lines;

        // 形式: label|rpm|torque|isClockwise|demand|supply|operatingRate|stopReason
        // Format: label|rpm|torque|isClockwise|demand|supply|operatingRate|stopReason
        public void Record(string label, IBlock block)
        {
            var gear = block.GetComponent<IGearEnergyTransformer>();
            var info = GearNetworkDatastoreReflectionTestUtil.GetAppliedNetwork(block.BlockInstanceId).CurrentGearNetworkInfo;
            _lines.Add(string.Join("|",
                label,
                Format(gear.CurrentRpm.AsPrimitive()),
                Format(gear.CurrentTorque.AsPrimitive()),
                gear.IsCurrentClockwise ? "cw" : "ccw",
                Format(info.TotalRequiredGearPower),
                Format(info.TotalGenerateGearPower),
                Format(info.OperatingRate),
                info.StopReason.ToString()));
        }

        public static void AssertMatches(string[] golden, IReadOnlyList<string> actual)
        {
            Assert.AreEqual(golden.Length, actual.Count, "trace line count");
            for (var i = 0; i < golden.Length; i++)
            {
                var expectedFields = golden[i].Split('|');
                var actualFields = actual[i].Split('|');
                Assert.AreEqual(expectedFields.Length, actualFields.Length, $"field count at line {i}: {actual[i]}");
                for (var f = 0; f < expectedFields.Length; f++)
                {
                    // 数値の欄は許容差つき、ラベル・向き・停止理由は完全一致
                    // Numeric fields compare within tolerance; label, direction and stop reason must match exactly
                    if (f == 0 || f == 3 || f == 7)
                    {
                        Assert.AreEqual(expectedFields[f], actualFields[f], $"line {i} field {f}: expected '{golden[i]}' but was '{actual[i]}'");
                        continue;
                    }
                    var expected = float.Parse(expectedFields[f], CultureInfo.InvariantCulture);
                    var value = float.Parse(actualFields[f], CultureInfo.InvariantCulture);
                    var tolerance = Mathf.Max(AbsoluteTolerance, Mathf.Abs(expected) * RelativeTolerance);
                    Assert.AreEqual(expected, value, tolerance, $"line {i} field {f}: expected '{golden[i]}' but was '{actual[i]}'");
                }
            }
        }

        private static string Format(float value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}
