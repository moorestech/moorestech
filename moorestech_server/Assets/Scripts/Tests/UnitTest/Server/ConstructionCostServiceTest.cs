using System;
using System.Linq;
using Core.Item;
using Core.Master;
using Game.Construction;
using Game.Context;
using Game.PlayerInventory.Interface;
using Microsoft.Extensions.DependencyInjection;
using Mooresmaster.Model.BlocksModule;
using NUnit.Framework;
using Server.Boot;
using Server.Protocol.PacketResponse.Util.Construction;
using Tests.Module.TestMod;

namespace Tests.UnitTest.Server
{
    public class ConstructionCostServiceTest
    {
        private const int PlayerId = 1;

        private static readonly Guid Material1Guid = Guid.Parse("00000000-0000-0000-1234-000000000003"); // Test3
        private static readonly Guid Material2Guid = Guid.Parse("00000000-0000-0000-1234-000000000004"); // Test4

        // TestBlockのrequiredItems = Test3×2 + Test4×1 をコスト定義として使う
        // Use TestBlock's requiredItems (Test3 x2 + Test4 x1) as the cost definition

        [Test]
        public void 所持数が足りればHasRequiredItemsはtrue()
        {
            var serviceProvider = CreateServer();
            var inventory = GetInventory(serviceProvider);
            var requiredItems = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.BlockId).RequiredItems;

            inventory.SetItem(0, ServerContext.ItemStackFactory.Create(MasterHolder.ItemMaster.GetItemId(Material1Guid), 2));
            inventory.SetItem(1, ServerContext.ItemStackFactory.Create(MasterHolder.ItemMaster.GetItemId(Material2Guid), 1));

            Assert.IsTrue(ConstructionCostService.HasRequiredItems(ConstructionCostItems.ToItemCounts(requiredItems), inventory.InventoryItems));
        }

        [Test]
        public void 一部素材が不足していればHasRequiredItemsはfalse()
        {
            var serviceProvider = CreateServer();
            var inventory = GetInventory(serviceProvider);
            var requiredItems = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.BlockId).RequiredItems;

            inventory.SetItem(0, ServerContext.ItemStackFactory.Create(MasterHolder.ItemMaster.GetItemId(Material1Guid), 1));
            inventory.SetItem(1, ServerContext.ItemStackFactory.Create(MasterHolder.ItemMaster.GetItemId(Material2Guid), 1));

            Assert.IsFalse(ConstructionCostService.HasRequiredItems(ConstructionCostItems.ToItemCounts(requiredItems), inventory.InventoryItems));
        }

        [Test]
        public void ConsumeRequiredItemsは複数スロットにまたがって減算する()
        {
            var serviceProvider = CreateServer();
            var inventory = GetInventory(serviceProvider);
            var requiredItems = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.BlockId).RequiredItems;
            var material1Id = MasterHolder.ItemMaster.GetItemId(Material1Guid);
            var material2Id = MasterHolder.ItemMaster.GetItemId(Material2Guid);

            // 先頭スロットから消費確認
            // Split Test3 across two slots and verify consumption starts from the first slot
            inventory.SetItem(0, ServerContext.ItemStackFactory.Create(material1Id, 1));
            inventory.SetItem(5, ServerContext.ItemStackFactory.Create(material1Id, 3));
            inventory.SetItem(1, ServerContext.ItemStackFactory.Create(material2Id, 2));

            ConstructionCostService.ConsumeRequiredItems(ConstructionCostItems.ToItemCounts(requiredItems), inventory);

            Assert.AreEqual(0, inventory.GetItem(0).Count);
            Assert.AreEqual(2, inventory.GetItem(5).Count);
            Assert.AreEqual(1, inventory.GetItem(1).Count);
        }

        [Test]
        public void CreateRefundItemsはコスト全額のスタックを返す()
        {
            CreateServer();
            var requiredItems = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.BlockId).RequiredItems;

            var refundItems = ConstructionCostService.CreateRefundItems(ConstructionCostItems.ToItemCounts(requiredItems));

            Assert.AreEqual(2, refundItems.Count);
            Assert.AreEqual(MasterHolder.ItemMaster.GetItemId(Material1Guid), refundItems[0].Id);
            Assert.AreEqual(2, refundItems[0].Count);
            Assert.AreEqual(MasterHolder.ItemMaster.GetItemId(Material2Guid), refundItems[1].Id);
            Assert.AreEqual(1, refundItems[1].Count);
        }

        [Test]
        public void CreateRefundItemsはMaxStackを超えるコストを上限ごとに分けて返す()
        {
            CreateServer();
            var material1Id = MasterHolder.ItemMaster.GetItemId(Material1Guid);
            var material2Id = MasterHolder.ItemMaster.GetItemId(Material2Guid);
            Assert.AreEqual(100, ItemStackLevelDataStore.Instance.GetMaxStack(material2Id));

            // 核融合炉の鋼鉄板600(上限200)と同じ形: 上限超えのコストで例外にならず総数を保つ
            // Same shape as the fusion reactor's 600 steel plates (limit 200): no exception and totals preserved
            var refundItems = ConstructionCostService.CreateRefundItems(new[] { (material2Id, 230), (material1Id, 2) });

            CollectionAssert.AreEqual(new[] { 100, 100, 30 }, refundItems.Where(s => s.Id == material2Id).Select(s => s.Count).ToArray());
            CollectionAssert.AreEqual(new[] { 2 }, refundItems.Where(s => s.Id == material1Id).Select(s => s.Count).ToArray());
            Assert.AreEqual(4, refundItems.Count);
        }

        [Test]
        public void 車両requiredItemsをItemCountsへ変換できる()
        {
            CreateServer();

            // 車両用の生成型はblocks用と別型のため、変換オーバーロードで正準形に揃える
            // Train-car generated type differs from the blocks one, so the overload normalizes it
            var trainCar = MasterHolder.TrainUnitMaster.Train.TrainCars[0];
            var itemCounts = ConstructionCostItems.ToItemCounts(trainCar.RequiredItems);

            Assert.IsTrue(itemCounts.Length > 0);
            Assert.AreEqual(MasterHolder.ItemMaster.GetItemId(trainCar.RequiredItems[0].ItemGuid), itemCounts[0].itemId);
            Assert.AreEqual(trainCar.RequiredItems[0].Count, itemCounts[0].count);
        }

        [Test]
        public void requiredItemsがnullなら空のItemCountsを返す()
        {
            CreateServer();
            Assert.AreEqual(0, ConstructionCostItems.ToItemCounts((ConstructionRequiredItemElement[])null).Length);
        }

        private static ServiceProvider CreateServer()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            return serviceProvider;
        }

        private static global::Core.Inventory.IOpenableInventory GetInventory(ServiceProvider serviceProvider)
        {
            return serviceProvider.GetService<IPlayerInventoryDataStore>().GetInventoryData(PlayerId).MainOpenableInventory;
        }
    }
}
