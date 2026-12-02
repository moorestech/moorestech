using System.Collections.Generic;

namespace Core.Master.Validator
{
    /// <summary>
    ///     クラスや品質モジュールの改善で歩留まりが下がらないためのマスタ検証
    ///     Master validation to keep better classes and quality modules from lowering yield
    /// </summary>
    public static class CleanRoomYieldTableRules
    {
        // 行は良いクラスから順。倍率は正で非増加、失敗率と損失率は[0,1]で非減少
        // Rows run best class first: multipliers are > 0 and non-increasing, fail and loss rates are in [0,1] and non-decreasing
        public static string ValidateClassRows(IReadOnlyList<(string className, float qualityMultiplier, float layerFailRate, float dieLossRate)> rows)
        {
            var logs = "";
            for (var i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                if (float.IsNaN(row.qualityMultiplier) || float.IsInfinity(row.qualityMultiplier) || !(0f < row.qualityMultiplier)) logs += $"[CleanRoomMaster] Thresholds[{i}] ClassName:{row.className} QualityMultiplier:{row.qualityMultiplier} must be finite and > 0\n";
                if (float.IsNaN(row.layerFailRate) || float.IsInfinity(row.layerFailRate) || row.layerFailRate < 0f || 1f < row.layerFailRate) logs += $"[CleanRoomMaster] Thresholds[{i}] ClassName:{row.className} LayerFailRate:{row.layerFailRate} must be finite and in [0,1]\n";
                if (float.IsNaN(row.dieLossRate) || float.IsInfinity(row.dieLossRate) || row.dieLossRate < 0f || 1f < row.dieLossRate) logs += $"[CleanRoomMaster] Thresholds[{i}] ClassName:{row.className} DieLossRate:{row.dieLossRate} must be finite and in [0,1]\n";
                if (i == 0) continue;

                var better = rows[i - 1];
                if (better.qualityMultiplier < row.qualityMultiplier) logs += $"[CleanRoomMaster] Thresholds[{i}] ClassName:{row.className} QualityMultiplier:{row.qualityMultiplier} exceeds the better class {better.className}:{better.qualityMultiplier}\n";
                if (row.layerFailRate < better.layerFailRate) logs += $"[CleanRoomMaster] Thresholds[{i}] ClassName:{row.className} LayerFailRate:{row.layerFailRate} is below the better class {better.className}:{better.layerFailRate}\n";
                if (row.dieLossRate < better.dieLossRate) logs += $"[CleanRoomMaster] Thresholds[{i}] ClassName:{row.className} DieLossRate:{row.dieLossRate} is below the better class {better.className}:{better.dieLossRate}\n";
            }
            return logs;
        }

        // 浮動小数の和を比較するときの許容誤差
        // Tolerance when comparing floating-point sums
        private const float RateTolerance = 1e-4f;

        // 元のfloat表現で生じる丸め誤差として、1の直上のfloat間隔の半分を許容
        // Allow half the float spacing immediately above one for rounding in the source rates.
        private const double GoodShareRoundingTolerance = 1d / (1 << 24);

