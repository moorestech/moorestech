using System;
using System.Collections.Generic;
using System.Threading;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.Toast;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 生産計画画面の操作。計画の変更は送ってサーバーのエコーで反映する（楽観更新しない）
    /// Planner screen operations; plan changes are sent and reflected by the server echo (no optimistic update)
    /// </summary>
    public sealed class ProductionPlannerCommands : IProductionPlannerCommands
    {
        public const string EditCommandName = "productionPlanner.edit";

        private readonly ClientProductionPlanStore _store;
        private readonly ProductionPlannerSession _session;
        private readonly IProductionPlanEditSender _sender;
        private readonly ProductionPlannerPlanListCommands _planList;
        private readonly IProductionCatalogLookup _catalog;
        private readonly IUiCommandResultToaster _toaster;

        public ProductionPlannerCommands(ClientProductionPlanStore store, ProductionPlannerSession session, IProductionPlanEditSender sender, ProductionPlannerPlanListCommands planList, IProductionCatalogLookup catalog, IUiCommandResultToaster toaster)
        {
            _store = store;
            _session = session;
            _sender = sender;
            _planList = planList;
            _catalog = catalog;
            _toaster = toaster;
        }

        public void SelectPlan(Guid planGuid) => _session.SelectPlan(planGuid);
        public void CreatePlan() => _planList.Create().Forget();
        public void RenameSelectedPlan() => _planList.Rename().Forget();
        public void DeleteSelectedPlan() => _planList.Delete().Forget();
        public void SelectTab(ProductionPlannerTab tab) => _session.SelectTab(tab);
        public void SetShowPower(bool showPower) => _session.SetShowPower(showPower);
        public void SelectProcess(MaterialKey material)
        {
            if (TryGetSelected(out _)) _session.SelectProcess(material);
        }

        public async Cysharp.Threading.Tasks.UniTask<bool> TrySetTargetPerMinute(Guid planGuid, Guid itemGuid, double perMinute)
        {
            // 0 以下・非数は送らない（入力途中の値）。理由はログへ
            // Do not send non-positive or NaN values (mid-typing); the reason is logged
            if (!ProductionPlanEditGuard.IsValidTargetRate(perMinute))
            {
                Debug.LogWarning($"[{EditCommandName}] perMinute {perMinute} for {itemGuid} is out of range; not sent");
                return false;
            }
            if (!TryGetSelected(out var plan) || plan.PlanGuid != planGuid)
            {
                Debug.LogWarning($"[{EditCommandName}] target rate edit belongs to an inactive plan {planGuid}");
                return false;
            }
            var outcome = await _sender.Update(ProductionPlanEditing.SetTargetPerMinute(plan, itemGuid, perMinute), CancellationToken.None);
            if (outcome == ProductionPlanEditOutcome.Success) return true;
            ProductionPlanEditReporter.Report(_toaster, EditCommandName, outcome);
            return false;
        }

        public void RemoveTarget(Guid itemGuid)
        {
            if (TryGetSelected(out var plan)) Send(ProductionPlanEditing.RemoveTarget(plan, itemGuid)).Forget();
        }

        // 画面の中の品目一覧から目標を足す（裁定「画面の中で品目を選ぶ」）。目標にできない品目・上限は理由つきで弾く
        // Add a target from the in-screen item list (ruling "pick items inside the screen"); ineligible items and the limit are refused with a reason
        public void AddTarget(Guid itemGuid)
        {
            if (!TryGetSelected(out var plan)) return;
            if (!ProductionPlanEditing.TryAddTarget(_catalog.GetCurrent(), plan, itemGuid, out var edited, out var reason))
            {
                Debug.LogWarning($"[{EditCommandName}] target {itemGuid} refused before sending: {reason}");
                _toaster.Report(EditCommandName, UiCommandRejected.Of(reason));
                return;
            }
            if (edited != plan) Send(edited).Forget();
        }

        public void ChooseCandidate(MaterialKey material, ResolvedProcess candidate, IReadOnlyList<Guid> fittedModules)
        {
            // 候補を選ぶと手動で固定し、終点は作る側へ戻す
            // Picking a candidate pins it manually and switches the endpoint back to producing
            PlanMachineChoice machine = candidate switch
            {
                RecipeProcess recipe => new ManualRecipeChoice(recipe.Recipe.RecipeGuid),
                SourceProcess source => new ManualSourceChoice(source.Source.Machine.BlockGuid),
                _ => AutoMachineChoice.Instance,
            };
            // モジュールは替えた先の機械の枠に収めた列（枠の少ない機械へ替えたら切り詰める。裁定「5件とも直す」の③）
            // Modules are the list fitted to the new machine (trimmed when switching to fewer slots; ruling item 3)
            if (TryGetSelected(out var plan)) Send(ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, machine, fittedModules, ProcessEndpoint.Produce))).Forget();
        }

        public void ChooseAuto(MaterialKey material, IReadOnlyList<Guid> fittedModules)
        {
            if (TryGetSelected(out var plan)) Send(ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, AutoMachineChoice.Instance, fittedModules, ProcessEndpoint.Produce))).Forget();
        }

        public void SetEndpoint(MaterialKey material, ProcessEndpoint endpoint)
        {
            if (!TryGetSelected(out var plan)) return;
            var current = plan.GetProcessSetting(material);
            Send(ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, current.Machine, current.ModuleItemGuids, endpoint))).Forget();
        }

        public void SetModules(MaterialKey material, Guid[] moduleItemGuids)
        {
            if (!TryGetSelected(out var plan)) return;
            var current = plan.GetProcessSetting(material);
            Send(ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, current.Machine, moduleItemGuids, current.Endpoint))).Forget();
        }

        public void SetBelt(PlanBeltChoice belt)
        {
            if (TryGetSelected(out var plan)) Send(ProductionPlanEditing.SetBelt(plan, belt)).Forget();
        }

        public void MoveNode(MaterialKey material, Vector2 treePosition)
        {
            if (TryGetSelected(out var plan)) Send(ProductionPlanEditing.SetNodePosition(plan, material, treePosition)).Forget();
        }

        private bool TryGetSelected(out ProductionPlanSnapshot plan)
        {
            // 表示と同じ導出で引く（選択が消えていたら先頭。見えている計画を編集する）
            // Same derivation as the view (first plan when the selection is gone), so the visible plan is the one edited
            if (ProductionPlannerSelection.TryResolve(_store.Plans.Value, _session, out plan)) return true;
            // 計画が無いと編集の部品は出ないので、ここへ来るのは描画とのずれ
            // Editing parts are hidden without a plan, so reaching here means drift from the rendering
            Debug.LogWarning($"[{EditCommandName}] no plan to edit; edit ignored");
            return false;
        }

        private async UniTaskVoid Send(ProductionPlanSnapshot edited)
        {
            // 成功のトーストは出さない（反映はエコーで見える）。失敗だけ出す
            // No toast on success (the echo shows the change); only failures toast
            var outcome = await _sender.Update(edited, CancellationToken.None);
            if (outcome != ProductionPlanEditOutcome.Success) ProductionPlanEditReporter.Report(_toaster, EditCommandName, outcome);
        }
    }
}
