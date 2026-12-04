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
    public class FuelGearGeneratorComponent : GearEnergyTransformer, IGearGenerator, IBlockSaveState, IBlockStateObservable
    {
        public string SaveKey => "fuelGearGenerator";

        public int TeethCount { get; }
        public RPM GenerateRpm { get; private set; }
        public Torque GenerateTorque { get; private set; }
        public bool GenerateIsClockwise => true;

        // 燃料が時間で減り枯渇検知が要るため毎tick駆動が必要
        // Needs per-tick driving because fuel depletes over time and exhaustion must be detected
        public bool RequiresContinuousTick => true;
        public new IObservable<Unit> OnChangeBlockState => _onChangeBlockState;

        // ギア生成に必要な子コンポーネントとサービスを集約して保持する
        // Hold child components and services required to drive gear generation
        private readonly FuelGearGeneratorFluidComponent _fluidComponent;
        private readonly FuelGearGeneratorFuelService _fuelService;
        private readonly FuelGearGeneratorStateService _stateService;
        private readonly Subject<Unit> _onChangeBlockState;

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

            var changed = _stateService.TryUpdate(networkLoadRate, out var newRpm, out var newTorque);

            // 出力の値が実際に動いたtickは必ず網へ知らせる。網は知らされた値だけで計算するので、閾値未満の変化も落とさない
            // Every tick the output value actually moves is reported to the network; the network computes only from reported values, so sub-threshold moves are not dropped
            var outputMoved = newRpm.AsPrimitive() != GenerateRpm.AsPrimitive() || newTorque.AsPrimitive() != GenerateTorque.AsPrimitive();
            GenerateRpm = newRpm;
            GenerateTorque = newTorque;
            if (outputMoved) ServerContext.GetService<IGearNetworkDatastore>().NotifyGeneratorOutputChanged(this);

            if (changed || newRpm.AsPrimitive() > 0f)
            {
                _onChangeBlockState.OnNext(Unit.Default);
            }
        }

        public object GetSaveState()
        {
            BlockException.CheckDestroy(this);
            var saveData = new FuelGearGeneratorSaveData(_stateService, _fuelService);
            return saveData;
        }

        public new BlockStateDetail[] GetBlockStateDetails()
        {
            BlockException.CheckDestroy(this);
            
            var network = ServerContext.GetService<IGearNetworkDatastore>().GetGearNetwork(BlockInstanceId);
            var fuelGearGeneratorDetail = CreateFuelGearGeneratorStateDetail();
            var powerGeneratorDetail = CreatePowerGeneratorStateDetail();
            
            const int addCount = 2;
            var baseDetails = base.GetBlockStateDetails();
            var result = new BlockStateDetail[baseDetails.Length + addCount];
            result[0] = fuelGearGeneratorDetail;
            result[1] = powerGeneratorDetail;
            
            Array.Copy(baseDetails, 0, result, addCount, baseDetails.Length);
            return result;
            
            #region Internal
            
            BlockStateDetail CreateFuelGearGeneratorStateDetail()
            {
                var gearGenerator = new FuelGearGeneratorBlockStateDetail(_stateService, _fluidComponent, GenerateIsClockwise);
                return new BlockStateDetail(FuelGearGeneratorBlockStateDetail.FuelGearGeneratorBlockStateDetailKey, MessagePackSerializer.Serialize(gearGenerator));
            }
            
            BlockStateDetail CreatePowerGeneratorStateDetail()
            {
                var operatingRate = network.CurrentGearNetworkInfo.OperatingRate;
                var powerGeneratorStateDetail = new PowerGeneratorStateDetail(_fuelService, operatingRate);
                return new BlockStateDetail(PowerGeneratorStateDetail.StateDetailKey, MessagePackSerializer.Serialize(powerGeneratorStateDetail));
            }
            
            #endregion
        }
    }
}
