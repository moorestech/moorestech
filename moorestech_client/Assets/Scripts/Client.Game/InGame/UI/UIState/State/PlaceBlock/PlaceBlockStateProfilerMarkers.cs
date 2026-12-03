using Unity.Profiling;

namespace Client.Game.InGame.UI.UIState.State.PlaceBlock
{
    // 設置モードの毎フレーム処理の内訳をProfilerで見分けるためのマーカー
    // Markers that split the placement mode's per-frame work into named Profiler rows
    public static class PlaceBlockStateProfilerMarkers
    {
        public static readonly ProfilerMarker HotbarTap = new("PlaceState.HotbarTap");
        public static readonly ProfilerMarker PickTarget = new("PlaceState.PickTarget");
        public static readonly ProfilerMarker PlaceSystem = new("PlaceState.PlaceSystem");
        public static readonly ProfilerMarker VeinRange = new("PlaceState.VeinRange");
        public static readonly ProfilerMarker Undo = new("PlaceState.Undo");
    }
}
