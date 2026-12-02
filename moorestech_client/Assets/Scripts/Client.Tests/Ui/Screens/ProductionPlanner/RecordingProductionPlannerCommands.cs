using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.TestDoubles;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Commands;
using UnityEngine;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 生産計画画面の操作を記録する偽
    /// Fake recording production planner operations
    /// </summary>
    internal sealed class RecordingProductionPlannerCommands : CommandRecorder<string>, IProductionPlannerCommands
    {
        public void SelectPlan(Guid planGuid) => Record($"selectPlan:{planGuid}");
        public void CreatePlan() => Record("createPlan");
        public void RenameSelectedPlan() => Record("renamePlan");
        public void DeleteSelectedPlan() => Record("deletePlan");
        public void SelectTab(ProductionPlannerTab tab) => Record($"selectTab:{tab}");
        public void SetShowPower(bool showPower) => Record($"setShowPower:{showPower}");
        public void SelectProcess(MaterialKey material) => Record($"selectProcess:{material.ToNodeKey()}");
        public Cysharp.Threading.Tasks.UniTask<bool> TrySetTargetPerMinute(Guid planGuid, Guid itemGuid, double perMinute)
        {
            if (!ProductionPlanEditGuard.IsValidTargetRate(perMinute)) return Cysharp.Threading.Tasks.UniTask.FromResult(false);
            Record($"setTarget:{itemGuid}:{perMinute}");
            return Cysharp.Threading.Tasks.UniTask.FromResult(true);
        }
        public void RemoveTarget(Guid itemGuid) => Record($"removeTarget:{itemGuid}");
        public void AddTarget(Guid itemGuid) => Record($"addTarget:{itemGuid}");
        public void ChooseCandidate(MaterialKey material, ResolvedProcess candidate, IReadOnlyList<Guid> fittedModules) => Record($"choose:{material.ToNodeKey()}:{candidate.GetType().Name}");
        public void ChooseAuto(MaterialKey material, IReadOnlyList<Guid> fittedModules) => Record($"chooseAuto:{material.ToNodeKey()}");
        public void SetEndpoint(MaterialKey material, ProcessEndpoint endpoint) => Record($"endpoint:{material.ToNodeKey()}:{endpoint}");
        public void SetModules(MaterialKey material, Guid[] moduleItemGuids) => Record($"modules:{material.ToNodeKey()}:{string.Join(",", moduleItemGuids)}");
        public void SetBelt(PlanBeltChoice belt) => Record($"belt:{belt.GetType().Name}");
        public void MoveNode(MaterialKey material, Vector2 treePosition) => Record($"move:{material.ToNodeKey()}:{treePosition}");
    }
}
