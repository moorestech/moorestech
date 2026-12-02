using System;
using System.Collections.Generic;
using System.Linq;
using Mooresmaster.Model.ItemsModule;

namespace Core.Master
{
    // 積荷表の交換レート。unitCount個が着くごとに単位あたりの成果を1回ぶん出す。発射台・拠点・読込時検証・表示が同じ計算を使う
    // The payload table's exchange rate: each unitCount arriving items yield the per-unit outputs once; launch sites, load-time validation and the display share it
    public static class OrbitalPayloadRate
    {
        public static OrbitalPayloadMasterElement FindPayloadOrNull(Guid payloadItemGuid)
        {
            return MasterHolder.ItemMaster.Items.OrbitalPayloads.FirstOrDefault(payload => payload.PayloadItemGuid == payloadItemGuid);
        }

        // 打ち上げ口の積荷は読込時検証で表に載ることが保証されるので、引けなければマスタの矛盾として止める
        // Launch-site payloads are guaranteed by load-time validation to be in the table, so a miss stops as a master contradiction
        public static OrbitalPayloadMasterElement GetPayload(Guid payloadItemGuid)
        {
            var payload = FindPayloadOrNull(payloadItemGuid);
            if (payload == null) throw new InvalidOperationException($"積荷表に無い積荷です payload={payloadItemGuid}");
            return payload;
        }

        public static bool IsWholeUnits(OrbitalPayloadMasterElement payload, int payloadCount)
        {
            return 0 < payloadCount && payloadCount % payload.UnitCount == 0;
        }

        // 運ぶ個数ぶんの成果（単位数×単位あたりの成果）。個数が単位の正の倍数であることは呼び出し側が確かめる
        // Outputs for the carried count (units × per-unit outputs); callers ensure the count is a positive multiple of the unit
        public static IReadOnlyList<(ItemId ItemId, long Count)> ScaledOutputs(OrbitalPayloadMasterElement payload, int payloadCount)
        {
            var units = payloadCount / payload.UnitCount;
            return payload.ArrivalOutputs.Select(output => (MasterHolder.ItemMaster.GetItemId(output.ItemGuid), (long)output.Count * units)).ToList();
        }
    }
}
