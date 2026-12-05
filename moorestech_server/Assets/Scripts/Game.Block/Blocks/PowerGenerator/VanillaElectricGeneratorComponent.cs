using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Core.Inventory;
using Core.Item.Interface;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.Fluid;
using Game.Block.Event;
using Game.Block.Factory.BlockTemplate;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Event;
using Game.Block.Interface.State;
using Game.Context;
using Game.EnergySystem;
using Game.Fluid;
using Mooresmaster.Model.BlocksModule;
using MessagePack;
using UniRx;

namespace Game.Block.Blocks.PowerGenerator
{
    public class VanillaElectricGeneratorComponent : IElectricGenerator, IOpenableBlockInventoryComponent, IBlockSaveState, IUpdatableBlockComponent, IFluidInventory, IBlockStateObservable, IOpenScreenOnlyBlockStateDetail
    {
        private readonly ElectricPower _infinityPower;
        private readonly bool _isInfinityPower;
        private readonly OpenableInventoryItemDataStoreService _itemDataStoreService;
        private readonly VanillaElectricGeneratorFuelService _fuelService;
        private readonly Subject<Unit> _onChangeBlockState = new();
        public IObservable<Unit> OnChangeBlockState => _onChangeBlockState;
        
        public VanillaElectricGeneratorComponent(
            BlockInstanceId blockInstanceId,
            BlockPositionInfo blockPositionInfo,
            ElectricGeneratorBlockParam param)
        {
            BlockPositionInfo = blockPositionInfo;
            BlockInstanceId = blockInstanceId;
            _isInfinityPower = param.IsInfinityPower;
            _infinityPower = new ElectricPower(param.InfinityPower);

            _itemDataStoreService = new OpenableInventoryItemDataStoreService(InvokeEvent, ServerContext.ItemStackFactory, param.FuelItemSlotCount);
            _fuelService = new VanillaElectricGeneratorFuelService(param, _itemDataStoreService);
        }

        public VanillaElectricGeneratorComponent(
            Dictionary<string, object> componentStates,
            BlockInstanceId blockInstanceId,
            BlockPositionInfo blockPositionInfo,
            ElectricGeneratorBlockParam param)
            : this(blockInstanceId, blockPositionInfo, param)
        {
            if (!BlockComponentStateReader.TryRead<VanillaElectricGeneratorSaveJsonObject>(componentStates, SaveKey, out var saveData)) return;

            _fuelService.Restore(saveData);
            RestoreInventory(saveData);

            #region Internal

            void RestoreInventory(VanillaElectricGeneratorSaveJsonObject dataObject)
            {
                if (dataObject.Items == null) return;

                // セーブデータからのロード時はイベントを発火しない（ブロックがまだWorldBlockDatastoreに登録されていないため）
                // Do not invoke events when loading from save data (block is not yet registered in WorldBlockDatastore)
                for (var i = 0; i < dataObject.Items.Count; i++)
                {
                    _itemDataStoreService.SetItemWithoutEvent(i, dataObject.Items[i].ToItemStack());
                }
            }

            #endregion
        }
        public BlockPositionInfo BlockPositionInfo { get; }
        
        public IItemStack InsertItem(IItemStack itemStack) { BlockException.CheckDestroy(this); return _itemDataStoreService.InsertItem(itemStack); }

        public IItemStack InsertItem(IItemStack itemStack, InsertItemContext context) => InsertItem(itemStack);

        public IItemStack GetItem(int slot) { BlockException.CheckDestroy(this); return _itemDataStoreService.GetItem(slot); }
        
        // 配置制約を持たないインベントリはどのスロットも受け入れる
        // An inventory without placement restrictions accepts every slot
        public bool IsAllowedToPlace(int slot, IItemStack itemStack) => true;

        public void SetItem(int slot, IItemStack itemStack) { BlockException.CheckDestroy(this); _itemDataStoreService.SetItem(slot, itemStack); }
        
        public int GetSlotSize() { BlockException.CheckDestroy(this); return _itemDataStoreService.GetSlotSize(); }
        
        public string SaveKey { get; } = typeof(VanillaElectricGeneratorComponent).FullName;
        public object GetSaveState()
        {
            BlockException.CheckDestroy(this);
            
            var saveData = new VanillaElectricGeneratorSaveJsonObject
            {
                Items = _itemDataStoreService.InventoryItems.Select(item => new ItemStackSaveJsonObject(item)).ToList(),
            };
            _fuelService.WriteSaveData(saveData);
            return saveData;
        }
        
        public BlockInstanceId BlockInstanceId { get; }
        
