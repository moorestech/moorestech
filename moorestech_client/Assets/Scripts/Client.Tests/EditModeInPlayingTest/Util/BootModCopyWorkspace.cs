using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace Client.Tests.EditModeInPlayingTest.Util
{
    // 起動用Modの複製に、ユニットテスト用modの定義を足すための作業場。呼び手が足す定義は引数のデータで渡す
    // Workspace that adds unit-test mod definitions to a private boot mod copy; callers pass what to add as data
    internal sealed class BootModCopyWorkspace
    {
        internal string Root { get; }
        internal JObject OriginalItems { get; }
        internal JObject OriginalBlocks { get; }
        internal JObject Items { get; }

        private readonly string targetBlocksPath;
        private readonly string targetItemsPath;
        private readonly JObject blocks;

        private BootModCopyWorkspace(string root, JObject originalItems, JObject originalBlocks, string targetBlocksPath, string targetItemsPath)
        {
            Root = root;
            OriginalItems = originalItems;
            OriginalBlocks = originalBlocks;
            this.targetBlocksPath = targetBlocksPath;
            this.targetItemsPath = targetItemsPath;
            Items = JObject.Parse(File.ReadAllText(targetItemsPath));
            blocks = JObject.Parse(File.ReadAllText(targetBlocksPath));
        }

        internal static BootModCopyWorkspace Create(string directoryPrefix)
        {
            // 共有の原本を保つため、起動用Modを.metaを除いてTempへ複製する
            // Copy the boot mod to Temp without .meta files so the shared original stays untouched
            var root = Path.Combine(Path.GetTempPath(), $"{directoryPrefix}-{Guid.NewGuid()}");
            var source = EditModeInPlayingTestUtil.EditModeInPlayingTestServerDirectoryPath;
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories).Where(p => !p.EndsWith(".meta")))
            {
                var destination = Path.Combine(root, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(file, destination);
            }

            // テスト用modの定義（原本）と複製側のファイルの場所を解決する
            // Resolve the unit-test mod's original definitions and the copy's file locations
            var serverMaster = Path.GetFullPath(Path.Combine(Application.dataPath, "../../moorestech_server/Assets/Scripts/Tests.Module/TestMod/ForUnitTest/mods/forUnitTest/master"));
            var targetBlocksPath = Directory.GetFiles(root, "blocks.json", SearchOption.AllDirectories).Single();
            var targetItemsPath = Path.Combine(Path.GetDirectoryName(targetBlocksPath), "items.json");
            var originalItems = JObject.Parse(File.ReadAllText(Path.Combine(serverMaster, "items.json")));
            var originalBlocks = JObject.Parse(File.ReadAllText(Path.Combine(serverMaster, "blocks.json")));
            return new BootModCopyWorkspace(root, originalItems, originalBlocks, targetBlocksPath, targetItemsPath);
        }

        // 原本のアイテム定義と、その容量表を足す。既にあるものは足さない
        // Add original item definitions and their stack tables, skipping ones already present
        internal void AddItemsWithStackTables(ICollection<string> requiredItemGuids)
        {
            foreach (var item in OriginalItems["data"].Where(i => requiredItemGuids.Contains((string)i["itemGuid"])))
            {
                if (Items["data"].Any(i => (string)i["itemGuid"] == (string)item["itemGuid"])) continue;
                ((JArray)Items["data"]).Add(item.DeepClone());
                var tableGuid = (string)item["stackLevelTableGuid"];
                if (Items["itemStackLevelTables"].Any(t => (string)t["tableGuid"] == tableGuid)) continue;
                ((JArray)Items["itemStackLevelTables"]).Add(OriginalItems["itemStackLevelTables"].Single(t => (string)t["tableGuid"] == tableGuid).DeepClone());
            }
        }

        // 有効なカテゴリを先頭ブロックから借りてテスト起動の検証を通し、ブロックを足して書き戻す
        // Borrow a valid category pair from the first block to pass boot validation, add the block, and write both files back
        internal string AddBlockAndSave(JToken block)
        {
            block["category"] = blocks["data"][0]["category"].DeepClone();
            block["subCategory"] = blocks["data"][0]["subCategory"].DeepClone();
            ((JArray)blocks["data"]).Add(block.DeepClone());
            File.WriteAllText(targetBlocksPath, blocks.ToString());
            File.WriteAllText(targetItemsPath, Items.ToString());
            return Root;
        }
    }
}
