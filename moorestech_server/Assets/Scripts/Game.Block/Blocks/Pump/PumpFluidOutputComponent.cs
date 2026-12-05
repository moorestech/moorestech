using System;
using System.Collections.Generic;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.Fluid;
using Game.Block.Component;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.State;
using Game.Fluid;
using MessagePack;
using Mooresmaster.Model.FluidInventoryConnectsModule;
using Game.Block.Interface.Component.ConnectJudge;
using UniRx;

namespace Game.Block.Blocks.Pump
{
    /// <summary>
    /// Holds an inner fluid tank and pushes it to connected pipes each update.
    /// Output-only for external inventories; internal generators enqueue via AddLiquid.
    /// </summary>
    public class PumpFluidOutputComponent : IFluidInventory, IUpdatableBlockComponent, IBlockSaveState, IBlockStateObservable, IOpenScreenOnlyBlockStateDetail
    {
        public string SaveKey  { get; }  = typeof(PumpFluidOutputComponent).FullName;

        // 内部タンクの空き容量。稼働可否の方針はPumpFluidGenerationUtilityが持ち、ここは事実だけを公開する
        // Free space in the inner tank; the generation policy lives in PumpFluidGenerationUtility, this only exposes the fact
        public double RoomAmount => _tank.Capacity - _tank.Amount;

        // 直前のUpdateで接続先へ搬出した量。セーブしないため、ロード直後の1tickは0（待機基準）から始まる
        // Amount pushed to the targets in the previous Update; it is not saved, so the first tick after a load starts at zero (the idle basis)
        public double PushedAmountLastUpdate { get; private set; }
        private readonly FluidContainer _tank;
        private readonly BlockConnectorComponent<IFluidInventory, DefaultContext<IFluidInventory>> _fluidConnector;
        private readonly Subject<Unit> _onChangeBlockState = new();

        public IObservable<Unit> OnChangeBlockState => _onChangeBlockState;

        public PumpFluidOutputComponent(float capacity, BlockConnectorComponent<IFluidInventory, DefaultContext<IFluidInventory>> fluidConnector)
        {
            _tank = new FluidContainer(capacity);
            _fluidConnector = fluidConnector;
        }

        public PumpFluidOutputComponent(Dictionary<string, object> componentStates, float capacity, BlockConnectorComponent<IFluidInventory, DefaultContext<IFluidInventory>> fluidConnector) : this(capacity, fluidConnector)
        {
            if (!BlockComponentStateReader.TryRead<FluidContainerSaveJsonObject>(componentStates, SaveKey, out var json))
            {
                return;
            }

            var restoredAmount = Math.Min(json.Amount, _tank.Capacity);

            _tank.Amount = restoredAmount;
            _tank.FluidId = json.FluidId;
        }

        public void Update()
        {
            // Push fluid to connected inventories
            var pushedAmount = 0.0;
            foreach (var (inventory, info) in _fluidConnector.ConnectedTargets)
            {
                if (_tank.Amount <= 0) break;

                var flowRate = GetFlowRate(info);
                var transferAmount = Math.Min(_tank.Amount, flowRate * GameUpdater.SecondsPerTick);
                if (transferAmount <= 0) continue;

                var stack = new FluidStack(transferAmount, _tank.FluidId);
                var remaining = inventory.AddLiquid(stack, info);
                var transferred = transferAmount - remaining.Amount;
                if (transferred > 0)
                {
                    _tank.Amount -= transferred;
                    if (_tank.Amount <= 0)
                    {
                        _tank.Amount = 0;
                        _tank.FluidId = FluidMaster.EmptyFluidId;
                    }
                    pushedAmount += transferred;
                }
            }

            // maintenance
            if (_tank.Amount <= 0)
            {
                _tank.FluidId = FluidMaster.EmptyFluidId;
            }

            // 1tickの搬出は接続先が何本でも1つの状態変化。ループ内で発火すると接続数だけ多重通知になる
            // One tick's push is a single state change however many targets there are; firing inside the loop would notify once per target
            PushedAmountLastUpdate = pushedAmount;
            if (0 < pushedAmount) _onChangeBlockState.OnNext(Unit.Default);

            #region Internal

            double GetFlowRate(ConnectedInfo info)
            {
                if (info.SelfConnector is IFluidConnector fluidConnector)
                {
                    return fluidConnector.Option.FlowCapacity;
                }
                throw new ArgumentException("FluidConnectOption is not set on connector");
            }

            #endregion
        }

        // 生成tickの通知はポンプ本体（Processor / GearPumpComponent）が担うため、ここでは通知しない
        // The pump itself (the processor / GearPumpComponent) notifies on generating ticks, so no notification is raised here
        public void EnqueueGeneratedFluid(FluidStack fluidStack)
        {
            _tank.AddLiquid(fluidStack);
        }

        public FluidStack AddLiquid(FluidStack fluidStack, ConnectedInfo connectedInfo)
        {
            // 外部からの注入は拒否する（供給専用）
            // Refuse external injections (supply only)
            return fluidStack;
        }

        public object GetSaveState()
        {
            BlockException.CheckDestroy(this);

            var state = new FluidContainerSaveJsonObject(_tank);

            return state;
        }

        public BlockStateDetail[] GetBlockStateDetails()
        {
            BlockException.CheckDestroy(this);

            // ポンプは供給専用なので入力タンク0本、内部タンクを出力タンク1本として配信する
            // A pump is output-only, so it publishes zero input tanks and its inner tank as the single output tank
            var outputTanks = new List<FluidMessagePack> { new(_tank.FluidId, _tank.Amount, _tank.Capacity) };
            var detail = new FluidMachineInventoryStateDetail(new List<FluidMessagePack>(), outputTanks);
            return new[] { new BlockStateDetail(FluidMachineInventoryStateDetail.BlockStateDetailKey, MessagePackSerializer.Serialize(detail), BlockStateDelivery.OpenScreenOnly) };
        }

        public bool IsDestroy { get; private set; }
        public void Destroy()
        {
            IsDestroy = true;
            _onChangeBlockState?.Dispose();
        }

        public List<FluidStack> GetFluidInventory()
        {
            var list = new List<FluidStack>();
            if (_tank.Amount > 0)
            {
                list.Add(new FluidStack(_tank.Amount, _tank.FluidId));
            }
            return list;
        }
    }
    
}
