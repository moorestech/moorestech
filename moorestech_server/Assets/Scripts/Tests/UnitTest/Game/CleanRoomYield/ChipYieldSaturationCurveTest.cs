using System;
using System.Linq;
using Game.Block.Blocks.CleanRoom.Machine.OutputRewrite;
using Game.Block.Blocks.Machine.Module;
using Game.Block.Interface.Component;
using Mooresmaster.Model.CleanRoomModule;
using Mooresmaster.Model.ItemsModule;
using NUnit.Framework;

namespace Tests.UnitTest.Game.CleanRoomYield
{
    public class ChipYieldSaturationCurveTest
    {
        // v8 のクラスA→D（品質倍率・ダイ損失率）
        // v8 classes A to D (quality multiplier, die loss rate)
        private static readonly (float qualityMultiplier, float dieLossRate)[] ClassRows =
        {
            (1.0f, 0.15f),
            (0.75f, 0.3f),
            (0.5f, 0.45f),
            (0.25f, 0.6f),
        };

        // v8の品質Tier別ダイ表
        // v8 per-quality-tier die tables (Lv1..Lv5) and the failed die; tier 0 is without modules, tier 1+ is the full-module table
        private static readonly (float[] levels, float failed)[] TierTables =
        {
            (new[] { 0.2f, 0f, 0f, 0f, 0f }, 0.8f),
            (new[] { 0.83125f, 0.11875f, 0f, 0f, 0f }, 0.05f),
            (new[] { 0.025f, 0.83125f, 0.11875f, 0f, 0f }, 0.025f),
            (new[] { 0.01f, 0.02f, 0.83125f, 0.11875f, 0f }, 0.02f),
            (new[] { 0.005f, 0.01f, 0.015f, 0.83125f, 0.11875f }, 0.02f),
            (new[] { 0.005f, 0.0075f, 0.0125f, 0.025f, 0.93f }, 0.02f),
        };

        // v8の品質効果値（添字=Tier）
        // v8 quality module effect values for Lv1-5 (index = tier)
        private static readonly float[] EffectValueByTier = { 0f, 0.04f, 0.06f, 0.08f, 0.10f, 0.12f };

        private const int MaxModuleCount = 24;
        private static readonly DicingsElement DicingData = new(0, Guid.Empty, Guid.Empty, Guid.Empty, 1, 0.8f, 0.1335f,
            TierTables.Select((table, index) => new QualityTierDieTablesElement(index, table.levels, table.failed)).ToArray());

        [Test]
        public void V8ClassCNineLv1ModulesMatchesTodayTest()
        {
            // クラスC・Lv1を9個で、ウェハー1枚あたりの良品が今と同じ約66.86%
            // Class C with nine Lv1 keeps good dies per wafer at about 66.86%, the same as today
            var dies = GoodDieShares(ClassRows[2], 1, 9);
            Assert.AreEqual(0.6686, dies.Sum(), 5e-4);
            Assert.AreEqual(0.5886, dies[0], 5e-4);
            Assert.AreEqual(0.0800, dies[1], 5e-4);
        }

        [Test]
        public void EveryAddedModuleRaisesGoodDiesTest()
        {
            // 全クラス・Tierで個数ごとに良品増
            // For every class and tier, each added module from 0 to 24 strictly raises the good total
            for (var tier = 1; tier < TierTables.Length; tier++)
            {
                foreach (var classRow in ClassRows)
                {
                    for (var count = 1; count <= MaxModuleCount; count++)
                    {
                        var before = count == 1 ? GoodDieShares(classRow, 0, 0).Sum() : GoodDieShares(classRow, tier, count - 1).Sum();
                        Assert.Greater(GoodDieShares(classRow, tier, count).Sum(), before, $"tier {tier} class {classRow} count {count}");
                    }
                }
            }
        }

        [Test]
        public void GainShrinksWithEveryAddedModuleTest()
        {
            // 増分は前の増分以下
            // The gain from one more module never exceeds the previous gain (from the second module on)
            for (var tier = 1; tier < TierTables.Length; tier++)
            {
                foreach (var classRow in ClassRows)
                {
                    for (var count = 2; count < MaxModuleCount; count++)
                    {
                        var previousGain = GoodDieShares(classRow, tier, count).Sum() - GoodDieShares(classRow, tier, count - 1).Sum();
                        var nextGain = GoodDieShares(classRow, tier, count + 1).Sum() - GoodDieShares(classRow, tier, count).Sum();
                        Assert.LessOrEqual(nextGain, previousGain + 1e-12, $"tier {tier} class {classRow} count {count}");
                    }
                }
            }
        }

        [Test]
        public void ClassImprovementNeverReducesGoodTotalOrUpperLevelsTest()
        {
            // クラス上昇で良品合計・レア期待値が減らない
            // A better class never lowers the good total or the rare-and-above share (tiers 1-4 x 1-24 modules)
            for (var tier = 1; tier <= 4; tier++)
            {
                for (var count = 1; count <= MaxModuleCount; count++)
                {
                    for (var better = 0; better < ClassRows.Length - 1; better++)
                    {
                        var betterDies = GoodDieShares(ClassRows[better], tier, count);
                        var worseDies = GoodDieShares(ClassRows[better + 1], tier, count);
                        var label = $"tier {tier} count {count} rows {better}/{better + 1}";
                        Assert.GreaterOrEqual(betterDies.Sum() + 1e-9, worseDies.Sum(), $"total {label}");
                        Assert.GreaterOrEqual(betterDies.Skip(tier).Sum() + 1e-9, worseDies.Skip(tier).Sum(), $"rare+ {label}");
                    }
                }
            }
        }

