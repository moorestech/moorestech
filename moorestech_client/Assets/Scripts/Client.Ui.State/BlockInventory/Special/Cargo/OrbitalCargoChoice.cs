using System.Collections.Generic;
using Client.Ui.State.Items;
using Core.Master;

namespace Client.Ui.State.BlockInventory.Special.Cargo
{
    /// <summary>
    /// 1種類の積荷の1回ぶん（1便または1昇降）。サーバーは出力とケーブルプールを別々に処理するので成果は両方を持てる
    /// One trip of one cargo kind (a flight or a climb); the server applies outputs and cable pool independently, so both may be set
    /// </summary>
    public sealed class OrbitalCargoChoice
    {
        public ItemId PayloadItemId { get; }
        public int CountPerTrip { get; }
        public IReadOnlyList<ItemAmount> ArrivalOutputs { get; }
        // プールへ加算（出力とは独立）
        // Adds to the pool (independent of outputs)
        public bool AddsToCablePool { get; }

        public OrbitalCargoChoice(ItemId payloadItemId, int countPerTrip, IReadOnlyList<ItemAmount> arrivalOutputs, bool addsToCablePool)
        {
            PayloadItemId = payloadItemId;
            CountPerTrip = countPerTrip;
            ArrivalOutputs = arrivalOutputs;
            AddsToCablePool = addsToCablePool;
        }
    }
}
