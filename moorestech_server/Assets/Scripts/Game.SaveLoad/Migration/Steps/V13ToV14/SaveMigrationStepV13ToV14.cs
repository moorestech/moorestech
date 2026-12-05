using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V13ToV14
{
    // 再生設定と座標を空配列で追加
    // Add empty arrays for regeneration settings and positions.
    public sealed class SaveMigrationStepV13ToV14 : ISaveMigrationStep
    {
        public int FromVersion => 13;

        public SaveMigrationStepResult Migrate(JObject save)
        {
            var parts = new ISaveMigrationPart[]
            {
                new ProductionPlanRegenerationFiller(),
            };
            return MigrationSaveJson.RunParts(FromVersion, parts, save);
        }
    }
}
