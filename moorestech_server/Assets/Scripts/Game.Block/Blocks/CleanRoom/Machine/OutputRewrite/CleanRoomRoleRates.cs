using System;
using System.Collections.Generic;
using Core.Master.CleanRoomRoles;
using Game.Block.Blocks.CleanRoom.Machine.Yield;
using Game.Block.Blocks.CleanRoom.Machine.YieldPreview;
using Game.Block.Blocks.Machine.Module;
using Game.Block.Interface.Component;
using Mooresmaster.Model.CleanRoomModule;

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
            return Dicing(role.Dicing, role.DieLevelCount, classYield, moduleEffect);
        }

        internal static DicingPreview Dicing(DicingsElement dicing, int topTier, CleanRoomClassYield classYield, MachineModuleEffect moduleEffect)
        {
            var dieTables = dicing.QualityTierDieTables;
            var qualityTier = Math.Min(moduleEffect.HighestQualityModuleTier, topTier);
            var noModuleTable = dieTables[0];

            // Lvごとの表と、そのLv以上の品質効果を束ねる
            // Pair each tier's table with the quality effect at or above that tier
            var tiers = new (IReadOnlyList<float> levelRates, float failedRate, float qualityEffectSum)[topTier];
            for (var tier = 1; tier <= topTier; tier++)
            {
                var table = dieTables[tier];
                tiers[tier - 1] = (table.LevelRates, table.FailedRate, moduleEffect.QualityShiftAtOrAboveTier(tier));
            }

            var levelRates = ChipYieldFormula.DicingRates((noModuleTable.LevelRates, noModuleTable.FailedRate), tiers,
                classYield.QualityMultiplier, dicing.QualityApproachScale, classYield.DieLossRate, dicing.MaxLossReduction,
                out var lossRate, out var failedRate);
            return new DicingPreview(lossRate, qualityTier, levelRates, failedRate);
        }
    }
}
