using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V14ToV15
{
    // 打ち上げ中の発射台を待機へ直す
    // Turn launching pads into idle.
    public sealed class SaveMigrationStepV14ToV15 : ISaveMigrationStep
    {
        public int FromVersion => 14;

        public SaveMigrationStepResult Migrate(JObject save)
        {
            var parts = new ISaveMigrationPart[]
            {
                new RocketLaunchingPhaseNormalizer(),
            };
            return MigrationSaveJson.RunParts(FromVersion, parts, save);
        }
    }
}