        public bool IsDestroy { get; private set; }
        
        public ElectricPower OutputEnergy()
        {
            BlockException.CheckDestroy(this);
            
            if (_isInfinityPower) return _infinityPower;
            return _fuelService.GetOutputEnergy();
        }
        
        public void Destroy()
        {
            IsDestroy = true;
        }
        public IReadOnlyList<IItemStack> InventoryItems => _itemDataStoreService.InventoryItems;
        
        public ReadOnlyCollection<IItemStack> CreateCopiedItems() { BlockException.CheckDestroy(this); return _itemDataStoreService.CreateCopiedItems(); }
        
        
        public IItemStack ReplaceItem(int slot, ItemId itemId, int count) { BlockException.CheckDestroy(this); return _itemDataStoreService.ReplaceItem(slot, itemId, count); }
        
        public IItemStack InsertItem(ItemId itemId, int count) { BlockException.CheckDestroy(this); return _itemDataStoreService.InsertItem(itemId, count); }
        
        public List<IItemStack> InsertItem(List<IItemStack> itemStacks) { BlockException.CheckDestroy(this); return _itemDataStoreService.InsertItem(itemStacks); }
        
        public bool InsertionCheck(List<IItemStack> itemStacks) { BlockException.CheckDestroy(this); return _itemDataStoreService.InsertionCheck(itemStacks); }
        
        public void SetItem(int slot, ItemId itemId, int count) { BlockException.CheckDestroy(this); _itemDataStoreService.SetItem(slot, itemId, count); }
        
        public IItemStack ReplaceItem(int slot, IItemStack itemStack) { BlockException.CheckDestroy(this); return _itemDataStoreService.ReplaceItem(slot, itemStack); }
        
        
        public void Update()
        {
            BlockException.CheckDestroy(this);
            if (_isInfinityPower) return;

            // 点き始め・燃え尽きのtickと、燃焼中で残燃料が進むtickに通知する
            // Notify on ignite/burn-out ticks and on every burning tick as the remaining fuel advances
            var transitioned = _fuelService.Update();
            if (transitioned || _fuelService.IsBurning) _onChangeBlockState.OnNext(Unit.Default);
        }

        public FluidStack AddLiquid(FluidStack fluidStack, ConnectedInfo connectedInfo)
        {
            BlockException.CheckDestroy(this);
            var remainder = _fuelService.AddLiquid(fluidStack);

            // タンクが増えたら表示を更新する
            // Refresh the display when the tank gained fluid
            if (remainder.Amount < fluidStack.Amount) _onChangeBlockState.OnNext(Unit.Default);
            return remainder;
        }

        public BlockStateDetail[] GetBlockStateDetails()
        {
            BlockException.CheckDestroy(this);

            // 稼働率は燃焼中なら1、無限電源も常に1
            // The operating rate is 1 while burning, and always 1 for infinite power
            var operatingRate = _isInfinityPower || _fuelService.IsBurning ? 1f : 0f;
            var power = new PowerGeneratorStateDetail(GameUpdater.TicksToSeconds(_fuelService.RemainingFuelTicks), GameUpdater.TicksToSeconds(_fuelService.CurrentFuelTotalTicks), operatingRate);
            var details = new List<BlockStateDetail> { new(PowerGeneratorStateDetail.StateDetailKey, MessagePackSerializer.Serialize(power), BlockStateDelivery.OpenScreenOnly) };

            // 燃料タンクを共通液体詳細でUIへ表示
            // Display the fuel tank in the UI using the shared machine fluid detail
            if (_fuelService.TryGetFuelTank(out var tank))
            {
                var fluid = new FluidMachineInventoryStateDetail(new List<FluidMessagePack> { tank }, new List<FluidMessagePack>());
                details.Add(new BlockStateDetail(FluidMachineInventoryStateDetail.BlockStateDetailKey, MessagePackSerializer.Serialize(fluid), BlockStateDelivery.OpenScreenOnly));
            }
            return details.ToArray();
        }

        public List<FluidStack> GetFluidInventory()
        {
            BlockException.CheckDestroy(this);
            return _fuelService.GetFluidInventory();
        }

        private void InvokeEvent(int slot, IItemStack itemStack)
        {
            BlockException.CheckDestroy(this);

            var blockInventoryUpdate = (BlockOpenableInventoryUpdateEvent)ServerContext.BlockOpenableInventoryUpdateEvent;
            var properties = new BlockOpenableInventoryUpdateEventProperties(BlockInstanceId, slot, itemStack);
            blockInventoryUpdate.OnInventoryUpdateInvoke(properties);
        }
    }
}
