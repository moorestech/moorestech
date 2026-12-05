using System;
using System.Collections.Generic;
using Game.Block.Blocks.PowerGenerator;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Gear.Common;
using MessagePack;
using Mooresmaster.Model.BlocksModule;
using UniRx;
using Game.Context;

namespace Game.Block.Blocks.Gear
{
    public class FuelGearGeneratorComponent : GearEnergyTransformer, IGearGenerator, IBlockSaveState, IBlockStateObservable, IOpenScreenOnlyBlockStateDetail
    {
        public string SaveKey => "fuelGearGenerator";

        public int TeethCount { get; }
        public RPM GenerateRpm { get; private set; }
        public Torque GenerateTorque { get; private set; }
        public bool GenerateIsClockwise => true;

        // 燃料が時間で減り枯渇検知が要るため毎tick駆動が必要
        // Needs per-tick driving because fuel depletes over time and exhaustion must be detected
        public bool RequiresContinuousTick => true;
        public IObservable<Unit> OnChangeBlockState => _onChangeBlockState;

        // ギア生成に必要な子コンポーネントとサービスを集約して保持する
        // Hold child components and services required to drive gear generation
        private readonly FuelGearGeneratorFluidComponent _fluidComponent;
        private readonly FuelGearGeneratorFuelService _fuelService;
        private readonly FuelGearGeneratorStateService _stateService;
        private readonly Subject<Unit> _onChangeBlockState;

        // 直前に状態の変化を告げたときの中身(燃料の残り・燃料の総量・負荷率)。配る中身が動いたtickだけ告げるために持つ
        // The contents (fuel remaining, fuel total, load rate) as of the last state-change notice; kept so only ticks that move the delivered contents notify
        private uint _notifiedRemainingFuelTicks;
        private uint _notifiedCurrentFuelTicks;
        private float _notifiedOperatingRate;

        // コンストラクタで依存コンポーネントを受け取り、初期状態を整える
        // Accept dependent components via constructor and set up the initial generator state
        public FuelGearGeneratorComponent(
            FuelGearGeneratorBlockParam param,
            BlockInstanceId blockInstanceId,
            IBlockConnectorComponent<IGearEnergyTransformer> connectorComponent,
            FuelGearGeneratorItemComponent itemComponent,
            FuelGearGeneratorFluidComponent fluidComponent)
            : base(null, blockInstanceId, connectorComponent)
        {
            _fluidComponent = fluidComponent;
            _fuelService = new FuelGearGeneratorFuelService(param, itemComponent.InventoryService, fluidComponent);
            _stateService = new FuelGearGeneratorStateService(param, _fuelService, fluidComponent);
            _onChangeBlockState = new Subject<Unit>();

            TeethCount = param.TeethCount;
            GenerateRpm = _stateService.CurrentGeneratedRpm;
            GenerateTorque = _stateService.CurrentGeneratedTorque;
        }

        // セーブデータから復元する際に呼ばれる補助コンストラクタ
        // Auxiliary constructor used for restoring the component from saved state
        public FuelGearGeneratorComponent(
            Dictionary<string, object> componentStates,
            FuelGearGeneratorBlockParam param,
            BlockInstanceId blockInstanceId,
            IBlockConnectorComponent<IGearEnergyTransformer> connectorComponent,
            FuelGearGeneratorItemComponent itemComponent,
            FuelGearGeneratorFluidComponent fluidComponent)
            : this(param, blockInstanceId, connectorComponent, itemComponent, fluidComponent)
        {
            if (!BlockComponentStateReader.TryRead<FuelGearGeneratorSaveData>(componentStates, SaveKey, out var saveData)) return;

            _fuelService.Restore(saveData);
            _stateService.Restore(saveData);
            GenerateRpm = _stateService.CurrentGeneratedRpm;
            GenerateTorque = _stateService.CurrentGeneratedTorque;
        }

        // GearTickUpdaterから毎tick呼ばれ、確定済み負荷率で燃料と状態を進める。出力が変化したら再配分を自己通知する
        // Called by GearTickUpdater each tick to advance fuel and state with the settled load rate, self-notifying on output change
        public void ConsumeGeneratorTick(float networkLoadRate)
        {
            BlockException.CheckDestroy(this);

            _stateService.TryUpdate(networkLoadRate, out var newRpm, out var newTorque);

            // 出力の値が実際に動いたtickは必ず網へ知らせる。網は知らされた値だけで計算するので、閾値未満の変化も落とさない
            // Every tick the output value actually moves is reported to the network; the network computes only from reported values, so sub-threshold moves are not dropped
            var outputMoved = newRpm.AsPrimitive() != GenerateRpm.AsPrimitive() || newTorque.AsPrimitive() != GenerateTorque.AsPrimitive();
            GenerateRpm = newRpm;
            GenerateTorque = newTorque;
            if (outputMoved) ServerContext.GetService<IGearNetworkDatastore>().NotifyGeneratorOutputChanged(this);

            // 配っている中身(燃料の残り・燃料の総量・負荷率)が動いたtickだけ、状態の変化を告げる
            // Announce a state change only on ticks where the delivered contents (fuel remaining, fuel total, load rate) moved
            var remainingFuelTicks = _fuelService.RemainingFuelTicks;
            var currentFuelTicks = _fuelService.CurrentFuelTicks;
            if (remainingFuelTicks == _notifiedRemainingFuelTicks && currentFuelTicks == _notifiedCurrentFuelTicks && networkLoadRate == _notifiedOperatingRate) return;
            _notifiedRemainingFuelTicks = remainingFuelTicks;
            _notifiedCurrentFuelTicks = currentFuelTicks;
            _notifiedOperatingRate = networkLoadRate;
            _onChangeBlockState.OnNext(Unit.Default);
        }

        public object GetSaveState()
        {
            BlockException.CheckDestroy(this);
            var saveData = new FuelGearGeneratorSaveData(_stateService, _fuelService);
            return saveData;
        }

        public BlockStateDetail[] GetBlockStateDetails()
        {
            BlockException.CheckDestroy(this);

            // 燃料の燃え具合は発電機の画面が読む。回転数・トルクは歯車の複製から読まれるのでここには載せない
            // The generator screen reads the fuel burn state; rpm and torque are read from the gear replica and are not carried here
            var network = ServerContext.GetService<IGearNetworkDatastore>().GetGearNetwork(BlockInstanceId);
            var powerGeneratorStateDetail = new PowerGeneratorStateDetail(_fuelService, network.CurrentGearNetworkInfo.OperatingRate);
            return new[] { new BlockStateDetail(PowerGeneratorStateDetail.StateDetailKey, MessagePackSerializer.Serialize(powerGeneratorStateDetail), BlockStateDelivery.OpenScreenOnly) };
        }
    }
}
