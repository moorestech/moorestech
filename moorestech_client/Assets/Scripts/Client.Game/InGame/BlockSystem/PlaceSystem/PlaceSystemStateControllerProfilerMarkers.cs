using System;
using System.Collections.Generic;
using Unity.Profiling;

namespace Client.Game.InGame.BlockSystem.PlaceSystem
{
    // 設置系の選択・切り替え・更新・案内表示をProfilerで見分けるためのマーカー
    // Markers that split place-system selection, switching, update and feedback display into Profiler rows
    public static class PlaceSystemStateControllerProfilerMarkers
    {
        public static readonly ProfilerMarker SelectSystem = new("PlaceSystem.Select");
        public static readonly ProfilerMarker SwitchSystem = new("PlaceSystem.Switch");
        public static readonly ProfilerMarker PresentFeedback = new("PlaceSystem.PresentFeedback");

        private static readonly Dictionary<Type, ProfilerMarker> SystemMarkers = new();

        // 設置系の型ごとに1本のマーカーを使い回す
        // Reuse one marker per place-system type
        public static ProfilerMarker ForSystem(IPlaceSystem placeSystem)
        {
            var type = placeSystem.GetType();
            if (SystemMarkers.TryGetValue(type, out var marker)) return marker;

            marker = new ProfilerMarker($"PlaceSystem.Update.{type.Name}");
            SystemMarkers.Add(type, marker);
            return marker;
        }
    }
}
