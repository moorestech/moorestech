using System;
using System.Collections.Generic;
using Mooresmaster.Model.ItemsModule;

namespace Game.Block.Blocks.Machine.Module
{
    /// <summary>
    ///     装着モジュール群から機械への効果係数を集計する純粋計算
    ///     Pure aggregation of equipped modules into effect multipliers for a machine
    /// </summary>
    public class MachineModuleEffect
    {
        // 電力倍率の下限（ゼロ消費の防止）
        // Power multiplier floor to prevent zero consumption
        private const float MinPowerMultiplier = 0.1f;

        public readonly float ProcessingTimeMultiplier;
        public readonly float PowerMultiplier;
        public readonly float ExtraOutputChance;
        public readonly float QualityShift;

        // 効いている品質モジュールの最高tier。品質モジュールが無ければ0（クリーンルームのダイシングがダイ表の選択に使う）
        // Highest tier among effective quality modules; 0 without any (clean-room dicing uses it to pick the die table)
        public readonly int HighestQualityModuleTier;

        // tierごとの品質効果合計（効果値×個数）
        // Quality effect sum (effect value x count) per module tier
        private readonly Dictionary<int, float> _qualityShiftByTier;

        private MachineModuleEffect(float processingTimeMultiplier, float powerMultiplier, float extraOutputChance, float qualityShift, int highestQualityModuleTier, Dictionary<int, float> qualityShiftByTier)
        {
            ProcessingTimeMultiplier = processingTimeMultiplier;
            PowerMultiplier = powerMultiplier;
            ExtraOutputChance = extraOutputChance;
            QualityShift = qualityShift;
            HighestQualityModuleTier = highestQualityModuleTier;
            _qualityShiftByTier = qualityShiftByTier;
        }

        // tier以上の品質モジュールの効果合計（下限0）
        // Summed quality effect of modules at or above the tier, floored at zero
        public float QualityShiftAtOrAboveTier(int tier)
        {
            var sum = 0f;
            foreach (var (moduleTier, effect) in _qualityShiftByTier)
            {
                if (tier <= moduleTier) sum += effect;
            }
            return Math.Max(sum, 0f);
        }

        public static MachineModuleEffect Aggregate(IReadOnlyList<EquippedModule> modules)
        {
            // 軸ごとにスタック数加重で加算集計
            // Sum per axis weighted by stack count
            var speedSum = 0f;
            var speedTradeoff = 0f;
            var productivitySum = 0f;
            var productivityTradeoff = 0f;
            var efficiencySum = 0f;
            var qualitySum = 0f;
            var qualityTradeoff = 0f;
            var highestQualityTier = 0;
            var qualityShiftByTier = new Dictionary<int, float>();
            foreach (var equipped in modules)
            {
                var module = equipped.Module;
                var count = equipped.Count;
                switch (module.EffectAxis)
                {
                    case ModuleMasterElement.EffectAxisConst.Speed:
                        speedSum += module.EffectValue * count;
                        speedTradeoff += module.TradeoffValue * count;
                        break;
                    case ModuleMasterElement.EffectAxisConst.Productivity:
                        productivitySum += module.EffectValue * count;
                        productivityTradeoff += module.TradeoffValue * count;
                        break;
                    case ModuleMasterElement.EffectAxisConst.Efficiency:
                        efficiencySum += module.EffectValue * count;
                        break;
                    case ModuleMasterElement.EffectAxisConst.Quality:
                        qualitySum += module.EffectValue * count;
                        qualityTradeoff += module.TradeoffValue * count;
                        if (0 < count) highestQualityTier = Math.Max(highestQualityTier, module.Tier);
                        qualityShiftByTier[module.Tier] = qualityShiftByTier.GetValueOrDefault(module.Tier) + module.EffectValue * count;
                        break;
                    default:
                        break;
                }
            }

            // 分母に下限を設け全域で安全にする
            // Floor the denominators to stay safe everywhere
            var speedDenominator = Math.Max(0.01f, 1f + speedSum);
            var efficiencyDenominator = Math.Max(0.01f, 1f + efficiencySum);

            // 各係数を計算してクランプする
            // Compute and clamp each multiplier
            var processingTimeMultiplier = (1f + productivityTradeoff + qualityTradeoff) / speedDenominator;
            var powerMultiplier = Math.Max((1f + speedTradeoff) / efficiencyDenominator, MinPowerMultiplier);
            var extraOutputChance = Math.Clamp(productivitySum, 0f, 1f);

            // 上限は産出側でクランプするため下限のみ
            // Only floor here; the output side clamps the max
            var qualityShift = Math.Max(qualitySum, 0f);

            return new MachineModuleEffect(processingTimeMultiplier, powerMultiplier, extraOutputChance, qualityShift, highestQualityTier, qualityShiftByTier);
        }

        /// <summary>
        ///     装着中モジュール1スロット分（モジュール定義とスタック数）
        ///     One equipped module slot (module definition and stack count)
        /// </summary>
        public readonly struct EquippedModule
        {
            public readonly ModuleMasterElement Module;
            public readonly int Count;

            public EquippedModule(ModuleMasterElement module, int count)
            {
                Module = module;
                Count = count;
            }
        }
    }
}
