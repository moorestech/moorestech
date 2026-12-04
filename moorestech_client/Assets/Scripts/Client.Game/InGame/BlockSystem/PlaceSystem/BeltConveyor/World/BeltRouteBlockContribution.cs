using System.Collections.Generic;
using Client.Game.InGame.BlockSystem.PlaceSystem.BeltConveyor.Route;
using UnityEngine;

namespace Client.Game.InGame.BlockSystem.PlaceSystem.BeltConveyor.World
{
    /// <summary>
    ///     ブロック1個が世界へ書いたもの（占有セル・入出力の面ビット・坂の真上）。撤去時に同じ分だけ下ろすために覚える
    ///     What one block wrote into the world (occupied cells, port face bits, slope heads), kept so a removal lowers exactly the same
    /// </summary>
    public sealed class BeltRouteBlockContribution : IBeltRouteEdgeSink
    {
        public readonly List<Vector3Int> Cells = new();
        public readonly List<(Vector3Int Cell, int Bit)> OutputBits = new();
        public readonly List<(Vector3Int Cell, int Bit)> InputBits = new();
        public readonly List<Vector3Int> SlopeHeads = new();

        public void AddOutputEdge(BeltRouteEdge edge) => BeltRouteFaceBits.CollectRaised(edge, OutputBits);
        public void AddInputEdge(BeltRouteEdge edge) => BeltRouteFaceBits.CollectRaised(edge, InputBits);
        public void MarkSlopeHead(Vector3Int cell) => SlopeHeads.Add(cell);
    }
}
