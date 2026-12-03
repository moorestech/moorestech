using Unity.Profiling;

namespace Client.Game.InGame.Train.Unit
{
    // 列車シミュレータの毎フレーム処理の内訳をProfilerで見分けるためのマーカー
    // Markers that split the train simulator's per-frame work into named rows in the Profiler
    internal static class TrainUnitClientSimulatorProfilerMarkers
    {
        internal static readonly ProfilerMarker FlushEvents = new("TrainSimulator.FlushEvents");
        internal static readonly ProfilerMarker TrainVisuals = new("TrainSimulator.TrainVisuals");
        internal static readonly ProfilerMarker BeltItems = new("TrainSimulator.BeltItems");
        internal static readonly ProfilerMarker BeltMergeCellCovers = new("TrainSimulator.BeltMergeCellCovers");
        internal static readonly ProfilerMarker FluidPipeWaterLevels = new("TrainSimulator.FluidPipeWaterLevels");
    }
}
