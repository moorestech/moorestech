using System;
using System.Collections.Generic;

namespace Game.Block.Blocks.CleanRoom.Machine.Yield
{
    /// <summary>
    ///     チップ歩留まりの確率式。抽選と機械UIの表示が CleanRoomRoleRates を通して同じ式を使う
    ///     Probability formulas for chip yield; the draws and the machine UI use them through CleanRoomRoleRates
    /// </summary>
    public static class ChipYieldFormula
    {
        // 品質の効きから近づき度0〜1を算出
        // Approach weight 0..1 toward the full-module table; it always rises per module with diminishing gains
        public static double ApproachWeight(double qualityEffectSum, double classQualityMultiplier, double qualityApproachScale)
        {
            var effectiveQuality = Math.Max(0d, qualityEffectSum * classQualityMultiplier);
            return 1d - Math.Exp(-effectiveQuality / qualityApproachScale);
        }

        // 各Lvの品質効果から表を混ぜ、損失と生存ダイの内訳を求める
        // Use each tier's quality effect to blend the tables and derive loss and survivor rates
        internal static double[] DicingRates((IReadOnlyList<float> levelRates, float failedRate) noModuleTable,
            IReadOnlyList<(IReadOnlyList<float> levelRates, float failedRate, float qualityEffectSum)> tiers,
            double classQualityMultiplier, double qualityApproachScale, double classDieLossRate, double maxLossReduction,
            out double dieLossRate, out double failedRate)
        {
            var weightedTiers = new (IReadOnlyList<float> levelRates, float failedRate, double approachWeight)[tiers.Count];
            for (var index = 0; index < tiers.Count; index++)
            {
                var (levels, failed, qualityEffectSum) = tiers[index];
                weightedTiers[index] = (levels, failed, ApproachWeight(qualityEffectSum, classQualityMultiplier, qualityApproachScale));
            }

            var fullModuleRates = TierMixedFullModuleRates(weightedTiers, out var fullModuleFailedRate);
            return DicingRates(noModuleTable.levelRates, noModuleTable.failedRate, fullModuleRates, fullModuleFailedRate,
                classDieLossRate, maxLossReduction, weightedTiers[0].approachWeight, out dieLossRate, out failedRate);
        }

        // 近づき度の差で表を混合（添字0はLv1）
        // Mix tables by approach-weight gaps (index 0 is Lv1).
        internal static double[] TierMixedFullModuleRates(
            IReadOnlyList<(IReadOnlyList<float> levelRates, float failedRate, double approachWeight)> weightedTiers, out double mixedFailedRate)
        {
            var tierCount = weightedTiers.Count;
            var levelCount = weightedTiers[0].levelRates.Count;
            var lowestTierWeight = weightedTiers[0].approachWeight;
            var mixed = new double[levelCount];
            mixedFailedRate = 0d;

            // LvK表の取り分は (w_K − w_{K+1}) ÷ w_1。下位表にも上位チップの枠がある
            // The tier K table takes (w_K - w_{K+1}) / w_1, and lower tables can also yield higher-level chips
            for (var tierIndex = 0; tierIndex < tierCount; tierIndex++)
            {
                var share = TierShare(tierIndex);
                var (levelRates, failedRate, _) = weightedTiers[tierIndex];
                for (var level = 0; level < levelCount; level++) mixed[level] += levelRates[level] * share;
                mixedFailedRate += failedRate * share;
            }
            return mixed;

            #region Internal

            double TierShare(int tierIndex)
            {
                // silent-ok: 品質モジュール無しでは十分入れた側の重みが0でこの表は使われない / 機械UIにはモジュール無しの表がそのまま出る
                if (lowestTierWeight <= 0d) return tierIndex == 0 ? 1d : 0d;
                var upperWeight = tierIndex + 1 < tierCount ? weightedTiers[tierIndex + 1].approachWeight : 0d;
                return (weightedTiers[tierIndex].approachWeight - upperWeight) / lowestTierWeight;
            }

            #endregion
        }

        // 旧Mod DLLが参照する引数型を保ち、計算は混合表と同じ式を使う
        // Keep the parameter types referenced by existing mod DLLs and share the mixed-table formula.
        public static double[] DicingRates(IReadOnlyList<float> noModuleLevelRates, float noModuleFailedRate, IReadOnlyList<float> tierLevelRates, float tierFailedRate, double classDieLossRate, double maxLossReduction, double approachWeight, out double dieLossRate, out double failedRate)
        {
            var convertedTierLevelRates = new double[tierLevelRates.Count];
            for (var level = 0; level < convertedTierLevelRates.Length; level++) convertedTierLevelRates[level] = tierLevelRates[level];
            return DicingRates(noModuleLevelRates, noModuleFailedRate, convertedTierLevelRates, tierFailedRate,
                classDieLossRate, maxLossReduction, approachWeight, out dieLossRate, out failedRate);
        }

        // 近づき度で損失率と振り分けを算出
        // Mix no-module and full-module states by the approach weight into the loss rate and per-survivor split
        internal static double[] DicingRates(IReadOnlyList<float> noModuleLevelRates, float noModuleFailedRate, IReadOnlyList<double> tierLevelRates, double tierFailedRate, double classDieLossRate, double maxLossReduction, double approachWeight, out double dieLossRate, out double failedRate)
        {
            // 損失率と生き残りはここで1回だけ導出する。十分入れた状態の損失は maxLossReduction だけ減る
            // Derive the loss and survival only here; the full-module state loses maxLossReduction less
            var fullModuleLossRate = classDieLossRate * (1d - maxLossReduction);
            dieLossRate = (1d - approachWeight) * classDieLossRate + approachWeight * fullModuleLossRate;
            var survival = 1d - dieLossRate;
            var fullModuleSurvival = 1d - fullModuleLossRate;

            // 生き残りの内訳で表の重みを決める。良品の合計が近づき度に比例し、1個ごとの伸びが逓減する
            // Weight the tables by where survivors come from, so the good total is linear in the weight and gains diminish per module
            // silent-ok: 全ダイが損失のとき生き残りの割合は抽選に使われない / 損失率1で全数が失敗ダイになり機械UIにもそう出る
            var tableWeight = survival <= 0d ? approachWeight : approachWeight * fullModuleSurvival / survival;
            var blended = BlendedDieRates(out failedRate);
            return blended;

            #region Internal

            // モジュール無しと十分入れた側の表を混ぜ、生存ダイの内訳を算出
            // Blend the no-module and full-module tables into survivor rates.
            double[] BlendedDieRates(out double blendedFailedRate)
            {
                var levelCount = tierLevelRates.Count;
                var mixed = new double[levelCount];
                for (var i = 0; i < levelCount; i++) mixed[i] = noModuleLevelRates[i] * (1d - tableWeight) + tierLevelRates[i] * tableWeight;
                blendedFailedRate = noModuleFailedRate * (1d - tableWeight) + tierFailedRate * tableWeight;
                return mixed;
            }

            #endregion
        }

        // クラス基準率を品質合計で割引（上限 maxReduction）
        // Discount a class base rate by the quality sum, capped at maxReduction (used for the EUV layer fail rate)
        public static double ReducedRate(double classBaseRate, double qualityEffectSum, double maxReduction)
        {
            return classBaseRate * (1d - Math.Clamp(qualityEffectSum, 0d, maxReduction));
        }
    }
}
