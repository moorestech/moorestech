using System;
using ClassLibrary;
using NUnit.Framework;
using UnityEngine;

namespace Tests.UnitTest.ClassLibrary
{
    // 自作の累乗が Math.Pow と十分近く、結果のビット列が変わらないことを確かめる(ADR 0109)
    // Verifies the hand-built power stays close to Math.Pow and that its result bits never change (ADR 0109)
    public class DeterministicMathTest
    {
        private static readonly float[] Bases = { 0.1f, 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 3f, 10f };
        private static readonly float[] Exponents = { 0.5f, 1f, 1.585f, 2f, 3f };

        // 初回実行で得たビット列を貼って固定する(Step 1b)。並びは Bases の外側ループ × Exponents の内側ループ
        // Pinned from the bits obtained on the first run (Step 1b); ordered by the outer loop over Bases and the inner loop over Exponents
        private static readonly int[] ExpectedBits = { 1050798235, 1036831949, 1020592459, 1008981771, 981668463, 1056964608, 1048576000, 1038322481, 1031798784, 1015021568, 1060439283, 1056964608, 1051371912, 1048576000, 1040187392, 1063105495, 1061158912, 1059209886, 1058013184, 1054343168, 1065353216, 1065353216, 1065353216, 1065353216, 1065353216, 1067238513, 1069547520, 1072915852, 1074790400, 1079508992, 1068827891, 1073741824, 1077936455, 1082130432, 1090519040, 1071494103, 1077936128, 1085705568, 1091567616, 1104674816, 1078616770, 1092616192, 1108989492, 1120403456, 1148846080 };

        [Test]
        public void 代表入力でMathPowとの相対誤差が百万分の1以下()
        {
            foreach (var x in Bases)
            foreach (var exponent in Exponents)
            {
                var expected = Math.Pow(x, exponent);
                var actual = DeterministicMath.Pow(x, exponent);
                Assert.LessOrEqual(Math.Abs(actual - expected) / expected, 1e-6, $"pow({x}, {exponent}) = {actual}, Math.Pow = {expected}");
            }
        }

        [Test]
        public void 結果のビット列が固定した値と同じ()
        {
            var actualBits = new int[Bases.Length * Exponents.Length];
            var index = 0;
            foreach (var x in Bases)
            foreach (var exponent in Exponents) actualBits[index++] = BitConverter.SingleToInt32Bits(DeterministicMath.Pow(x, exponent));

            Debug.Log("[DeterministicMath] ExpectedBits = { " + string.Join(", ", actualBits) + " };");
            CollectionAssert.AreEqual(ExpectedBits, actualBits);
        }

        [Test]
        public void 底が1または指数が1なら入力そのものを返す()
        {
            foreach (var exponent in Exponents) Assert.AreEqual(1f, DeterministicMath.Pow(1f, exponent));
            foreach (var x in Bases) Assert.AreEqual(x, DeterministicMath.Pow(x, 1f));
            Assert.AreEqual(1f, DeterministicMath.Pow(7.5f, 0f));
        }

        [Test]
        public void 底が大きいほど結果が大きく指数が大きいほど1より大きい底では結果が大きい()
        {
            // 底についての単調性(指数は正)
            // Monotonic in the base (positive exponent)
            foreach (var exponent in Exponents)
            {
                for (var i = 1; i < Bases.Length; i++) Assert.Less(DeterministicMath.Pow(Bases[i - 1], exponent), DeterministicMath.Pow(Bases[i], exponent), $"base {Bases[i - 1]} → {Bases[i]} at exponent {exponent}");
            }

            // 指数についての単調性(底が1より大きければ増え、1より小さければ減る)
            // Monotonic in the exponent (increasing for a base above 1, decreasing below 1)
            for (var i = 1; i < Exponents.Length; i++)
            {
                Assert.Less(DeterministicMath.Pow(2f, Exponents[i - 1]), DeterministicMath.Pow(2f, Exponents[i]));
                Assert.Greater(DeterministicMath.Pow(0.5f, Exponents[i - 1]), DeterministicMath.Pow(0.5f, Exponents[i]));
            }
        }

        [Test]
        public void ゼロ以下の底は0を返し細かい刻みでも単調()
        {
            Assert.AreEqual(0f, DeterministicMath.Pow(0f, 2f));
            Assert.AreEqual(0f, DeterministicMath.Pow(-1f, 1.585f));

            // 歯車が実際に通る範囲(回転数比 0〜4)を細かく刻み、逆転が無いことを確かめる
            // Step finely through the range gears actually pass (rpm ratio 0 to 4) and check there is no inversion
            var previous = 0f;
            for (var i = 1; i <= 4000; i++)
            {
                var current = DeterministicMath.Pow(i / 1000f, 1.585f);
                Assert.GreaterOrEqual(current, previous, $"x = {i / 1000f}");
                previous = current;
            }
        }
    }
}
