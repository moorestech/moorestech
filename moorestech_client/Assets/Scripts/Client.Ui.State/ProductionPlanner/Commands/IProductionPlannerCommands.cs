using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    public interface IProductionPlannerCommands
    {
        void SelectPlan(Guid planGuid);
        void CreatePlan();
        void RenameSelectedPlan();
        void DeleteSelectedPlan();

        // 表示の切り替え（保存しない）
        // View switches (not saved)
        void SelectTab(ProductionPlannerTab tab);
        void SetShowPower(bool showPower);
        void SelectProcess(MaterialKey material);

        Cysharp.Threading.Tasks.UniTask<bool> TrySetTargetPerMinute(Guid planGuid, Guid itemGuid, double perMinute);
        void RemoveTarget(Guid itemGuid);
        void AddTarget(Guid itemGuid);

        // 工程・ベルト・箱の位置。機械を替える操作は、その機械の枠に収めたモジュールの列（FitModules の結果）を受ける
        // Process, belt and box positions; machine switches take the module list fitted to that machine (FitModules)
        void ChooseCandidate(MaterialKey material, ResolvedProcess candidate, IReadOnlyList<Guid> fittedModules);
        void ChooseAuto(MaterialKey material, IReadOnlyList<Guid> fittedModules);
        void SetEndpoint(MaterialKey material, ProcessEndpoint endpoint);
        void CycleModule(MaterialKey material, int index);
        void SetBelt(PlanBeltChoice belt);
        void MoveNode(MaterialKey material, Vector2 treePosition);
    }
}
