using Client.Game.InGame.Block.Index;

namespace Client.Game.InGame.BlockSystem.PlaceSystem.Util
{
    /// <summary>
    /// 設置・削除モード中の照準走査索引（ADR 0100）
    /// Aim traversal index during placement or delete mode (ADR 0100)
    /// </summary>
    public static class PlacementAimTargetCells
    {
        // モード外は null（物理レイのみ）
        // Null outside the modes (physics ray only)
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
