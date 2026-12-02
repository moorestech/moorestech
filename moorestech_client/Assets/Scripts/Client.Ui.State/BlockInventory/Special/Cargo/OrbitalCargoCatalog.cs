using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.Items;
using Core.Master;
using Game.Block.Interface.Component;

namespace Client.Ui.State.BlockInventory.Special.Cargo
{
    /// <summary>
    /// ブロックが運ぶ積荷と 1 回の個数から、積荷表のレートで成果を掛けて選択肢を組む
    /// Builds the choices from the payloads and per-trip counts a block carries, scaling outcomes by the payload table's rate
    /// </summary>
    public static class OrbitalCargoCatalog
    {
        public static IReadOnlyList<OrbitalCargoChoice> ForCarried(IReadOnlyList<OrbitalPayloadTripCount> carriedPayloads)
        {
            var choices = new List<OrbitalCargoChoice>(carriedPayloads.Count);
            foreach (var carried in carriedPayloads) choices.Add(Create(carried));
            return choices;

            #region Internal

            OrbitalCargoChoice Create(OrbitalPayloadTripCount carried)
            {
                // 運ぶ種類は読込時検証で積荷表に載ることが保証されるので、GetPayload が引けなければマスタの矛盾として止まる
                // Load-time validation guarantees carried kinds are in the table, so a GetPayload miss stops as a master contradiction
                var entry = OrbitalPayloadRate.GetPayload(MasterHolder.ItemMaster.GetItemGuid(carried.PayloadItemId));
                var outputs = OrbitalPayloadRate.ScaledOutputs(entry, carried.CountPerTrip).Select(output => new ItemAmount(output.ItemId, (int)output.Count)).ToList();
                return new OrbitalCargoChoice(carried.PayloadItemId, carried.CountPerTrip, outputs, SpaceElevatorCableItems.Contains(carried.PayloadItemId));
            }

            #endregion
        }
    }
}
