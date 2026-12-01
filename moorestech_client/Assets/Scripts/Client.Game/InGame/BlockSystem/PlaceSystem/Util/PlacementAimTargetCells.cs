using Client.Game.InGame.Block.Index;

namespace Client.Game.InGame.BlockSystem.PlaceSystem.Util
{
    /// <summary>
    /// 照準が走査する占有セルの索引。ブロック置き場が起動時に登録する（ADR 0100）
    /// Occupied-cell index the aim traverses, registered by the block store on startup (ADR 0100)
    /// </summary>
    public static class PlacementAimTargetCells
    {
        // 未登録なら null（物理レイのみ）
        // Null when unregistered (physics ray only)
        public static BlockOccupiedCellIndex Current { get; private set; }

        public static void Enable(BlockOccupiedCellIndex cells)
        {
            Current = cells;
        }

        public static void Disable()
        {
            Current = null;
        }
    }
}
