using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 生産計画画面の操作
    /// Production planner screen operations
    /// </summary>
    public interface IProductionPlannerCommands
    {
        // 計画の選択・新規・名前変更・削除
        // Plan selection, creation, rename and deletion
        void SelectPlan(Guid planGuid);
        void CreatePlan();
        void RenameSelectedPlan();
        void DeleteSelectedPlan();

        // 表示の切り替え（保存しない）
        // View switches (not saved)
        void SelectTab(ProductionPlannerTab tab);
        void SetShowPower(bool showPower);
        void SelectProcess(MaterialKey material);

        // 目標
        // Targets
        Cysharp.Threading.Tasks.UniTask<bool> TrySetTargetPerMinute(Guid planGuid, Guid itemGuid, double perMinute);
        void RemoveTarget(Guid itemGuid);
        void AddTarget(Guid itemGuid);

        // 工程・ベルト・箱の位置。機械を替える操作は、その機械の枠に収めたモジュールの列（FitModules の結果）を受ける
        // Process, belt and box positions; machine switches take the module list fitted to that machine (FitModules)
        void ChooseCandidate(MaterialKey material, ResolvedProcess candidate, IReadOnlyList<Guid> fittedModules);
        void ChooseAuto(MaterialKey material, IReadOnlyList<Guid> fittedModules);
        void SetEndpoint(MaterialKey material, ProcessEndpoint endpoint);
        void SetModules(MaterialKey material, Guid[] moduleItemGuids);
        void SetBelt(PlanBeltChoice belt);
        void MoveNode(MaterialKey material, Vector2 treePosition);
    }
}
