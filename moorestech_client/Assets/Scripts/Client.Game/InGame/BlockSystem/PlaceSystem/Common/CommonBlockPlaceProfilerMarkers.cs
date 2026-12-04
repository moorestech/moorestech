using Unity.Profiling;

namespace Client.Game.InGame.BlockSystem.PlaceSystem.Common
{
    // 設置モードの毎フレーム処理の内訳をProfilerで見分けるためのマーカー
    // Markers that split the build mode's per-frame work into named rows in the Profiler
    internal static class CommonBlockPlaceProfilerMarkers
    {
        internal static readonly ProfilerMarker RayHit = new("Place.RayHit");
        internal static readonly ProfilerMarker CalculateRun = new("Place.CalculateRun");
        internal static readonly ProfilerMarker FollowGround = new("Place.FollowGround");
        internal static readonly ProfilerMarker EvaluateExisting = new("Place.EvaluateExisting");
        internal static readonly ProfilerMarker PreviewApply = new("Place.PreviewApply");
        internal static readonly ProfilerMarker FeedbackPipeline = new("Place.FeedbackPipeline");
    }
}
