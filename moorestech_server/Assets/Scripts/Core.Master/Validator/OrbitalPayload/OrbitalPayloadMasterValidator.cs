using System;
using System.Collections.Generic;
using System.Linq;
using Mooresmaster.Model.ItemsModule;

namespace Core.Master.Validator.OrbitalPayload
{
    // 積荷表の行がアイテム定義と矛盾しないことを読込時に確かめる
    // Validates at load that orbital payload rows agree with the item definitions
    internal static class OrbitalPayloadMasterValidator
    {
        internal static string Validate(Items items)
        {
            var logs = "";
            var itemByGuid = items.Data.ToDictionary(item => item.ItemGuid);
            var seenPayloads = new HashSet<Guid>();
            foreach (var payload in items.OrbitalPayloads)
            {
                logs += ValidatePayloadItem(payload);
                foreach (var output in payload.ArrivalOutputs) logs += ValidateOutput(payload, output);
            }
            return logs;

            #region Internal

            string ValidatePayloadItem(OrbitalPayloadMasterElement payload)
            {
                // 積荷は実在し、表に1回だけ載り、交換の単位が正。1回に運ぶ個数とスロットへの収まりは打ち上げ口ごとの検証が見る
                // A payload must exist, appear once and have a positive unit; per-trip counts and slot fit are checked per launch site
                if (!itemByGuid.TryGetValue(payload.PayloadItemGuid, out var item)) return $"[ItemMaster.orbitalPayloads] unknown payloadItemGuid:{payload.PayloadItemGuid}\n";
                if (!seenPayloads.Add(payload.PayloadItemGuid)) return $"[ItemMaster.orbitalPayloads] duplicate payload:{item.Name}\n";
                return payload.UnitCount < 1 ? $"[ItemMaster.orbitalPayloads] {item.Name} unitCount must be >= 1 (was {payload.UnitCount})\n" : "";
            }

            string ValidateOutput(OrbitalPayloadMasterElement payload, OrbitalArrivalOutputElement output)
            {
                if (!itemByGuid.ContainsKey(output.ItemGuid)) return $"[ItemMaster.orbitalPayloads] payload:{payload.PayloadItemGuid} has unknown arrival output:{output.ItemGuid}\n";
                return output.Count < 1 ? $"[ItemMaster.orbitalPayloads] payload:{payload.PayloadItemGuid} arrival output count must be >= 1\n" : "";
            }

            #endregion
        }
    }
}
