using System;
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
        void SelectProcess(ProcessKey processKey);

        Cysharp.Threading.Tasks.UniTask<bool> TrySetTargetPerMinute(Guid planGuid, Guid itemGuid, double perMinute);
        void RemoveTarget(Guid itemGuid);
        void AddTarget(Guid itemGuid);

        // 工程・ベルト・箱の位置。装着列は機械を変更する時点で決める
        // Process, belt and box positions. Fit modules when applying the machine change.
        void ChooseStandardCandidate(MaterialKey material, ResolvedProcess candidate);
        void ChooseStandardAuto(MaterialKey material);
        void SetStandardEndpoint(MaterialKey material, ProcessEndpoint endpoint);
        void CycleModule(ProcessKey processKey, int index);
        void SetBelt(PlanBeltChoice belt);
        void MoveNode(ProcessKey processKey, Vector2 treePosition);
    }
}
