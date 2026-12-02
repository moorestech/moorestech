using Newtonsoft.Json.Linq;

namespace Tests.UnitTest.Game.SaveLoad.Migration
{
    internal static class SaveMigrationV8Fixture
    {
        internal const string VanillaKey = "Game.Block.Blocks.Machine.VanillaMachineSaveComponent";
        internal const string CleanRoomKey = "Game.Block.Blocks.CleanRoom.Machine.CleanRoomMachineProcessorComponent";

        // 版8のマスタ由来のGUID
        // GUIDs from the version 8 master.
        internal const string TransistorWaferG1 = "019e3c14-b270-716f-84e5-c0b06a97592b";
        internal const string TransistorWaferG3 = "01a17356-2aff-701f-9a1c-173e586a97c8";
        private const string DicingRecipe = "01a17363-05b5-72d8-8a5d-a0c5f18cd451";
        private const string PackagingRecipe = "01a17363-05b5-72d8-8a5d-a0c6e92df431";

        // G3出力・ダイシング待機・包装中とG1/G3解放状態
        // Includes G3 output, pending dicing, active packaging and G1/G3 unlock state.
        internal static JObject MasterV8Save()
        {
            var dicing = JObject.Parse($"{{\"cycleCount\":3,\"state\":0,\"recipeGuid\":\"{DicingRecipe}\",\"inheritedLevel\":2,\"consumedInputItemGuids\":[\"{TransistorWaferG3}\"]," +
                                       $"\"pendingRealization\":{{\"recipeGuid\":\"{DicingRecipe}\",\"inheritedLevel\":2,\"outputs\":[],\"totalTicks\":20,\"powerMultiplier\":1.0,\"drawRecord\":{{\"kind\":\"dicing\",\"dieLossRate\":0.15}}}}}}");
            var packaging = JObject.Parse($"{{\"cycleCount\":1,\"state\":0,\"recipeGuid\":\"{PackagingRecipe}\",\"inheritedLevel\":2," +
                                          $"\"pendingRealization\":{{\"recipeGuid\":\"{PackagingRecipe}\",\"inheritedLevel\":2,\"outputs\":[],\"totalTicks\":20,\"powerMultiplier\":1.0,\"drawRecord\":null}}}}");
            return new JObject
            {
                ["worldVersion"] = 8,
                ["world"] = new JArray(
                    PlacedBlock(0, new JObject { [VanillaKey] = JObject.Parse($"{{\"outputSlot\":[{{\"itemGuid\":\"{TransistorWaferG3}\",\"count\":5}}]}}") }),
                    PlacedBlock(1, new JObject { [CleanRoomKey] = dicing }),
                    PlacedBlock(2, new JObject { [CleanRoomKey] = packaging })),
                ["gameUnlockState"] = JObject.Parse($"{{\"itemUnlockStateInfos\":[{{\"guid\":\"{TransistorWaferG1}\",\"isUnlocked\":true}},{{\"guid\":\"{TransistorWaferG3}\",\"isUnlocked\":false}}]}}"),
            };

            #region Internal

            // 水平北・座標・guidを持つ最小ブロック（guidは架空）
            // Minimal block with flat north, position, guid (guid is fictional)
            JObject PlacedBlock(int x, JObject state)
            {
                return new JObject { ["blockGuid"] = $"00000000-0000-0000-0000-00000000000{x}", ["instanceId"] = x, ["X"] = x, ["Y"] = 0, ["Z"] = 0, ["direction"] = 4, ["state"] = state };
            }

            #endregion
        }

        internal static JObject Pending(JObject save)
        {
            return (JObject)save["world"][1]["state"][CleanRoomKey]["pendingRealization"];
        }
    }
}
