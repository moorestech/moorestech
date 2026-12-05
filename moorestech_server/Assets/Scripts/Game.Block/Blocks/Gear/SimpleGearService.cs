using System.Collections.Generic;
using Game.Block.Interface.Component;
using Game.Gear.Common;
using Game.Context;

namespace Game.Block.Blocks.Gear
{
    // gearの現在値導出と接続列挙を担うサービス。現在値は保持せず、毎回所属networkから導出する
    // Service deriving gear current values and enumerating connections. Holds no current values; derives them from the owning network each call
    public class SimpleGearService
    {
        // 現在値導出に必要なIDと要求トルク計算をownerへ委譲する
        // Delegate the id and required-torque calculation needed for derivation to the owner
        private readonly IGearEnergyTransformer _owner;
        private readonly IBlockConnectorComponent<IGearEnergyTransformer> _connectorComponent;

        public SimpleGearService(IGearEnergyTransformer owner, IBlockConnectorComponent<IGearEnergyTransformer> connectorComponent)
        {
            _owner = owner;
            _connectorComponent = connectorComponent;
        }

        // コネクタ経由の隣接gear接続を列挙する
        // Enumerate adjacent gear connections via the connector
        public List<GearConnect> GetGearConnects()
        {
            var result = new List<GearConnect>();
            foreach (var target in _connectorComponent.ConnectedTargets)
            {
                result.Add(GearConnect.FromConnectedInfo(target.Key, target.Value));
            }
            return result;
        }

        public RPM CurrentRpm
        {
            get
            {
                TryResolveRotation(out var rpm, out _);
                return rpm;
            }
        }

        public Torque CurrentTorque
        {
            get
            {
                if (!TryResolveRotation(out var rpm, out var isClockwise)) return new Torque(0);
                if (rpm.AsPrimitive() <= 0f) return new Torque(0);

                // generatorは自身の発電トルク、消費側は現在RPMでの要求トルクを現在トルクとみなす
                // A generator reports generated torque; a consumer reports required torque at the current RPM
                if (_owner is IGearGenerator generator) return generator.GenerateTorque;
                return _owner.GetRequiredTorque(rpm, isClockwise);
            }
        }

        public bool IsCurrentClockwise
        {
            get
            {
                TryResolveRotation(out _, out var isClockwise);
                return isClockwise;
            }
        }

        // 所属networkを引き、符号付き原点RPM比から実RPMと絶対回転方向を導出する
        // Look up the owning network and derive actual RPM and absolute direction from the signed origin RPM ratio
        private bool TryResolveRotation(out RPM rpm, out bool isClockwise)
        {
            rpm = new RPM(0);
            isClockwise = true;
            if (!ServerContext.GetService<IGearNetworkDatastore>().TryGetGearNetwork(_owner.BlockInstanceId, out var network)) return false;
            return network.TryResolveRotation(_owner.BlockInstanceId, out rpm, out isClockwise);
        }
    }
}
