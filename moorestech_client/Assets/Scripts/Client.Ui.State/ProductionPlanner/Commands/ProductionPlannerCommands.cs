using System;
using System.Linq;
using System.Threading;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.Toast;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 生産計画画面の操作。計画の書き換えは前の編集を確認した最新状態へ適用する
    /// Planner screen operations apply to the latest state after preceding edits are confirmed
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

        public async UniTask<bool> TrySetTargetPerMinute(Guid planGuid, Guid itemGuid, double perMinute)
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
            return await Edit(new SetTargetRateEdit(itemGuid, perMinute));
        }

        public void RemoveTarget(Guid itemGuid) => Edit(new RemoveTargetEdit(itemGuid)).Forget();
        public void AddTarget(Guid itemGuid) => Edit(new AddTargetEdit(itemGuid)).Forget();
        public void ChooseCandidate(MaterialKey material, ResolvedProcess candidate) => Edit(new ChooseMachineEdit(material, candidate, false)).Forget();
        public void ChooseAuto(MaterialKey material) => Edit(new ChooseMachineEdit(material, null, true)).Forget();
        public void SetEndpoint(MaterialKey material, ProcessEndpoint endpoint) => Edit(new SetEndpointEdit(material, endpoint)).Forget();
        public void CycleModule(MaterialKey material, int index) => Edit(new CycleModuleEdit(material, index)).Forget();
        public void SetBelt(PlanBeltChoice belt) => Edit(new SetBeltEdit(belt)).Forget();
        public void MoveNode(MaterialKey material, Vector2 treePosition) => Edit(new MoveNodeEdit(material, treePosition)).Forget();

        private async UniTask<bool> Edit(PlanEdit edit)
        {
            if (!TryGetSelected(out var selected)) return false; // silent-ok: 選択が無い理由は TryGetSelected で記録 / 開発者ログ
            var lifetime = _session.ScreenLifetime;
            using var turn = await _store.EnterEdit(selected.PlanGuid);
            var plan = await _planList.Latest(EditCommandName, selected.PlanGuid, lifetime);
            if (plan == null) return false; // silent-ok: Latest が失敗を通知済み / トーストを表示
            var edited = edit.Apply(plan, _catalog, out var reason);
            if (edited == null)
            {
                Debug.LogWarning($"[{EditCommandName}] {edit.GetType().Name} rejected for plan {plan.PlanGuid}: {reason}");
                _toaster.Report(EditCommandName, UiCommandRejected.Of(reason));
                return false;
            }

            if (ReferenceEquals(plan, edited)) return true;
            var outcome = await _store.Update(_sender, edited);
            return outcome == ProductionPlanEditOutcome.Success || ProductionPlanEditReporter.Report(_toaster, EditCommandName, outcome);
        }

        private bool TryGetSelected(out ProductionPlanSnapshot plan)
        {
            // 表示と同じ導出で引く（選択が消えていたら先頭）
            // Resolve the plan with the same selection rule as the view
            if (ProductionPlannerSelection.TryResolve(_store.Plans.Value, _session, out plan)) return true;
            Debug.LogWarning($"[{EditCommandName}] no plan to edit; edit ignored");
            return false;
        }
    }
}
