using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V12ToV13
{
    // V12→V13: 生産計画の節を空で足す
    // V12->V13: add the production plan section as empty
    public sealed class SaveMigrationStepV12ToV13 : ISaveMigrationStep
    {
        public int FromVersion => 12;

        public SaveMigrationStepResult Migrate(JObject save)
        {
            var parts = new ISaveMigrationPart[]
            {
                new ProductionPlansFiller(),
            };
            return MigrationSaveJson.RunParts(FromVersion, parts, save);
        }
    }
}
