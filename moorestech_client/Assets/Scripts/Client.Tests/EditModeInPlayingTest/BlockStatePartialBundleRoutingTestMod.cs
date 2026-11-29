using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Client.Tests.EditModeInPlayingTest
{
    // 起動用Modの複製にテスト用modのチェーンポールだけを加え、共有の原本を保つ(前例: SpaceElevatorActionTestMod)
    // Adds only the unit-test mod's chain pole to a private copy of the boot mod, preserving the shared original (precedent: SpaceElevatorActionTestMod)
    internal static class BlockStatePartialBundleRoutingTestMod
    {
        internal const string ChainPoleBlockName = "GearChainPole";

        internal static string Create()
        {
            var root = Path.Combine(Path.GetTempPath(), $"block-state-routing-{Guid.NewGuid()}");
            var source = Util.EditModeInPlayingTestUtil.EditModeInPlayingTestServerDirectoryPath;
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories).Where(p => !p.EndsWith(".meta")))
            {
                var destination = Path.Combine(root, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(file, destination);
            }

            // テスト用modからチェーンポールを取り、描画できるプレハブを指す
            // Take the chain pole from the unit-test mod and point it at a renderable prefab
            var serverMaster = Path.GetFullPath(Path.Combine(Application.dataPath, "../../moorestech_server/Assets/Scripts/Tests.Module/TestMod/ForUnitTest/mods/forUnitTest/master"));
            var targetMaster = Directory.GetFiles(root, "blocks.json", SearchOption.AllDirectories).Single();
            var targetItemsPath = Path.Combine(Path.GetDirectoryName(targetMaster), "items.json");
            var originalItems = JObject.Parse(File.ReadAllText(Path.Combine(serverMaster, "items.json")));
            var items = JObject.Parse(File.ReadAllText(targetItemsPath));
            var pole = JObject.Parse(File.ReadAllText(Path.Combine(serverMaster, "blocks.json")))["data"].Single(b => (string)b["name"] == ChainPoleBlockName);
            pole["blockPrefabAddressablesPath"] = "Vanilla/Block/GearChainPole";

            // 設置に要るアイテムとその容量表を実定義から足す
            // Add the items required to place it, and their stack tables, from the actual definitions
            var required = pole["requiredItems"].Select(r => (string)r["itemGuid"]).ToHashSet();
            foreach (var item in originalItems["data"].Where(i => required.Contains((string)i["itemGuid"])))
            {
                if (items["data"].Any(i => (string)i["itemGuid"] == (string)item["itemGuid"])) continue;
                ((JArray)items["data"]).Add(item.DeepClone());
                var tableGuid = (string)item["stackLevelTableGuid"];
                if (items["itemStackLevelTables"].Any(t => (string)t["tableGuid"] == tableGuid)) continue;
                ((JArray)items["itemStackLevelTables"]).Add(originalItems["itemStackLevelTables"].Single(t => (string)t["tableGuid"] == tableGuid).DeepClone());
            }

            // 有効なカテゴリを継承してテスト起動の検証を通す
            // Reuse a valid category pair so the test boot passes validation
            var blocks = JObject.Parse(File.ReadAllText(targetMaster));
            pole["category"] = blocks["data"][0]["category"].DeepClone();
            pole["subCategory"] = blocks["data"][0]["subCategory"].DeepClone();
            ((JArray)blocks["data"]).Add(pole.DeepClone());
            File.WriteAllText(targetMaster, blocks.ToString());
            File.WriteAllText(targetItemsPath, items.ToString());
            return root;
        }
    }
}
