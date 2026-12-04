using System.Collections.Generic;
using Client.Game.InGame.BlockSystem.PlaceSystem.Common.PreviewController;
using Client.Game.InGame.BlockSystem.PlaceSystem.Feedback;
using Client.Game.InGame.BlockSystem.PlaceSystem.Ground;
using Mooresmaster.Model.BlocksModule;
using Server.Protocol.PacketResponse;
using UnityEngine;

namespace Client.Game.InGame.BlockSystem.PlaceSystem.Common
{
    /// <summary>
    ///     通常設置プレビューと理由集約（ADR 0081）
    ///     Bundles normal placement previews with terrain sinks and cursor reasons (ADR 0081)
    /// </summary>
    public static class NormalPlacementPreviewStep
    {
        private static readonly Unity.Profiling.ProfilerMarker SetPreviewMarker = new("Place.Preview.SetPreview");
        private static readonly Unity.Profiling.ProfilerMarker TerrainSinkMarker = new("Place.Preview.TerrainSink");
        private static readonly Unity.Profiling.ProfilerMarker ReasonMarker = new("Place.Preview.Reasons");

        public static int Apply(IPlacementPreviewBlockGameObjectController previewController, List<PlaceInfo> placeInfos, IReadOnlyList<PlacementBlockCause> cellCauses, Vector3Int cursorCell, BlockMasterElement holdingBlockMaster, PlacementFeedback feedback)
        {
            using (SetPreviewMarker.Auto()) previewController.SetPreview(placeInfos, holdingBlockMaster);
            List<bool> terrainSinks;
            using (TerrainSinkMarker.Auto()) terrainSinks = PlacementTerrainSinkQuery.DetectSunkCells(placeInfos);
            using (ReasonMarker.Auto()) return PlacementCellReasonReporter.ApplyTerrainSinksAndReport(placeInfos, cellCauses, cursorCell, terrainSinks, feedback);
        }
    }
}
