using System;
using Core.Master;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 本数を数えるベルト1種。1マスに1個なので beltSpeedPerSecond×60 が毎分の運搬量（BeltConstants.ItemWidth＝1マス）
    /// One belt kind for counting; one item per cell, so beltSpeedPerSecond×60 is items per minute (BeltConstants.ItemWidth = one cell)
    /// </summary>
    public sealed class ProductionBelt
    {
        public Guid BlockGuid { get; }
        public BlockId BlockId { get; }
        public int SortPriority { get; }
        public double ItemsPerMinute { get; }

        public ProductionBelt(Guid blockGuid, BlockId blockId, int sortPriority, double itemsPerMinute)
        {
            BlockGuid = blockGuid;
            BlockId = blockId;
            SortPriority = sortPriority;
            ItemsPerMinute = itemsPerMinute;
        }
    }
}
