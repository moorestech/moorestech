using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V12ToV13
{
    /// <summary>
    /// 生産計画の節を空の配列で足す（冪等）。版12まで計画は存在せず、空が実値である
    /// Add the production plan section as an empty array (idempotent); no plans existed up to version 12, so empty is the real value
    /// </summary>
    public sealed class ProductionPlansFiller : ISaveMigrationPart
    {
        private const string PlansKey = "productionPlans";

        private JObject _fillTarget;

        public bool TryPrepare(JObject save, out string failureReason)
        {
            failureReason = null;
            var existing = save[PlansKey];

            // 欠損と明示nullは空の配列で補う
            // Fill both absence and an explicit null with an empty array
            if (MigrationSaveJson.IsAbsentOrNull(existing))
            {
                _fillTarget = save;
                return true;
            }

            // 配列なら中身はロード時の検証に任せて素通しする
            // An array passes through; its contents are checked at load
            if (existing is JArray) return true;
            failureReason = $"{PlansKey} が配列ではありません。 value={existing}";
            return false;
        }

        public string ApplyAndSummarize()
        {
            if (_fillTarget == null) return "生産計画=既存の節を保持";
            _fillTarget[PlansKey] = new JArray();
            return "生産計画=空の配列で追加";
        }
    }
}
