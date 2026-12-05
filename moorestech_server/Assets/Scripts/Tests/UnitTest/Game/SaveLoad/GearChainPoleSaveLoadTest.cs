using System;
using System.IO;
using System.Linq;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.GearChainPole;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using Game.SaveLoad.Interface;
using Game.SaveLoad.Json;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.UnitTest.Game.SaveLoad
{
    public class GearChainPoleSaveLoadTest
    {
        private static readonly Guid ChainToolGuid = Guid.Parse("c0000000-0000-0000-0000-000000000003");
        private string _loadModDirectory;

        [TearDown]
        public void DeleteTemporaryLoadMod()
        {
            if (Directory.Exists(_loadModDirectory)) Directory.Delete(_loadModDirectory, true);
            _loadModDirectory = null;
        }

        [Test]
        public void ロード完了時に保存済みチェーンから歯車網を再構築する()
        {
            var (save, centerId, firstId, secondId) = SaveThreeConnectedPoles();
            using var loaded = LoadSave(save, TestModDirectory.ForUnitTestModDirectory);

            // 最初のティックを待たずに三本が同じ網に入る
            // All three poles are in one network before the first tick
            var datastore = loaded.GetRequiredService<GearNetworkDatastore>();
            Assert.IsTrue(GetPole(centerId).ContainsChainConnection(new BlockInstanceId(firstId)));
            Assert.IsTrue(GetPole(centerId).ContainsChainConnection(new BlockInstanceId(secondId)));
            Assert.AreSame(GetNetwork(datastore, centerId), GetNetwork(datastore, firstId));
            Assert.AreSame(GetNetwork(datastore, centerId), GetNetwork(datastore, secondId));
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void 逆向きの保存記録が欠けたチェーンを両端から除外する(bool removeToolGuid, bool reverseLoadOrder)
        {
            var (save, centerId, firstId, secondId) = SaveThreeConnectedPoles();

            // 逆辺だけを壊し、ブロックの復元順も入れ替える
            // Corrupt only the reverse edge and exercise both block restoration orders
            var reverseConnection = (JObject)SavedConnections(save, firstId).Single();
            if (removeToolGuid) Assert.IsTrue(reverseConnection.Remove("connectToolGuid"));
            else reverseConnection.Remove();
            var centerFirst = save["world"].OrderBy(b => (int)b["instanceId"] != centerId);
            save["world"] = new JArray(reverseLoadOrder ? centerFirst.Reverse() : centerFirst);

            ExpectDiscardWarning(centerId, firstId);
            using var loaded = LoadSave(save, TestModDirectory.ForUnitTestModDirectory);
            AssertOnlyRetainedPair(loaded, save, centerId, secondId, firstId);
        }

        [Test]
        public void 接続上限を下げてロードすると上限外のチェーンを両端から除外する()
        {
            var (save, centerId, firstId, secondId) = SaveThreeConnectedPoles();

            // 保存順の先頭を明示し、ロード側のマスタだけ上限を下げる
            // Verify which partner is first in the save and lower only the load-side master limit
            Assert.Less(firstId, secondId);
            CollectionAssert.AreEqual(new[] { firstId, secondId }, SavedConnections(save, centerId).Select(c => (int)c["targetBlockInstanceId"]));
            CreateLoadModWithLowerLimit();

            ExpectDiscardWarning(secondId, centerId);
            using var loaded = LoadSave(save, _loadModDirectory);
            AssertOnlyRetainedPair(loaded, save, centerId, firstId, secondId);
        }

        private static (JObject Save, int CenterId, int FirstId, int SecondId) SaveThreeConnectedPoles()
        {
            var (_, provider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            using var saveProvider = provider;

            // 歯車の隣接接続が混ざらない配置で、中央の柱から二本に張る
            // Connect a central pole to two leaves placed far enough apart to avoid gear meshing
            var center = PlacePole(10);
            var first = PlacePole(0);
            var second = PlacePole(20);
            if (second.BlockInstanceId.CompareTo(first.BlockInstanceId) < 0) (first, second) = (second, first);
            var record = new ConnectionLineRecord(ChainToolGuid, new[] { new ConnectToolMaterialCost(ForUnitTestItemId.ItemId4, 10) });
            foreach (var leaf in new[] { first, second })
            {
                Assert.IsTrue(center.TryAddChainConnection(leaf.BlockInstanceId, record));
                Assert.IsTrue(leaf.TryAddChainConnection(center.BlockInstanceId, record));
            }
            GameUpdater.UpdateOneTick();
            return (SaveJson(saveProvider), center.BlockInstanceId.AsPrimitive(), first.BlockInstanceId.AsPrimitive(), second.BlockInstanceId.AsPrimitive());

            #region Internal
            static IGearChainPole PlacePole(int x)
            {
                Assert.IsTrue(ServerContext.WorldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.GearChainPole, new Vector3Int(x, 0, 0),
                    BlockDirection.North, Array.Empty<BlockCreateParam>(), out var block));
                return block.GetComponent<IGearChainPole>();
            }

            #endregion
        }

        private void CreateLoadModWithLowerLimit()
        {
            var source = TestModDirectory.ForUnitTestModDirectory;
            _loadModDirectory = Path.Combine(Path.GetTempPath(), $"gear-chain-save-load-{Guid.NewGuid()}");
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories).Where(file => !file.EndsWith(".meta")))
            {
                var destination = Path.Combine(_loadModDirectory, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                File.Copy(file, destination);
            }

            // 原本には触れず、複製した対象ブロックの上限だけを変更する
            // Change only the target block's limit in the copy, leaving the original mod intact
            var path = Path.Combine(_loadModDirectory, "mods", "forUnitTest", "master", "blocks.json");
            var master = JObject.Parse(File.ReadAllText(path));
            var guid = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.GearChainPole).BlockGuid.ToString();
            var parameters = master["data"].Single(b => (string)b["blockGuid"] == guid)["blockParam"];
            Assert.AreEqual(2, (int)parameters["maxConnectionCount"]);
            parameters["maxConnectionCount"] = 1;
            File.WriteAllText(path, master.ToString());
        }

        private static void AssertOnlyRetainedPair(IServiceProvider loaded, JObject original, int centerId, int retainedId, int droppedId)
        {
            // 破棄した辺は台帳の両側と再保存結果のどちらにも残らない
            // The dropped edge is absent from both ledgers and from the next save
            Assert.IsFalse(GetPole(centerId).ContainsChainConnection(new BlockInstanceId(droppedId)));
            Assert.IsFalse(GetPole(droppedId).ContainsChainConnection(new BlockInstanceId(centerId)));
            var resaved = SaveJson(loaded);
            Assert.IsEmpty(SavedConnections(resaved, droppedId));
            foreach (var (from, to) in new[] { (centerId, retainedId), (retainedId, centerId) })
            {
                Assert.IsTrue(GetPole(from).TryGetChainConnectionRecord(new BlockInstanceId(to), out var record));
                Assert.AreEqual(ChainToolGuid, record.ConnectToolGuid);
                var material = record.Materials.Single();
                Assert.AreEqual((ForUnitTestItemId.ItemId4, 10), (material.ItemId, material.Count));
                var originalRecord = SavedConnections(original, from).Single(c => (int)c["targetBlockInstanceId"] == to);
                Assert.IsTrue(JToken.DeepEquals(originalRecord, SavedConnections(resaved, from).Single()));
            }

            // ロード時と再構築時の片方向エラーは Unity Test Runner が予期しないエラーとして検出する
            // Unity Test Runner fails on unexpected one-way errors during both load and rebuild
            var datastore = loaded.GetRequiredService<GearNetworkDatastore>();
            AssertNetworks();
            datastore.MarkTopologyDirty();
            datastore.RebuildIfDirty();
            AssertNetworks();

            #region Internal
            void AssertNetworks()
            {
                var centerNetwork = GetNetwork(datastore, centerId);
                Assert.AreSame(centerNetwork, GetNetwork(datastore, retainedId));
                Assert.AreNotSame(centerNetwork, GetNetwork(datastore, droppedId));
            }
            #endregion
        }

        private static ServiceProvider LoadSave(JObject save, string modDirectory)
        {
            var (_, provider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(modDirectory));
            ((WorldLoaderFromJson)provider.GetRequiredService<IWorldSaveDataLoader>()).Load(save);
            return provider;
        }

        private static JObject SaveJson(IServiceProvider provider) => SaveJsonObjectReader.Read(provider.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());

        private static JArray SavedConnections(JObject save, int id) =>
            (JArray)save["world"].Single(b => (int)b["instanceId"] == id)["state"][nameof(GearChainPoleComponent)]["connections"];

        private static IGearChainPole GetPole(int id) => ServerContext.WorldBlockDatastore.GetBlock(new BlockInstanceId(id)).GetComponent<IGearChainPole>();

        private static GearNetwork GetNetwork(GearNetworkDatastore datastore, int id)
        {
            Assert.IsTrue(datastore.TryGetGearNetwork(new BlockInstanceId(id), out var network));
            return network;
        }

        private static void ExpectDiscardWarning(int from, int to) => LogAssert.Expect(LogType.Warning,
            $"[GearChain] One-sided saved connection skipped: {new BlockInstanceId(from)} -> {new BlockInstanceId(to)}, partner did not select the reverse connection");
    }
}
