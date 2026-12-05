using System.Linq;

namespace Client.Tests.EditModeInPlayingTest
{
    // 起動用Modの複製にテスト用modのチェーンポールだけを加え、共有の原本を保つ(前例: SpaceElevatorActionTestMod)
    // Adds only the unit-test mod's chain pole to a private copy of the boot mod, preserving the shared original (precedent: SpaceElevatorActionTestMod)
    internal static class BlockStatePartialBundleRoutingTestMod
    {
        internal const string ChainPoleBlockName = "GearChainPole";

        internal static string Create()
        {
            // テスト用modからチェーンポールを取り、描画できるプレハブを指す
            // Take the chain pole from the unit-test mod and point it at a renderable prefab
            var workspace = Util.BootModCopyWorkspace.Create("block-state-routing");
            var pole = workspace.OriginalBlocks["data"].Single(b => (string)b["name"] == ChainPoleBlockName);
            pole["blockPrefabAddressablesPath"] = "Vanilla/Block/GearChainPole";

            // 設置に要るアイテムとその容量表を実定義から足す
            // Add the items required to place it, and their stack tables, from the actual definitions
            workspace.AddItemsWithStackTables(pole["requiredItems"].Select(r => (string)r["itemGuid"]).ToHashSet());
            return workspace.AddBlockAndSave(pole);
        }
    }
}
