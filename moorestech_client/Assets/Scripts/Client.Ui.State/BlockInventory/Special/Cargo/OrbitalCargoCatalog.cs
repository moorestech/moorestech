using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.Items;
using Core.Master;
using Core.Master.OrbitalPayload;
using Game.Block.Interface.Component;

namespace Client.Ui.State.BlockInventory.Special.Cargo
{
    /// <summary>
    /// 積荷と1回の個数から、レートで成果を掛けた選択肢を組む
    /// Builds choices from payloads and per-trip counts, scaling outcomes by rate
    /// </summary>
    public static class OrbitalCargoCatalog
    {
        public static IReadOnlyList<OrbitalCargoChoice> ForCarried(IReadOnlyList<OrbitalPayloadTripCount> carriedPayloads)
        {
            var choices = new List<OrbitalCargoChoice>(carriedPayloads.Count);
            foreach (var carried in carriedPayloads) choices.Add(ForTrip(carried.PayloadItemId, carried.CountPerTrip));
            return choices;
        }

        // 実個数の便の選択肢（旧セーブの短い便用）
        // Choice for a flight of the actual count (short legacy flights)
        public static OrbitalCargoChoice ForTrip(ItemId payloadItemId, int count)
        {
            // 運ぶ種類は読込時検証で積荷表に載ることが保証されるので、GetPayload が引けなければマスタの矛盾として止まる
            // Load-time validation guarantees carried kinds are in the table, so a GetPayload miss stops as a master contradiction
            var entry = OrbitalPayloadRate.GetPayload(MasterHolder.ItemMaster.GetItemGuid(payloadItemId));
            var outputs = OrbitalPayloadRate.ScaledOutputs(entry, count).Select(output => new ItemAmount(output.ItemId, (int)output.Count)).ToList();
            return new OrbitalCargoChoice(payloadItemId, count, outputs, SpaceElevatorCableItems.Contains(payloadItemId));
        }
    }
}
