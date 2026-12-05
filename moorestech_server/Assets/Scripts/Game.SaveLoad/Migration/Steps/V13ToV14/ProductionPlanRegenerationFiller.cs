using System;
using System.Collections.Generic;
using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V13ToV14
{
    /// <summary>
    /// 各計画に再生工程の設定と箱の位置の欄を空の配列で足す（冪等）。版13まで再生工程は保存されず、空が実値である
    /// Add the regeneration settings and box positions to each plan as empty arrays (idempotent); version 13 never saved regeneration, so empty is the real value
    /// </summary>
    internal sealed class ProductionPlanRegenerationFiller : ISaveMigrationPart
    {
        private const string PlansKey = "productionPlans";
        private static readonly string[] RegenerationKeys = { "regenerationProcesses", "regenerationNodePositions" };

        private readonly List<(JObject Plan, string Key)> _fillTargets = new();

        public bool TryPrepare(JObject save, out string failureReason)
        {
            failureReason = null;
            // セーブの読み取りと同じく節の大文字・小文字を区別しない
            // Match section names case-insensitively, as the save reader does.
            foreach (var section in save.Properties())
            {
                if (!string.Equals(section.Name, PlansKey, StringComparison.OrdinalIgnoreCase)) continue;
                if (MigrationSaveJson.IsAbsentOrNull(section.Value)) continue; // silent-ok: 必須節の null はロード前に拒まれる / WorldSaveRequiredFieldGuard のエラー
                if (section.Value is not JArray entries) return MigrationSaveJson.Reject($"{section.Path} が配列ではありません。 type={section.Value.Type}", out failureReason);

                foreach (var entry in entries)
                {
                    if (entry is not JObject plan) continue; // silent-ok: 計画でない要素はロード時に計画単位で隔離される / ProductionPlanDatastore の警告ログ
                    // 欠損と明示nullだけを補う。既存の配列はそのまま保持する
                    // Fill only absence and explicit null; preserve existing arrays.
                    foreach (var key in RegenerationKeys)
                    {
                        var existing = plan.Property(key, StringComparison.OrdinalIgnoreCase);
                        if (existing == null || MigrationSaveJson.IsAbsentOrNull(existing.Value)) _fillTargets.Add((plan, existing?.Name ?? key));
                        // 既存の破損値は計画のデコーダーが当該計画だけ隔離し、理由を報告する
                        // Leave malformed values for the plan decoder to quarantine and report the affected entry.
                    }
                }
            }
            return true;
        }

        public string ApplyAndSummarize()
        {
            foreach (var (plan, key) in _fillTargets) plan[key] = new JArray();
            return $"生産計画の再生の欄={_fillTargets.Count}件を空の配列で追加";
        }
    }
}
