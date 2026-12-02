using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 生産計画画面の VM（計画の一覧・選んだ計画の計算済みの文脈・タブ）
    /// Planner screen VM (plan list, the selected plan's calculated context, tab)
    /// </summary>
    public sealed class ProductionPlannerViewModel
    {
        internal static readonly ProductionPlannerViewModel Unavailable = new(Array.Empty<PlanListEntry>(), UnavailablePlanState.Instance, ProductionPlannerTab.Graph);

        public IReadOnlyList<PlanListEntry> Plans { get; }
        public PlannerPlanState Plan { get; }
        public ProductionPlannerTab Tab { get; }

        public ProductionPlannerViewModel(IReadOnlyList<PlanListEntry> plans, PlannerPlanState plan, ProductionPlannerTab tab)
        {
            Plans = plans;
            Plan = plan;
            Tab = tab;
        }
    }

    public sealed class PlanListEntry
    {
        public Guid PlanGuid { get; }
        public string Name { get; }
        public bool IsSelected { get; }

        public PlanListEntry(Guid planGuid, string name, bool isSelected)
        {
            PlanGuid = planGuid;
            Name = name;
            IsSelected = isSelected;
        }
    }

    public abstract class PlannerPlanState
    {
    }

    public sealed class UnavailablePlanState : PlannerPlanState
    {
        public static readonly UnavailablePlanState Instance = new();
        private UnavailablePlanState() { }
    }

    public sealed class NoPlanState : PlannerPlanState
    {
        public static readonly NoPlanState Instance = new();
        private NoPlanState() { }
    }

    /// <summary>
    /// 選んだ計画1件の計算済みの文脈。各タブと右の列はここから自分の行を組む
    /// Calculated context of the selected plan; each tab and the side column build their rows from it
    /// </summary>
    public sealed class PlanContext : PlannerPlanState
    {
        private readonly bool _hasSelectedProcess;
        private readonly MaterialKey _selectedProcess;

        public ProductionPlanSnapshot Plan { get; }
        public ProductionPlanResult Result { get; }
        public ProductionCatalog Catalog { get; }
        public bool ShowPower { get; }

        public PlanContext(ProductionPlanSnapshot plan, ProductionPlanResult result, ProductionCatalog catalog, bool hasSelectedProcess, MaterialKey selectedProcess, bool showPower)
        {
            Plan = plan;
            Result = result;
            Catalog = catalog;
            _hasSelectedProcess = hasSelectedProcess;
            _selectedProcess = selectedProcess;
            ShowPower = showPower;
        }

        internal bool TryGetSelectedProcess(out MaterialKey material)
        {
            material = _selectedProcess;
            return _hasSelectedProcess;
        }
    }
}
