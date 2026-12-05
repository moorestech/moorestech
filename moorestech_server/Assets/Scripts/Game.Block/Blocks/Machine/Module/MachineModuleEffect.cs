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
        public static uint ProcessingTicks(double seconds, float multiplier)
        {
            var baseTicks = Core.Update.GameUpdater.SecondsToTicks(seconds);
            return (uint)Math.Clamp(Math.Round(baseTicks * (double)multiplier), 1d, uint.MaxValue);
        }

        // 電力倍率の下限（ゼロ消費の防止）
        // Power multiplier floor to prevent zero consumption
        private const float MinPowerMultiplier = 0.1f;

        public readonly float ProcessingTimeMultiplier;
        public readonly float PowerMultiplier;
        public readonly float ExtraOutputChance;
        public readonly float QualityShift;

        // 0は品質なし。抽選記録は表上限で丸める
        // Zero means no quality modules. Dicing caps the recorded tier at the table limit.
        public readonly int HighestQualityModuleTier;

        // 装着順の品質効果（効果値×個数）
        // Quality contributions in slot order (effect value x count)
        private readonly IReadOnlyList<(int tier, float effect)> _qualityShifts;

        private MachineModuleEffect(float processingTimeMultiplier, float powerMultiplier, float extraOutputChance, int highestQualityModuleTier, IReadOnlyList<(int tier, float effect)> qualityShifts)
        {
            ProcessingTimeMultiplier = processingTimeMultiplier;
            PowerMultiplier = powerMultiplier;
            ExtraOutputChance = extraOutputChance;
            HighestQualityModuleTier = highestQualityModuleTier;
            _qualityShifts = qualityShifts;
            QualityShift = QualityShiftAtOrAboveTier(int.MinValue);
        }

        // tier以上の品質モジュールの効果合計（下限0）
        // Summed quality effect of modules at or above the tier, floored at zero
        internal float QualityShiftAtOrAboveTier(int tier)
        {
            var sum = 0f;
            foreach (var (moduleTier, effect) in _qualityShifts)
            {
                if (tier <= moduleTier) sum += effect;
            }
            // 品質効果の上限は利用側で決めるため、ここでは下限だけを適用する
            // Apply only the lower bound here because callers decide the upper limit.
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
            var qualityTradeoff = 0f;
            var highestQualityTier = 0;
            List<(int tier, float effect)> qualityShifts = null;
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
                        // 装着順を保ち、品質ありのときだけ領域を確保
                        // Preserve slot order and allocate only for quality modules
                        qualityShifts ??= new List<(int tier, float effect)>();
                        qualityShifts.Add((module.Tier, module.EffectValue * count));
                        qualityTradeoff += module.TradeoffValue * count;
                        if (0 < count) highestQualityTier = Math.Max(highestQualityTier, module.Tier);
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

            // 品質無しは共有の空配列を渡す
            // Share the empty array when no quality modules are present
            IReadOnlyList<(int tier, float effect)> qualityContributions = qualityShifts is null
                ? Array.Empty<(int tier, float effect)>()
                : qualityShifts;
            return new MachineModuleEffect(processingTimeMultiplier, powerMultiplier, extraOutputChance, highestQualityTier, qualityContributions);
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
