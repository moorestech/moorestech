using System;
using System.Collections.Generic;
using System.Linq;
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
            foreach (var block in blocks.Data)
            {
                if (block.BlockParam is not SpaceElevatorBaseBlockParam param) continue;
                cableItemGuids.Add(param.CableItemGuid);
                // ケーブルは昇降機に積まずロケットが運ぶので、表に載ることだけを確かめる
                // Cables ride rockets, not the climber, so only their presence in the table is checked
                if (OrbitalPayloadRate.FindPayloadOrNull(param.CableItemGuid) == null) logs += $"[BlockMaster] Name:{block.Name} item {param.CableItemGuid} is missing from orbitalPayloads\n";
                logs += ValidateBase(block.Name, param);
            }

            // プールはワールドに1つなので、全拠点が同じケーブルを数える
            // The pool is world-wide, so every base must count the same cable item
            if (1 < cableItemGuids.Count) logs += $"[BlockMaster] SpaceElevatorBase blocks must share one cableItemGuid. found:{string.Join(",", cableItemGuids)}\n";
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
                if (param.CablesPerElevator < 1) logs += $"[BlockMaster] Name:{name} cablesPerElevator must be >= 1. value:{param.CablesPerElevator}\n";
                if (!(1f <= param.ClimbSeconds) || float.IsInfinity(param.ClimbSeconds)) logs += $"[BlockMaster] Name:{name} climbSeconds must be finite and >= 1. value:{param.ClimbSeconds}\n";
                if (!(0f < param.RequiredPower) || float.IsInfinity(param.RequiredPower)) logs += $"[BlockMaster] Name:{name} requiredPower must be finite and > 0. value:{param.RequiredPower}\n";
                if (param.OutputSlotCount < 1) logs += $"[BlockMaster] Name:{name} outputSlotCount must be >= 1. value:{param.OutputSlotCount}\n";
                return logs;
            }

            #endregion
        }
    }
}
