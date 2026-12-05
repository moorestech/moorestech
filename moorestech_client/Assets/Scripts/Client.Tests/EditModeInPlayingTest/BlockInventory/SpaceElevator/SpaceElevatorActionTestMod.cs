using System.Linq;
using Newtonsoft.Json.Linq;

namespace Client.Tests.EditModeInPlayingTest.BlockInventory
{
    // 起動用Modに検証対象の定義だけを加え、共有の原本を保つ
    // Add only the tested definitions to a private boot mod, preserving shared originals
    internal static class SpaceElevatorActionTestMod
    {
        internal static string Create()
        {
            // 描画Modへブロックと依存定義を複製
            // Copy the block and its dependencies into the rendering mod
            var workspace = Util.BootModCopyWorkspace.Create("elevator-action");
            var baseBlock = workspace.OriginalBlocks["data"].Single(b => (string)b["blockType"] == "SpaceElevatorBase");
            baseBlock["blockPrefabAddressablesPath"] = "Vanilla/Block/SpaceElevatorBase";
            var param = baseBlock["blockParam"];
            var required = ((JArray)param["carriedPayloads"]).Select(p => (string)p["payloadItemGuid"]).Append((string)param["cableItemGuid"]).ToHashSet();
            // 積荷と成果の参照を先に集める
            // Collect payload and output references before copying item definitions
            foreach (var payload in workspace.OriginalItems["orbitalPayloads"].Where(p => required.Contains((string)p["payloadItemGuid"])))
            {
                ((JArray)workspace.Items["orbitalPayloads"]).Add(payload.DeepClone());
                foreach (var output in payload["arrivalOutputs"]) required.Add((string)output["itemGuid"]);
            }
            // 追加品目と容量表を実定義から足す
            // Add the items and their stack tables from the actual definitions
            workspace.AddItemsWithStackTables(required);
            return workspace.AddBlockAndSave(baseBlock);
        }
    }
}
