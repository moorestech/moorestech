using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    /// <summary>
    /// ツリーの 1 行（使い先 1 つ分の素材と台数。L 字の線を引くための兄弟の有無）
    /// One tree row (a material for one consumer with its share of machines, plus sibling flags for L-lines)
    /// </summary>
    public sealed class PlanTreeRow
    {
        public int Depth { get; }
        public IReadOnlyList<bool> AncestorHasNext { get; }
        public bool HasNextSibling { get; }
        public MaterialKey Material { get; }
        public ProcessResult Process { get; }
        public double PerMinute { get; }
        public double MachineCount { get; }
        public bool IsCycle { get; }
        public bool IsByproductSource { get; }

        public PlanTreeRow(int depth, IReadOnlyList<bool> ancestorHasNext, bool hasNextSibling, MaterialKey material, ProcessResult process, double perMinute, double machineCount, bool isCycle, bool isByproductSource)
        {
            Depth = depth;
            AncestorHasNext = ancestorHasNext;
            HasNextSibling = hasNextSibling;
            Material = material;
            Process = process;
            PerMinute = perMinute;
            MachineCount = machineCount;
            IsCycle = isCycle;
            IsByproductSource = isByproductSource;
        }
    }
}
