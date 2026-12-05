using System;
using System.Collections.Generic;
using System.Linq;
using Mooresmaster.Model.ItemsModule;

namespace Core.Master.OrbitalPayload
{
    // 積荷表の交換レート。発射台・拠点・検証・表示が共用
    // Payload table exchange rate shared by pads, bases, validation and display
    public static class OrbitalPayloadRate
    {
        internal static OrbitalPayloadMasterElement GetPayloadOrNull(Guid payloadItemGuid)
        {
            return MasterHolder.ItemMaster.Items.OrbitalPayloads.FirstOrDefault(payload => payload.PayloadItemGuid == payloadItemGuid);
        }

        // 打ち上げ口の積荷は読込時検証で表に載ることが保証されるので、引けなければマスタの矛盾として止める
        // Launch-site payloads are guaranteed by load-time validation to be in the table, so a miss stops as a master contradiction
        public static OrbitalPayloadMasterElement GetPayload(Guid payloadItemGuid)
        {
            var payload = GetPayloadOrNull(payloadItemGuid);
            if (payload == null) throw new InvalidOperationException($"積荷表に無い積荷です payload={payloadItemGuid}");
            return payload;
        }

        public static bool IsWholeUnits(OrbitalPayloadMasterElement payload, int payloadCount)
        {
            return 0 < payloadCount && payloadCount % payload.UnitCount == 0;
        }

        // 運ぶ個数ぶんの成果。単位の倍数でなければ例外
        // Outputs for the carried count; throws unless a multiple of the unit
        public static IReadOnlyList<(ItemId ItemId, long Count)> ScaledOutputs(OrbitalPayloadMasterElement payload, int payloadCount)
        {
            if (!IsWholeUnits(payload, payloadCount))
                throw new ArgumentException($"積荷の個数が交換の単位の正の整数倍ではありません payload={payload.PayloadItemGuid} Count:{payloadCount} UnitCount:{payload.UnitCount}");
            var units = payloadCount / payload.UnitCount;
            return payload.ArrivalOutputs.Select(output => (MasterHolder.ItemMaster.GetItemId(output.ItemGuid), (long)output.Count * units)).ToList();
        }
    }
}
