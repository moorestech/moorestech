using System;
using Core.Item.Interface;
using Core.Master;
using Game.Block.Blocks.Machine.Inventory;
using Game.Block.Blocks.Machine.Inventory.Input;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Block.Interface.MachineUpgrade;
using Game.Context;
using Mooresmaster.Model.MachineRecipesModule;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.Util;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;
using static Tests.CombinedTest.Core.Machine.Upgrade.InputLevelStall.MachineInputLevelStallTestUtil;
using static Tests.Module.TestMod.ForUnitTestLevelInheritanceIds;

namespace Tests.CombinedTest.Core.Machine
{
    // 詰まった搬入元は同じ個体を毎tick渡し直す。機械は何も変わらない間だけ答えを使い回し、変わったら必ず計算し直す
    // A blocked source re-offers the same instance every tick; the machine reuses its answer only while nothing changed and always recomputes once something did
    public class MachineUnchangedRefusalTest
    {
        private static readonly Guid BasicRecipeGuid = new("bd3d4d7d-9c3b-4ae1-875b-950327eedd9d");

        [Test]
        public void 同じ個体の再投入では確保せずスロットが空いたら入る()
        {
            var (block, recipe) = PlaceMachine();
            MachineRecipeSelectTestUtil.SelectRecipe(block, recipe);
            var inventory = block.GetComponent<VanillaMachineBlockInventoryComponent>();
            var blockInventory = (IBlockInventory)inventory;
            var itemId = MasterHolder.ItemMaster.GetItemId(recipe.InputItems[0].ItemGuid);
            var cap = recipe.InputItems[0].Count * 3;
            inventory.SetItem(0, ServerContext.ItemStackFactory.Create(itemId, cap));

            // キャッシュを温めてから、NUnit の処理を計測区間に含めずに再投入を測る
            // Warm the cache, then measure re-offers without including NUnit in the sample
            var waiting = ServerContext.ItemStackFactory.Create(itemId, 5);
            for (var i = 0; i < 3; i++) Assert.AreSame(waiting, blockInventory.InsertItem(waiting, InsertItemContext.Empty));
            IItemStack refused = null;
            Assert.That(() =>
            {
                for (var i = 0; i < 32; i++) refused = blockInventory.InsertItem(waiting, InsertItemContext.Empty);
            }, Is.Not.AllocatingGCMemory());
            Assert.AreSame(waiting, refused);

            // 値が同じ別個体なら仮想挿入が走るため、計測が確保を検出できることも確認する
            // An equal but distinct instance runs the simulation, also proving that the meter detects allocations
            var another = ServerContext.ItemStackFactory.Create(itemId, 5);
            Assert.That(() => { refused = blockInventory.InsertItem(another, InsertItemContext.Empty); }, Is.AllocatingGCMemory());
            Assert.AreSame(another, refused);

            // 加工で減った扱いでスロットを空けると、同じ個体が次の渡し直しで入る
            // Once the slot is freed as if processing consumed it, the same instance goes in on the next re-offer
            Assert.AreSame(waiting, blockInventory.InsertItem(waiting, InsertItemContext.Empty));
            Assert.AreEqual(cap, inventory.GetItem(0).Count);
            inventory.SetItem(0, ServerContext.ItemStackFactory.Create(itemId, cap - 3));
            var remainder = blockInventory.InsertItem(waiting, InsertItemContext.Empty);

            Assert.AreEqual(cap, inventory.GetItem(0).Count);
            Assert.AreEqual(2, remainder.Count);
        }

        [Test]
        public void スロット参照が同じでもレシピを切り替えたら入る()
        {
            var (block, inventory) = SetUpMachine(CappedInheritRecipeGuid);
            var blockInventory = (IBlockInventory)inventory;
            var waiting = ServerContext.ItemStackFactory.Create(Source(2), 1);
            var sourceSlot = inventory.GetItem(0);
            var otherSlot = inventory.GetItem(1);
            PrimeRefusal(blockInventory, waiting);

            // 上限つきから上限なしに変更し、スロット参照の変化なしでキャッシュが無効になることを確かめる
            // Switch from capped to uncapped and verify invalidation without a change in slot references
            MachineRecipeSelectTestUtil.SelectRecipe(block, MasterHolder.MachineRecipesMaster.GetRecipeElement(InheritRecipeGuid));
            Assert.AreSame(sourceSlot, inventory.GetItem(0));
            Assert.AreSame(otherSlot, inventory.GetItem(1));
            var remainder = blockInventory.InsertItem(waiting, InsertItemContext.Empty);

            Assert.AreEqual(1, inventory.GetItem(0).Count);
            Assert.AreEqual(0, remainder.Count);
        }

