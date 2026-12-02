using System;
using Core.Master.OrbitalPayload;

namespace Core.Master.Validator.OrbitalPayload
{
    // 打ち上げ口の1回の個数を、レートと枠に照らし読込時に検証
    // Validates a launch site per-trip count against rate and slots at load
    internal static class OrbitalTripPayloadValidator
    {
        internal static string Validate(string blockName, Guid payloadItemGuid, int countPerTrip, int outputSlotCount)
        {
            // 表に無い・単位の倍数でない個数は、到着時に成果を決められない
            // A payload missing from the table or a non-multiple count cannot yield outputs on arrival
            var payload = OrbitalPayloadRate.GetPayloadOrNull(payloadItemGuid);
            if (payload == null) return $"[BlockMaster] Name:{blockName} payload {payloadItemGuid} is missing from orbitalPayloads\n";
            if (!OrbitalPayloadRate.IsWholeUnits(payload, countPerTrip)) return $"[BlockMaster] Name:{blockName} payload {payloadItemGuid} count {countPerTrip} must be a positive multiple of unitCount {payload.UnitCount}\n";

            // 積荷は1枠で受けるので、1回ぶんがレベル1のスタックを超えると永遠に揃わない
            // The payload is held in one slot, so a trip above the level-1 stack could never be loaded
            var logs = "";
            var firstLevelStack = MasterHolder.ItemMaster.GetStackLevelTable(MasterHolder.ItemMaster.GetItemMaster(payloadItemGuid).StackLevelTableGuid).StackCounts[0];
            if (firstLevelStack < countPerTrip) logs += $"[BlockMaster] Name:{blockName} payload {payloadItemGuid} count {countPerTrip} exceeds level-1 stack {firstLevelStack}\n";

            // 1回ぶんの成果の個数が int を超えると到着時に例外になるので読込時に止める
            // A trip's output count above int range would throw on arrival, so stop it at load
            var scaledOutputs = OrbitalPayloadRate.ScaledOutputs(payload, countPerTrip);
            foreach (var output in scaledOutputs)
            {
                if (int.MaxValue < output.Count) return logs + $"[BlockMaster] Name:{blockName} payload {payloadItemGuid} output {output.ItemId} count {output.Count} exceeds int range\n";
            }

            // 空の出口に1回ぶんの成果が入りきらないと、その口は永遠に出口待ちのままになる
            // If one trip's outputs cannot fit empty outlets, the site would wait for output space forever
            var neededSlots = MasterHolder.ItemMaster.CountRequiredSlotsAtLevelOne(scaledOutputs);
            if (outputSlotCount < neededSlots) logs += $"[BlockMaster] Name:{blockName} outputSlotCount {outputSlotCount} cannot hold one trip of payload {payloadItemGuid} ({neededSlots} stacks at level-1 stack)\n";
            return logs;
        }
    }
}
