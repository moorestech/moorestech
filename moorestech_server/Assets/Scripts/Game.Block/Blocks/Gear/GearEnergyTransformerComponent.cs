using System;
using System.Collections.Generic;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.EnergySystem;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Mooresmaster.Model.GearConsumptionModule;
using UniRx;
using UnityEngine;
using Game.Context;

namespace Game.Block.Blocks.Gear
{
    public class GearEnergyTransformer : IGearEnergyTransformer, IBlockStateObservable
    {
        public IObservable<Unit> OnChangeBlockState => _simpleGearService.BlockStateChange;

        public BlockInstanceId BlockInstanceId { get; }

        // 現在値の導出はserviceへ委譲。serviceも値を保持せず毎回networkから導出する
        // Current-value derivation is delegated to the service, which also holds nothing and derives from the network each call
        public RPM CurrentRpm => _simpleGearService.CurrentRpm;
        public Torque CurrentTorque => _simpleGearService.CurrentTorque;
        public bool IsCurrentClockwise => _simpleGearService.IsCurrentClockwise;

        public bool IsDestroy { get; private set; }

        public GearSimConsumption SimConsumption { get; }

        // 具体コンポーネントから変更要求される要求トルク倍率
        // Torque request rate pushed by concrete components
        public float TorqueRequestRate { get; private set; } = 1f;

        private readonly GearConsumption _consumption;
        private readonly SimpleGearService _simpleGearService;

        public GearEnergyTransformer(GearConsumption consumption, BlockInstanceId blockInstanceId, IBlockConnectorComponent<IGearEnergyTransformer> connectorComponent)
        {
            _consumption = consumption;
            SimConsumption = GearSimConsumption.FromMaster(consumption);
            BlockInstanceId = blockInstanceId;
            _simpleGearService = new SimpleGearService(this, connectorComponent);

            ServerContext.GetService<IGearNetworkDatastore>().AddGear(this);
        }

        public void SetTorqueRequestRate(float rate)
        {
            // 倍率が変わったときのみ所属networkへ需要変化を通知し再計算をスケジュールする
            // Notify the owning network of the demand change only when the rate actually changes, scheduling recalculation
            if (Mathf.Approximately(TorqueRequestRate, rate)) return;
            TorqueRequestRate = rate;
            ServerContext.GetService<IGearNetworkDatastore>().NotifyConsumerDemandChanged(this);
        }

        public BlockStateDetail[] GetBlockStateDetails()
        {
            return new[] { _simpleGearService.GetBlockStateDetail() };
        }

        // 歯車網の計算と同じ式・同じ係数・同じ倍率で要求トルクを出す(overrideさせない。網の計算と食い違うため)
        // The required torque from the same formula, coefficients and rate as the gear simulation (not overridable, or it would disagree with the simulation)
        public Torque GetRequiredTorque(RPM rpm, bool isClockwise)
        {
            return new Torque(GearSimTorqueFormula.CalcConsumerTorque(SimConsumption, rpm.AsPrimitive(), TorqueRequestRate));
        }

        // 現在のRPMとトルクに対する出力倍率を計算する
        // Calculate output scaling for the current RPM and torque
        public virtual float GetCurrentOperatingRate()
        {
            return _consumption == null ? 0f : GearConsumptionCalculator.CalcOperatingRate(_consumption, CurrentRpm, CurrentTorque, TorqueRequestRate);
        }

        // 基準電力に稼働率を乗じた現在供給電力を返す
        // Return current supplied power as base power multiplied by operating rate
        public virtual ElectricPower GetCurrentSuppliedPower()
        {
            return _consumption == null ? new ElectricPower(0) : GearConsumptionCalculator.CalcCurrentPower(_consumption, GetCurrentOperatingRate());
        }

        public void NotifyStateChanged()
        {
            _simpleGearService.NotifyStateChanged();
        }

        public List<GearConnect> GetGearConnects()
        {
            return _simpleGearService.GetGearConnects();
        }

        public void Destroy()
        {
            IsDestroy = true;
            ServerContext.GetService<IGearNetworkDatastore>().RemoveGear(this);
            _simpleGearService.Destroy();
        }
    }
}
