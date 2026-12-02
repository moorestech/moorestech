using System;
using System.Collections.Generic;
using Core.Master.CleanRoomRoles;
using Game.Block.Blocks.CleanRoom.Machine.Yield;
using Game.Block.Blocks.CleanRoom.Machine.YieldPreview;
using Game.Block.Blocks.Machine.Module;
using Game.Block.Interface.Component;

namespace Game.Block.Blocks.CleanRoom.Machine.OutputRewrite
{
    /// <summary>
    ///     役割ごとに部屋クラスの値とモジュール効果を ChipYieldFormula へ渡す唯一の口。抽選（書き換え器）と機械UIの表示が共有する
    ///     The single place that feeds per-role class values and module effects into ChipYieldFormula; shared by the draws (rewriters) and the machine UI
    /// </summary>
    internal static class CleanRoomRoleRates
    {
        // EUVの層失敗率＝クラス別の層失敗率×(1−min(品質合計, maxFailReduction))
        // EUV layer fail rate = class layer fail rate x (1 - min(quality sum, maxFailReduction))
        public static double LayerFailRate(LayerExposureRecipeRole role, CleanRoomClassYield classYield, MachineModuleEffect moduleEffect)
        {
            return ChipYieldFormula.ReducedRate(classYield.LayerFailRate, moduleEffect.QualityShift, role.Exposure.MaxFailReduction);
        }

        // ダイシングの率を1回で算出。LvKの表へはLvK以上のモジュールの効きだけで近づく
        // Compute dicing rates once; each tier's table is approached only by modules at or above that tier
        public static DicingPreview Dicing(DicingRecipeRole role, CleanRoomClassYield classYield, MachineModuleEffect moduleEffect)
        {
            var dieTables = role.Dicing.QualityTierDieTables;
            var topTier = role.DieLevelCount;
            var qualityTier = Math.Min(moduleEffect.HighestQualityModuleTier, topTier);
            var noModuleTable = dieTables[0];

            // Lvごとの近づき度と表を集める（添字0がLv1）
            // Collect each tier's approach weight and table (index 0 is tier 1)
            var approachWeights = new double[topTier];
            var tierLevelRates = new IReadOnlyList<float>[topTier];
            var tierFailedRates = new float[topTier];
            for (var tier = 1; tier <= topTier; tier++)
            {
                approachWeights[tier - 1] = ChipYieldFormula.ApproachWeight(moduleEffect.QualityShiftAtOrAboveTier(tier), classYield.QualityMultiplier, role.Dicing.QualityApproachScale);
                tierLevelRates[tier - 1] = dieTables[tier].LevelRates;
                tierFailedRates[tier - 1] = dieTables[tier].FailedRate;
            }

            // 混ぜた表を十分入れた状態とし、全品質モジュールの近づき度でモジュール無しと混ぜる
            // Use the mixed table as the full-module state and blend it with no modules by the all-module weight
            var fullModuleRates = ChipYieldFormula.TierMixedFullModuleRates(approachWeights, tierLevelRates, tierFailedRates, out var fullModuleFailedRate);
            var levelRates = ChipYieldFormula.DicingRates(noModuleTable.LevelRates, noModuleTable.FailedRate, fullModuleRates, fullModuleFailedRate, classYield.DieLossRate, role.Dicing.MaxLossReduction, approachWeights[0], out var lossRate, out var failedRate);
            return new DicingPreview(lossRate, qualityTier, levelRates, failedRate);
        }
    }
}
