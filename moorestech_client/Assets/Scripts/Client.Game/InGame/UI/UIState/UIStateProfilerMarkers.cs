using System.Collections.Generic;
using Unity.Profiling;

namespace Client.Game.InGame.UI.UIState
{
    // 画面状態ごとの入場・退場・毎フレーム判定のコストをProfilerで見分けるためのマーカー
    // Markers that split each UI state's enter, exit and per-frame polling cost into named rows in the Profiler
    internal static class UIStateProfilerMarkers
    {
        private static readonly Dictionary<(UIStateEnum state, string phase), ProfilerMarker> Markers = new();

        internal static ProfilerMarker Get(UIStateEnum state, string phase)
        {
            if (Markers.TryGetValue((state, phase), out var marker)) return marker;
            marker = new ProfilerMarker($"UIState.{state}.{phase}");
            Markers.Add((state, phase), marker);
            return marker;
        }
    }
}
