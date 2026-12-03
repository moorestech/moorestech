using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V13ToV14
{
    // V13→V14: 生産計画に再生工程の設定と箱の位置の欄を空で足す
    // V13->V14: add empty regeneration settings and box positions to production plans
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