        // 各Tierの表は失敗込みで和1、品質ゲートと既定レベルを満たす
        // Each tier sums to one including failures and respects the quality gate and default level
        public static string ValidateDieTables(string roleLabel, IReadOnlyList<(IReadOnlyList<float> levelRates, float failedRate)> tierTables, int dieLevelCount)
        {
            var logs = "";
            if (tierTables.Count != dieLevelCount + 1) logs += $"[CleanRoomMaster] {roleLabel} requires {dieLevelCount + 1} quality tier tables (found {tierTables.Count})\n";

            var noModuleGoodShare = 0f;
            var highestGoodShare = (tier: 0, rate: 0f);
            var highestCumulativeShares = new (int tier, float rate)[dieLevelCount];
            for (var tier = 0; tier < tierTables.Count; tier++)
            {
                var (rates, failedRate) = tierTables[tier];
                var prefix = $"[CleanRoomMaster] {roleLabel} QualityTierDieTables[{tier}]";
                if (rates.Count != dieLevelCount) logs += $"{prefix} requires {dieLevelCount} levels (found {rates.Count})\n";

                // 非有限値も独立に記録し、合計の検査から漏らさない
                // Report non-finite values independently so the sum check cannot hide them
                var sum = failedRate;
                var goodShare = 0f;
                var preciseGoodShare = 0d;
                logs += ValidateRate(prefix, "FailedRate", failedRate);
                for (var index = 0; index < rates.Count; index++)
                {
                    var rate = rates[index];
                    logs += ValidateRate(prefix, $"LevelRates[{index}]", rate);
                    sum += rate;
                    goodShare += rate;
                    preciseGoodShare += rate;
                    if (tier + 1 <= index && rate != 0f) logs += $"{prefix} Lv{index + 1} violates the quality gate\n";
                }
                if (float.IsNaN(sum) || float.IsInfinity(sum) || RateTolerance < System.Math.Abs(sum - 1f)) logs += $"{prefix} rates sum to {sum}, not 1\n";
                if (1d + GoodShareRoundingTolerance < preciseGoodShare) logs += $"{prefix} good share {preciseGoodShare:R} exceeds 1\n";
                if (0 < tier && tier <= dieLevelCount && tier <= rates.Count && !(0f < rates[tier - 1])) logs += $"{prefix} default Lv{tier} must be positive\n";

                // 上位表に重みが移っても、良品合計と各Lv以上の率が減らないようにする
                // Shifting weight to a higher table must preserve the good and cumulative shares.
                if (tier == 0)
                {
                    noModuleGoodShare = goodShare;
                    highestGoodShare = (tier, goodShare);
                }
                else
                {
                    if (!(noModuleGoodShare < goodShare)) logs += $"{prefix} good share {goodShare} must exceed the no-module table's {noModuleGoodShare}\n";
                    ValidateTierShare(prefix, tier, "good share", goodShare, ref highestGoodShare);
                }
                ValidateLevelShares(tier, rates, prefix);
            }
            return logs;

            #region Internal

            // 丸めの許容差がLvごとに積み重ならないよう、過去の最高値と比べる
            // Compare with the highest prior rate so rounding tolerance does not accumulate across tiers
            void ValidateTierShare(string prefix, int tier, string name, float rate, ref (int tier, float rate) highestShare)
            {
                if (IsBelowRateTolerance(rate, highestShare.rate)) logs += $"{prefix} {name} {rate} is below QualityTierDieTables[{highestShare.tier}] value {highestShare.rate}\n";
                if (highestShare.rate < rate) highestShare = (tier, rate);
            }

            void ValidateLevelShares(int tier, IReadOnlyList<float> rates, string prefix)
            {
                // 累積率も既存の良品率と同じ順序・精度で足し、許容差を適用する
                // Sum each cumulative share in ascending level order at the good-share comparison precision
                for (var index = 1; index < rates.Count && index < dieLevelCount; index++)
                {
                    var cumulativeShare = 0f;
                    for (var levelIndex = index; levelIndex < rates.Count; levelIndex++)
                        cumulativeShare += rates[levelIndex];
                    ValidateTierShare(prefix, tier, $"Lv{index + 1}+ share", cumulativeShare, ref highestCumulativeShares[index]);
                }

                // 対象Lvの率は上位ダイの増加に隠れるため、直下の表とも直接比べる
                // Compare the target level directly, since higher-level gains can mask a drop.
                if (1 < tier && tier <= dieLevelCount && tier <= rates.Count && tier <= tierTables[tier - 1].levelRates.Count)
                {
                    var previousRate = tierTables[tier - 1].levelRates[tier - 1];
                    var rate = rates[tier - 1];
                    if (IsBelowRateTolerance(rate, previousRate)) logs += $"{prefix} Lv{tier} share {rate} is below QualityTierDieTables[{tier - 1}] value {previousRate}\n";
                }
            }

            // 確率を集計したあと、既存のfloat精度で許容差の境界を比較する
            // Compare at the existing float precision after aggregating the rates
            static bool IsBelowRateTolerance(float rate, float previousRate)
            {
                return (float)(rate + RateTolerance) < previousRate;
            }

            static string ValidateRate(string prefix, string name, float value)
            {
                if (float.IsNaN(value) || float.IsInfinity(value)) return $"{prefix} {name} contains non-finite value {value}\n";
                return value < 0f ? $"{prefix} {name} has a negative rate {value}\n" : "";
            }

            #endregion
        }
    }
}
