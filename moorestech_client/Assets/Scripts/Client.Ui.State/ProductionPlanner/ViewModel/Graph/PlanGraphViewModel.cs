using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Graph
{
    public sealed class PlanGraphNodeViewModel
    {
        public MaterialKey Material { get; }
        public ProcessResult Result { get; }
        public double ReceivedByproductPerMinute { get; }
        public Vector2 TreePosition { get; }
        public IReadOnlyList<string> PreviousKeys { get; }
        public bool IsSelected { get; }
        public string Key => Material.ToNodeKey();

        public PlanGraphNodeViewModel(MaterialKey material, ProcessResult result, Vector2 treePosition, IReadOnlyList<string> previousKeys, bool isSelected, double receivedByproductPerMinute)
        {
            Material = material;
            Result = result;
            TreePosition = treePosition;
            PreviousKeys = previousKeys;
            IsSelected = isSelected;
            ReceivedByproductPerMinute = receivedByproductPerMinute;
        }
    }

    public sealed class PlanGraphEdgeViewModel
    {
        public string FromKey { get; }
        public string ToKey { get; }
        public double PerMinute { get; }
        public EdgeBeltLoad Belt { get; }

        public PlanGraphEdgeViewModel(string fromKey, string toKey, double perMinute, EdgeBeltLoad belt)
        {
            FromKey = fromKey;
            ToKey = toKey;
            PerMinute = perMinute;
            Belt = belt;
        }
    }

    public sealed class PlanGraphViewModel
    {
        public IReadOnlyList<PlanGraphNodeViewModel> Nodes { get; }
        public IReadOnlyList<PlanGraphEdgeViewModel> Edges { get; }
        public DemandSolveStatus Status { get; }

        public PlanGraphViewModel(IReadOnlyList<PlanGraphNodeViewModel> nodes, IReadOnlyList<PlanGraphEdgeViewModel> edges, DemandSolveStatus status)
        {
            Nodes = nodes;
            Edges = edges;
            Status = status;
        }
    }
}
