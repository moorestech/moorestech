using System;
using System.Collections.Generic;
using Core.Master;
using Game.UnlockState;
using Game.UnlockState.States;

namespace Client.Tests.Ui.State.Recipe.Source
{
    /// <summary>
    /// 機械レシピ・アイテム・ブロックの解放表を差し替えられるテスト用の解放状態
    /// Test unlock state with configurable machine recipe, item and block tables
    /// </summary>
    public sealed class FakeGameUnlockStateData : IGameUnlockStateData
    {
        private readonly Dictionary<Guid, MachineRecipeUnlockStateInfo> _machineRecipes = new();

        private readonly Dictionary<Guid, BlockUnlockStateInfo> _blocks = new();
        private readonly Dictionary<ItemId, ItemUnlockStateInfo> _items = new();

        public IReadOnlyDictionary<Guid, CraftRecipeUnlockStateInfo> CraftRecipeUnlockStateInfos { get; } = new Dictionary<Guid, CraftRecipeUnlockStateInfo>();
        public IReadOnlyDictionary<ItemId, ItemUnlockStateInfo> ItemUnlockStateInfos => _items;
        public IReadOnlyDictionary<Guid, ChallengeCategoryUnlockStateInfo> ChallengeCategoryUnlockStateInfos { get; } = new Dictionary<Guid, ChallengeCategoryUnlockStateInfo>();
        public IReadOnlyDictionary<Guid, MachineRecipeUnlockStateInfo> MachineRecipeUnlockStateInfos => _machineRecipes;
        public IReadOnlyDictionary<Guid, BlockUnlockStateInfo> BlockUnlockStateInfos => _blocks;
        public IReadOnlyDictionary<Guid, TrainCarUnlockStateInfo> TrainCarUnlockStateInfos { get; } = new Dictionary<Guid, TrainCarUnlockStateInfo>();
        public IReadOnlyDictionary<Guid, ConnectToolUnlockStateInfo> ConnectToolUnlockStateInfos { get; } = new Dictionary<Guid, ConnectToolUnlockStateInfo>();
        public bool IsBlueprintUnlocked => false;

        public void SetBlock(Guid blockGuid, bool unlocked)
        {
            _blocks[blockGuid] = new BlockUnlockStateInfo(blockGuid, unlocked);
        }

        public void SetItem(ItemId itemId, bool unlocked)
        {
            _items[itemId] = new ItemUnlockStateInfo(itemId, unlocked);
        }

        public void SetMachineRecipe(Guid recipeGuid, bool unlocked)
        {
            _machineRecipes[recipeGuid] = new MachineRecipeUnlockStateInfo(recipeGuid, unlocked);
        }
    }
}
