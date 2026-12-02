using Newtonsoft.Json.Linq;

namespace Tests.UnitTest.Game.SaveLoad.Migration
{
    internal static class SaveMigrationV8Fixture
    {
        internal const string VanillaKey = "Game.Block.Blocks.Machine.VanillaMachineSaveComponent";
        internal const string CleanRoomKey = "Game.Block.Blocks.CleanRoom.Machine.CleanRoomMachineProcessorComponent";

        // v8 マスタの GUID（トランジスタ設置済みウェハG1/G3・ダイシング・パッケージング）
        // v8 master GUIDs (transistor-placed wafer G1/G3, dicing, packaging)
        internal const string TransistorWaferG1 = "019e3c14-b270-716f-84e5-c0b06a97592b";
        internal const string TransistorWaferG3 = "01a17356-2aff-701f-9a1c-173e586a97c8";
        private const string DicingRecipe = "01a17363-05b5-72d8-8a5d-a0c5f18cd451";
        private const string PackagingRecipe = "01a17363-05b5-72d8-8a5d-a0c6e92df431";

        // master版8の実形: G3 ウェハを出力に持つ機械・ダイシング待機中の清浄室機械・パッケージング中の清浄室機械・G1/G3 の解放状態
        // The real master version-8 shape: a machine holding G3 wafers, a clean-room machine waiting on dicing, one packaging, and G1/G3 unlock states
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