        [Test]
        public void スタック上限で断られた同じ個体は上限が上がった時点で入る()
        {
            var (block, recipe) = PlaceMachine();
            var itemGuid = recipe.InputItems[0].ItemGuid;
            var itemId = MasterHolder.ItemMaster.GetItemId(itemGuid);
            var originalLimit = ServerContext.GetService<IItemStackLevelLookup>().GetMaxStack(itemId);

            // レシピ要求数を増やし、スタック上限だけで止まる状態を作る
            // Raise the recipe requirement so that only the stack limit blocks insertion
            var json = JObject.FromObject(recipe);
            var input = (JObject)((JArray)json.GetValue("inputItems", StringComparison.OrdinalIgnoreCase))[0];
            input.Property("count", StringComparison.OrdinalIgnoreCase).Value = originalLimit + 50;
            MachineRecipeSelectTestUtil.SelectRecipe(block, json.ToObject<MachineRecipeMasterElement>());
            var inventory = block.GetComponent<VanillaMachineBlockInventoryComponent>();
            var blockInventory = (IBlockInventory)inventory;
            var fullSlot = ServerContext.ItemStackFactory.Create(itemId, originalLimit);
            inventory.SetItem(0, fullSlot);
            var waiting = ServerContext.ItemStackFactory.Create(itemId, 10);
            PrimeRefusal(blockInventory, waiting);

            // マスタは変えず、実際の解放通知を通った次tickで再投入する
            // Retry on the tick after a real unlock notification, without mutating master data
            ServerContext.GetService<IItemStackLevelUnlocker>().UnlockStackLevel(itemGuid, 2);
            RunTicks(1);
            Assert.AreSame(fullSlot, inventory.GetItem(0));
            Assert.AreEqual(0, blockInventory.InsertItem(waiting, InsertItemContext.Empty).Count);
            Assert.AreEqual(originalLimit + waiting.Count, inventory.GetItem(0).Count);
        }

        [Test]
        public void 製作上限の解放の次tickで同じ個体が入る()
        {
            var (_, inventory) = SetUpMachine(CappedInheritRecipeGuid);
            var blockInventory = (IBlockInventory)inventory;
            var waiting = ServerContext.ItemStackFactory.Create(Source(2), 1);
            var emptySlot = inventory.GetItem(0);
            PrimeRefusal(blockInventory, waiting);

            var unlock = MasterHolder.ResearchMaster.GetResearch(CraftCapResearchGuid).ClearedActions.items[0];
            ServerContext.GetService<ILevelInheritanceCraftCapUnlocker>().ApplyUnlockLevelInheritanceCraftLevelAction(unlock);
            RunTicks(1);
            Assert.AreSame(emptySlot, inventory.GetItem(0));
            Assert.AreEqual(0, blockInventory.InsertItem(waiting, InsertItemContext.Empty).Count);
            Assert.AreEqual(waiting.Id, inventory.GetItem(0).Id);
            Assert.AreEqual(1, inventory.GetItem(0).Count);
        }

        [Test]
        public void 同じ拒否を返し続ける間は停止理由の時刻が更新される()
        {
            var (block, inventory) = SetUpMachine(CappedInheritRecipeGuid);
            var blockInventory = (IBlockInventory)inventory;
            var waiting = ServerContext.ItemStackFactory.Create(Source(2), 1);
            PrimeRefusal(blockInventory, waiting);

            // 最初の拒否から2tickを超えても、毎tick渡せば停止理由は期限切れにならない
            // Even beyond the first refusal's two-tick window, re-offering every tick keeps the stall visible
            for (var i = 0; i < 3; i++)
            {
                RunTicks(1);
                Assert.AreSame(waiting, blockInventory.InsertItem(waiting, InsertItemContext.Empty));
                AssertStalled(block, MachineInputLevelRefusalReason.AboveCraftCap, waiting.Id);
            }
            RunTicks(2);
            AssertNotStalled(block);
        }

        private static void PrimeRefusal(IBlockInventory inventory, IItemStack waiting)
        {
            for (var i = 0; i < 2; i++) Assert.AreSame(waiting, inventory.InsertItem(waiting, InsertItemContext.Empty));
        }

        private static (IBlock block, MachineRecipeMasterElement recipe) PlaceMachine()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var recipe = MasterHolder.MachineRecipesMaster.GetRecipeElement(BasicRecipeGuid);
            var blockId = MasterHolder.BlockMaster.GetBlockId(recipe.BlockGuid);
            ServerContext.WorldBlockDatastore.TryAddBlock(blockId, Vector3Int.one, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var block);
            return (block, recipe);
        }
    }
}
