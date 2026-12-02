using System.Collections.Generic;
using Core.Master.Validator;
using NUnit.Framework;

namespace Tests.UnitTest.Game.CleanRoomYield
{
    public class CleanRoomDieTableRegressionTest
    {
        [TestCase(.25f, .2501f, .05f, .45f, 0f, .45f, TestName = "GoodShareDropAtToleranceIsAcceptedTest")]
        [TestCase(.35f, .20f, .20f, .2001f, .30f, .20f, TestName = "CumulativeShareDropAtToleranceIsAcceptedTest")]
        [TestCase(.22f, .5001f, .25f, .50f, .01f, .45f, TestName = "TargetLevelShareDropAtToleranceIsAcceptedTest")]
        public void DropAtRateToleranceIsAcceptedTest(float tier1Lv1, float tier1Lv2, float tier2Lv1, float tier2Lv2, float tier2Lv3, float tier3Lv2)
        {
            // 許容差ちょうどの低下がある表は、表全体で検証を通る
            // A table with a drop at the tolerance boundary passes full validation
            var tables = new (IReadOnlyList<float>, float)[]
            {
                (new[] { .20f, 0f, 0f }, .80f),
                (new[] { tier1Lv1, tier1Lv2, 0f }, 1f - (tier1Lv1 + tier1Lv2)),
                (new[] { tier2Lv1, tier2Lv2, tier2Lv3 }, 1f - (tier2Lv1 + tier2Lv2 + tier2Lv3)),
                (new[] { .25f, tier3Lv2, .30f }, 1f - (.25f + tier3Lv2 + .30f)),
            };
            Assert.That(CleanRoomYieldTableRules.ValidateDieTables("Dicings", tables, 3), Is.Empty);
        }

        [TestCase(.30f, .5001f, .4992f, .0008f, false)]
        [TestCase(.20f, .3001f, .2999f, .000099995f, true)]
        public void SplitCumulativeRateUsesExistingTolerance(float tier1Lv2, float tier2Lv2, float tier3Lv2, float tier3Lv3, bool rejected)
        {
            // 複数Lvの合計でも許容差ちょうどの値と、それを超える低下を区別する
            // Distinguish the tolerance boundary from a larger drop across multiple levels
            var tables = new (IReadOnlyList<float>, float)[]
            {
                (new[] { .20f, 0f, 0f }, .80f),
                (new[] { .30f, tier1Lv2, 0f }, 1f - (.30f + tier1Lv2)),
                (new[] { .25f, tier2Lv2, 0f }, 1f - (.25f + tier2Lv2)),
                (new[] { .30f, tier3Lv2, tier3Lv3 }, 1f - (.30f + tier3Lv2 + tier3Lv3)),
            };
            var logs = CleanRoomYieldTableRules.ValidateDieTables("Dicings", tables, 3);
            if (rejected)
                StringAssert.Contains("QualityTierDieTables[3] Lv2+ share", logs);
            else
                Assert.That(logs, Is.Empty);
        }

        [Test]
        public void ThreeLevelsAtCumulativeToleranceAreAcceptedTest()
        {
            // Lv順に足すと許容差ちょうどになる表
            // This table lands on the tolerance boundary when summed in level order
            var tables = new (IReadOnlyList<float>, float)[]
            {
                (new[] { .20f, 0f, 0f, 0f }, .80f),
                (new[] { .30f, .30f, 0f, 0f }, .40f),
                (new[] { .25f, .5001f, 0f, 0f }, .2499f),
                (new[] { .30f, .4956f, .0002f, .0042f }, .20f),
                (new[] { .30f, .50f, .005f, .01f }, .185f),
            };
            Assert.That(CleanRoomYieldTableRules.ValidateDieTables("Dicings", tables, 4), Is.Empty);
        }

        [Test]
        public void FirstTierCanShiftYieldFromLv1ToLv2Test()
        {
            // 良品が増えるLv1表では、Lv1からLv2への振り替えを許容する
            // Allow the first tier to shift Lv1 into Lv2 when the good share increases
            var tables = new (IReadOnlyList<float>, float)[]
            {
                (new[] { .80f, 0f }, .20f),
                (new[] { .30f, .60f }, .10f),
                (new[] { .20f, .75f }, .05f),
            };
            Assert.That(CleanRoomYieldTableRules.ValidateDieTables("Dicings", tables, 2), Is.Empty);
        }

