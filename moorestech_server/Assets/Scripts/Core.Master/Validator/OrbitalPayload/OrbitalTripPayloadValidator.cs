using System;
using Core.Master.Validator.Item;

namespace Core.Master.Validator.OrbitalPayload
{
    // 打ち上げ口（発射台・拠点）が1回に運ぶ積荷の個数を、積荷表のレートと自分の枠に照らして読込時に確かめる
    // Validates at load a launch site's per-trip payload count against the table's rate and the site's own slots
    internal static class OrbitalTripPayloadValidator
    {
        internal static string Validate(string blockName, Guid payloadItemGuid, int countPerTrip, int outputSlotCount)
        {
            // 表に無い・単位の倍数でない個数は、到着時に成果を決められない
            // A payload missing from the table or a non-multiple count cannot yield outputs on arrival
            var payload = OrbitalPayloadRate.FindPayloadOrNull(payloadItemGuid);
            if (payload == null) return $"[BlockMaster] Name:{blockName} payload {payloadItemGuid} is missing from orbitalPayloads\n";
            if (!OrbitalPayloadRate.IsWholeUnits(payload, countPerTrip)) return $"[BlockMaster] Name:{blockName} payload {payloadItemGuid} count {countPerTrip} must be a positive multiple of unitCount {payload.UnitCount}\n";

            // 積荷は1枠で受けるので、1回ぶんがレベル1のスタックを超えると永遠に揃わない
            // The payload is held in one slot, so a trip above the level-1 stack could never be loaded
            var logs = "";
            var firstLevelStack = ItemStackLevelTableValidator.GetInitialStackLimit(MasterHolder.ItemMaster.Items, payloadItemGuid);
            if (firstLevelStack != null && firstLevelStack < countPerTrip) logs += $"[BlockMaster] Name:{blockName} payload {payloadItemGuid} count {countPerTrip} exceeds level-1 stack {firstLevelStack}\n";

            // 空の出口に1回ぶんの成果が入りきらないと、その口は永遠に出口待ちのままになる
            // If one trip's outputs cannot fit empty outlets, the site would wait for output space forever
            var neededSlots = MasterHolder.ItemMaster.CountRequiredSlotsAtLevelOne(OrbitalPayloadRate.ScaledOutputs(payload, countPerTrip));
            if (outputSlotCount < neededSlots) logs += $"[BlockMaster] Name:{blockName} outputSlotCount {outputSlotCount} cannot hold one trip of payload {payloadItemGuid} ({neededSlots} stacks at level-1 stack)\n";
            return logs;
        }
    }
}
