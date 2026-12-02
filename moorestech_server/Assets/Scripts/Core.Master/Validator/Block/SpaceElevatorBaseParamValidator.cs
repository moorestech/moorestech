using System;
using System.Collections.Generic;
using System.Linq;
using Core.Master.OrbitalPayload;
using Core.Master.Validator.OrbitalPayload;
using Mooresmaster.Model.BlocksModule;

namespace Core.Master.Validator.Block
{
    // 拠点の参照・数値・軌道到着容量をマスタ読込時に検証する
    // Validate base references, scalars and orbital output capacity during master loading
    internal static class SpaceElevatorBaseParamValidator
    {
        internal static string Validate(Blocks blocks)
        {
            var logs = "";
            var cableItemGuids = new HashSet<Guid>();
            var cableCosts = new HashSet<(int first, int multiplier)>();
            var launchPadPayloadGuids = blocks.Data
                .Where(block => block.BlockParam is RocketLaunchPadBlockParam)
                .SelectMany(block => ((RocketLaunchPadBlockParam)block.BlockParam).LaunchPayloads)
                .Select(payload => payload.PayloadItemGuid)
                .ToHashSet();
            foreach (var block in blocks.Data)
            {
                if (block.BlockParam is not SpaceElevatorBaseBlockParam param) continue;
                cableItemGuids.Add(param.CableItemGuid);
                cableCosts.Add((param.FirstElevatorCableCount, param.CableCountMultiplierPerConnectedElevator));
                // ケーブルは昇降機に積まずロケットが運ぶので、表に載り、どれかの発射台が運ぶことを確かめる（発射台が無いマスタは対象外）
                // Cables ride rockets, not the climber, so they must be in the table and carried by some launch pad (masters without pads are exempt)
                if (OrbitalPayloadRate.GetPayloadOrNull(param.CableItemGuid) == null) logs += $"[BlockMaster] Name:{block.Name} item {param.CableItemGuid} is missing from orbitalPayloads\n";
                if (0 < launchPadPayloadGuids.Count && !launchPadPayloadGuids.Contains(param.CableItemGuid)) logs += $"[BlockMaster] Name:{block.Name} cableItemGuid {param.CableItemGuid} is not in any RocketLaunchPad launchPayloads\n";
                logs += ValidateBase(block.Name, param);
            }

            // プールはワールドに1つなので、全拠点が同じケーブルを数える
            // The pool is world-wide, so every base must count the same cable item
            if (1 < cableItemGuids.Count) logs += $"[BlockMaster] SpaceElevatorBase blocks must share one cableItemGuid. found:{string.Join(",", cableItemGuids)}\n";
            // 次の1基の本数は全拠点の接続数で決まるので、全拠点が同じ1基目の本数と倍率を持つ
            // The next base's cost depends on the world-wide connected count, so every base shares the first count and multiplier
            if (1 < cableCosts.Count) logs += $"[BlockMaster] SpaceElevatorBase blocks must share firstElevatorCableCount and cableCountMultiplierPerConnectedElevator. found:{string.Join(",", cableCosts)}\n";
            return logs;

            #region Internal

            string ValidateBase(string name, SpaceElevatorBaseBlockParam param)
            {
                var logs = "";
                if (MasterHolder.ItemMaster.GetItemIdOrNull(param.CableItemGuid) == null) logs += $"[BlockMaster] Name:{name} has invalid cableItemGuid:{param.CableItemGuid}\n";
                if (param.CarriedPayloads.Length == 0) logs += $"[BlockMaster] Name:{name} carriedPayloads must not be empty\n";

                // 重複すると拠点生成時の辞書化で例外になるためここで弾く
                // Duplicates would throw when the base builds its dictionary, so reject them here
                var seenCarried = new HashSet<Guid>();
                foreach (var carried in param.CarriedPayloads)
                {
                    var payloadGuid = carried.PayloadItemGuid;
                    if (!seenCarried.Add(payloadGuid)) logs += $"[BlockMaster] Name:{name} has duplicate carried payload:{payloadGuid}\n";
                    logs += OrbitalTripPayloadValidator.Validate(name, payloadGuid, carried.CountPerClimb, param.OutputSlotCount);

                    // ケーブルを昇降機で運べるとロケット無しでプールが増える
                    // Carrying cables on the climber would grow the pool without rockets
                    if (payloadGuid == param.CableItemGuid) logs += $"[BlockMaster] Name:{name} must not carry its own cable item:{payloadGuid}\n";
                }

                // 数値は正で有限。昇降時間は1秒以上（tick換算で0にならない）
                // Numbers must be positive and finite; the climb lasts at least one second so it never rounds to zero ticks
                if (param.FirstElevatorCableCount < 1) logs += $"[BlockMaster] Name:{name} firstElevatorCableCount must be >= 1. value:{param.FirstElevatorCableCount}\n";
                if (param.CableCountMultiplierPerConnectedElevator < 1) logs += $"[BlockMaster] Name:{name} cableCountMultiplierPerConnectedElevator must be >= 1. value:{param.CableCountMultiplierPerConnectedElevator}\n";
                if (!(1f <= param.ClimbSeconds) || float.IsInfinity(param.ClimbSeconds)) logs += $"[BlockMaster] Name:{name} climbSeconds must be finite and >= 1. value:{param.ClimbSeconds}\n";
                if (!(0f < param.RequiredPower) || float.IsInfinity(param.RequiredPower)) logs += $"[BlockMaster] Name:{name} requiredPower must be finite and > 0. value:{param.RequiredPower}\n";
                if (param.OutputSlotCount < 1) logs += $"[BlockMaster] Name:{name} outputSlotCount must be >= 1. value:{param.OutputSlotCount}\n";
                return logs;
            }

            #endregion
        }
    }
}
