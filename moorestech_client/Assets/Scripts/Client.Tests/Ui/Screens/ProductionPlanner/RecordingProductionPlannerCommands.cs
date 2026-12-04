using System;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.TestDoubles;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Commands;
using UnityEngine;
using Cysharp.Threading.Tasks;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    internal sealed class RecordingProductionPlannerCommands : CommandRecorder<string>, IProductionPlannerCommands
    {
        public void SelectPlan(Guid planGuid) => Record($"selectPlan:{planGuid}");
        public void CreatePlan() => Record("createPlan");
        public void RenameSelectedPlan() => Record("renamePlan");
        public void DeleteSelectedPlan() => Record("deletePlan");
        public void SelectTab(ProductionPlannerTab tab) => Record($"selectTab:{tab}");
        public void SetShowPower(bool showPower) => Record($"setShowPower:{showPower}");
        public void SelectProcess(ProcessKey processKey) => Record($"selectProcess:{processKey.ToNodeKey()}");
        private UniTaskCompletionSource<bool> _targetResponse;

        public UniTaskCompletionSource<bool> HoldTargetResponse()
        {
            _targetResponse = new UniTaskCompletionSource<bool>();
            return _targetResponse;
        }

        public UniTask<bool> TrySetTargetPerMinute(Guid planGuid, Guid itemGuid, double perMinute)
        {
            if (!ProductionPlanEditGuard.IsValidTargetRate(perMinute)) return UniTask.FromResult(false);
            Record($"setTarget:{itemGuid}:{perMinute}");
            return _targetResponse?.Task ?? UniTask.FromResult(true);
        }
        public void RemoveTarget(Guid itemGuid) => Record($"removeTarget:{itemGuid}");
        public void AddTarget(Guid itemGuid) => Record($"addTarget:{itemGuid}");
        public void ChooseStandardCandidate(MaterialKey material, ResolvedProcess candidate) => Record($"choose:{material.ToNodeKey()}:{candidate.GetType().Name}");
        public void ChooseStandardAuto(MaterialKey material) => Record($"chooseAuto:{material.ToNodeKey()}");
        public void SetStandardEndpoint(MaterialKey material, ProcessEndpoint endpoint) => Record($"endpoint:{material.ToNodeKey()}:{endpoint}");
        public void CycleModule(ProcessKey processKey, int index) => Record($"modules:{processKey.ToNodeKey()}:{index}");
        public void SetBelt(PlanBeltChoice belt) => Record($"belt:{belt.GetType().Name}");
        public void MoveNode(ProcessKey processKey, Vector2 treePosition) => Record($"move:{processKey.ToNodeKey()}:{treePosition}");
    }
}