        [TestCase(.10f, .62f, .05f, .23f, "good share")]
        [TestCase(.25f, .60f, .04f, .11f, "Lv2+ share")]
        public void TierTableWithLowerYieldThanPreviousIsRejectedTest(float lv1, float lv2, float lv3, float failed, string comparison)
        {
            // 良品合計とLv2以上の減少を個別に検出する
            // Isolate a drop in each of the two cumulative rates
            var tables = new (IReadOnlyList<float>, float)[]
            {
                (new[] { .20f, 0f, 0f }, .80f),
                (new[] { .15f, .65f, 0f }, .20f),
                (new[] { lv1, lv2, lv3 }, failed),
                (new[] { .05f, .10f, .75f }, .10f),
            };
            var logs = CleanRoomYieldTableRules.ValidateDieTables("Dicings", tables, 3);
            StringAssert.Contains($"QualityTierDieTables[2] {comparison}", logs);
            StringAssert.Contains("QualityTierDieTables[1]", logs);
        }

        [Test]
        public void SmallDropsCannotAccumulateAcrossTiersTest()
        {
            // Lv2の差は許容範囲。Lv3ではLv1との差が許容範囲を超える
            // Tier 2 is within tolerance, but tier 3 drops too far below tier 1
            var tables = new (IReadOnlyList<float>, float)[]
            {
                (new[] { .20f, 0f, 0f }, .80f),
                (new[] { .05f, .85f, 0f }, .10f),
                (new[] { .05f, .849925f, 0f }, .100075f),
                (new[] { .05f, 0f, .84985f }, .10015f),
            };
            var logs = CleanRoomYieldTableRules.ValidateDieTables("Dicings", tables, 3);
            StringAssert.DoesNotContain("QualityTierDieTables[2]", logs);
            StringAssert.Contains("QualityTierDieTables[3] good share", logs);
            StringAssert.Contains("QualityTierDieTables[3] Lv2+ share", logs);
            StringAssert.Contains("QualityTierDieTables[1]", logs);
        }

        [Test]
        public void TierTableWithLowerTargetLevelRateIsRejectedTest()
        {
            // 上位ダイが増えても、表の対象Lv自体の低下を検出する
            // Detect a drop in the target level even when higher-level dies increase.
            var tables = new (IReadOnlyList<float>, float)[]
            {
                (new[] { .50f, 0f, 0f }, .50f),
                (new[] { .20f, .50f, 0f }, .30f),
                (new[] { .10f, .30f, .40f }, .20f),
                (new[] { .10f, .70f, .10f }, .10f),
            };
            var logs = CleanRoomYieldTableRules.ValidateDieTables("Dicings", tables, 3);
            StringAssert.Contains("QualityTierDieTables[2] Lv2 share", logs);
            StringAssert.Contains("QualityTierDieTables[3] Lv3 share", logs);
            StringAssert.DoesNotContain("Lv2+ share", logs);
        }

        [Test]
        public void HigherCumulativeRateCannotDropTest()
        {
            // Lv2以上の合計が増えても、Lv3以上の低下を検出する
            // Detect a drop in Lv3+ even when the Lv2+ share increases.
            var tables = new (IReadOnlyList<float>, float)[]
            {
                (new[] { .50f, 0f, 0f }, .50f),
                (new[] { .60f, .10f, 0f }, .30f),
                (new[] { .20f, .10f, .50f }, .20f),
                (new[] { .10f, .70f, .10f }, .10f),
            };
            var logs = CleanRoomYieldTableRules.ValidateDieTables("Dicings", tables, 3);
            StringAssert.Contains("QualityTierDieTables[3] Lv3+ share", logs);
            StringAssert.DoesNotContain("Lv2+ share", logs);
        }

        [TestCase(.20009f, true)]
        [TestCase(.20f, false)]
        public void GoodShareAboveOneIsRejectedBeyondFloatRoundingTest(float lv1, bool exceedsOne)
        {
            // 失敗率が0の表で、floatの丸めと有意な100%超過を区別する
            // Distinguish float rounding from a real overrun when the failure rate is zero.
            var tables = new (IReadOnlyList<float>, float)[]
            {
                (new[] { .20f, 0f }, .80f),
                (new[] { .20f, .79f }, .01f),
                (new[] { lv1, .80f }, 0f),
            };
            var logs = CleanRoomYieldTableRules.ValidateDieTables("Dicings", tables, 2);
            if (exceedsOne)
                StringAssert.Contains("Dicings QualityTierDieTables[2] good share", logs);
            else
                Assert.That(logs, Is.Empty);
        }
    }
}
