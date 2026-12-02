using System.Collections.Generic;
using Core.Master.Validator;
using NUnit.Framework;

namespace Tests.UnitTest.Game.CleanRoomYield
{
    public class CleanRoomDieTableRegressionTest
    {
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
    }
}