        [Test]
        public void AddingOneLv5ToEightLv4NeverLowersGoodDiesTest()
        {
            // Lv4×8にLv5を1個足しても良品が下がらない
            // Adding one Lv5 to eight Lv4 (top tier switches 4 to 5) never lowers the good total, for every class
            foreach (var classRow in ClassRows)
            {
                var eightLv4 = GoodDieSharesForSlots(classRow, (4, 8)).Sum();
                var eightLv4PlusLv5 = GoodDieSharesForSlots(classRow, (4, 8), (5, 1)).Sum();
                Assert.Less(eightLv4, eightLv4PlusLv5, $"class {classRow}");
            }
        }

        [Test]
        public void MixedModulesGainGoodAndUpperLevelDiesWithQualityImprovementsTest()
        {
            // Lv1とLv2を混ぜた状態で、部屋の昇格とLv2追加を確かめる
            // Check a room upgrade and one additional Lv2 module in a mixed loadout
            var classB = GoodDieSharesForSlots(ClassRows[1], (1, 8), (2, 1));
            var classA = GoodDieSharesForSlots(ClassRows[0], (1, 8), (2, 1));
            var moreLv2 = GoodDieSharesForSlots(ClassRows[0], (1, 8), (2, 2));
            Assert.Greater(classA.Sum(), classB.Sum());
            Assert.Greater(classA.Skip(1).Sum(), classB.Skip(1).Sum());
            Assert.Greater(moreLv2.Sum(), classA.Sum());
            Assert.Greater(moreLv2.Skip(1).Sum(), classA.Skip(1).Sum());
        }

        [Test]
        public void ReplacingLowerTierWithUpperRaisesUpperLevelWithShrinkingGainsTest()
        {
            // クラスCの9枠でLv1→2とLv2→3
            // Class C, nine slots, with Lv1-to-Lv2 and Lv2-to-Lv3 swaps.
            foreach (var (lowerTier, upperTier) in new[] { (1, 2), (2, 3) })
            {
                var previousShare = 0d;
                var previousGain = double.MaxValue;
                for (var upperCount = 0; upperCount <= 9; upperCount++)
                {
                    var share = GoodDieSharesForSlots(ClassRows[2], (lowerTier, 9 - upperCount), (upperTier, upperCount))[upperTier - 1];
                    if (0 < upperCount)
                    {
                        var gain = share - previousShare;
                        Assert.Greater(gain, 0d, $"Lv{upperTier} count {upperCount}");
                        Assert.LessOrEqual(gain, previousGain + 1e-12, $"Lv{upperTier} count {upperCount}");
                        previousGain = gain;
                    }
                    previousShare = share;
                }
            }

            // Lv1×8+Lv2×1でLv2は約21.25%（表の切り替えで57%へ跳ねない）、Lv2×9は今と同じ約65.63%
            // Eight Lv1 plus one Lv2 gives Lv2 about 21.25% instead of jumping to 57%; nine Lv2 stays at about 65.63%
            Assert.AreEqual(0.2125, GoodDieSharesForSlots(ClassRows[2], (1, 8), (2, 1))[1], 5e-4);
            Assert.AreEqual(0.6563, GoodDieSharesForSlots(ClassRows[2], (2, 9))[1], 5e-4);
        }

        // 1種類のTierだけを入れたときの良品割合
        // Good-die share per level with modules of a single tier only
        private static double[] GoodDieShares((float qualityMultiplier, float dieLossRate) classRow, int tier, int moduleCount)
        {
            return GoodDieSharesForSlots(classRow, (tier, moduleCount));
        }

        // 固定マスタ値と装着スロットを本番の歩留まり計算に通す
        // Feed fixed master values and equipped slots through production yield
        private static double[] GoodDieSharesForSlots((float qualityMultiplier, float dieLossRate) classRow, params (int tier, int count)[] slots)
        {
            var equipped = slots.Where(slot => 0 < slot.count).Select(slot =>
            {
                var module = new ModuleMasterElement(0, Guid.Empty, "Quality", Guid.Empty,
                    ModuleMasterElement.EffectAxisConst.Quality, slot.tier, EffectValueByTier[slot.tier], 0f);
                return new MachineModuleEffect.EquippedModule(module, slot.count);
            }).ToArray();

            var classYield = new CleanRoomClassYield(0, classRow.qualityMultiplier, 0f, classRow.dieLossRate);
            var dicing = CleanRoomRoleRates.Dicing(DicingData, TierTables.Length - 1, classYield, MachineModuleEffect.Aggregate(equipped));
            return dicing.LevelRates.Select(rate => rate * (1d - dicing.DieLossRate)).ToArray();
        }
    }
}
