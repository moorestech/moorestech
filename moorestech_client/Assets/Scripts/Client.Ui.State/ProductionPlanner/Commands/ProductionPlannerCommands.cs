using System;
using System.Collections.Generic;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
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
            plan = await _planList.Latest(EditCommandName, planGuid, _session.ScreenLifetime);
            if (plan == null) return false; // silent-ok: Latest が失敗を通知済み / トーストを表示
            var outcome = await _sender.Update(ProductionPlanEditing.SetTargetPerMinute(plan, itemGuid, perMinute), CancellationToken.None);
            if (outcome == ProductionPlanEditOutcome.Success) return true;
            ProductionPlanEditReporter.Report(_toaster, EditCommandName, outcome);
            return false;
        }

        public void RemoveTarget(Guid itemGuid) => RemoveTargetAsync(itemGuid).Forget();
        private async UniTaskVoid RemoveTargetAsync(Guid itemGuid)
        {
            var plan = await LatestSelected();
            if (plan != null) Send(ProductionPlanEditing.RemoveTarget(plan, itemGuid)).Forget();
        }

        // 画面の中の品目一覧から目標を足す（裁定「画面の中で品目を選ぶ」）。目標にできない品目・上限は理由つきで弾く
        // Add a target from the in-screen item list (ruling "pick items inside the screen"); ineligible items and the limit are refused with a reason
        public void AddTarget(Guid itemGuid) => AddTargetAsync(itemGuid).Forget();
        private async UniTaskVoid AddTargetAsync(Guid itemGuid)
        {
            var plan = await LatestSelected();
            if (plan == null) return; // silent-ok: 取得失敗は通知済み / 画面で理由が見える
            if (!ProductionPlanEditing.TryAddTarget(_catalog.GetCurrent(), plan, itemGuid, out var edited, out var reason))
            {
                Debug.LogWarning($"[{EditCommandName}] target {itemGuid} refused before sending: {reason}");
                _toaster.Report(EditCommandName, UiCommandRejected.Of(reason));
                return;
            }
            if (edited != plan) Send(edited).Forget();
        }

        public void ChooseCandidate(MaterialKey material, ResolvedProcess candidate, IReadOnlyList<Guid> fittedModules) => ChooseMachine(material, candidate, fittedModules).Forget();
        public void ChooseAuto(MaterialKey material, IReadOnlyList<Guid> fittedModules) => ChooseMachine(material, null, fittedModules).Forget();

        private async UniTask ChooseMachine(MaterialKey material, ResolvedProcess candidate, IReadOnlyList<Guid> fittedModules)
        {
            var refresh = !_store.HasCompleteList;
            var plan = await LatestSelected();
            if (plan == null) return; // silent-ok: 取得失敗は通知済み / トーストを表示
            if (refresh)
            {
                // 一覧を取り直した場合は新しい設備所有者の装着列を候補へ収める
                // Refit the latest owner's modules when a full refresh changed the plan
                var catalog = _catalog.GetCurrent();
                var result = ProductionPlanCalculator.Calculate(catalog, plan);
                if (!result.TryGetProcess(material, out var current))
                {
                    ProductionPlanEditReporter.Report(_toaster, EditCommandName, ProductionPlanEditOutcome.NotFound);
                    return;
                }
                var selected = candidate ?? ProcessResolver.ResolveAuto(catalog, material);
                var modules = plan.GetProcessSetting(current.EquipmentOwner).ModuleItemGuids;
                fittedModules = ProcessMachineMath.TryGetMachine(selected, out var machine)
                    ? ProcessMachineMath.FitModules(modules, Math.Min(machine.ModuleSlotCount, global::Game.ProductionPlan.ProductionPlanValidator.MaxModulesPerProcess), machine.AllowQualityModule, catalog)
                    : Array.Empty<Guid>();
            }
            PlanMachineChoice choice = candidate switch
            {
                RecipeProcess recipe => new ManualRecipeChoice(recipe.Recipe.RecipeGuid),
                SourceProcess source => new ManualSourceChoice(source.Source.Machine.BlockGuid),
                _ => AutoMachineChoice.Instance,
            };
            Send(ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, choice, fittedModules, ProcessEndpoint.Produce))).Forget();
        }

        public void SetEndpoint(MaterialKey material, ProcessEndpoint endpoint) => SetEndpointAsync(material, endpoint).Forget();
        private async UniTaskVoid SetEndpointAsync(MaterialKey material, ProcessEndpoint endpoint)
        {
            var plan = await LatestSelected();
            if (plan == null) return; // silent-ok: 取得失敗は通知済み / 画面で理由が見える
            var current = plan.GetProcessSetting(material);
            Send(ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, current.Machine, current.ModuleItemGuids, endpoint))).Forget();
        }

        public void CycleModule(MaterialKey material, int index) => CycleModuleAsync(material, index).Forget();
        private async UniTaskVoid CycleModuleAsync(MaterialKey material, int index)
        {
            var plan = await LatestSelected();
            if (plan == null) return; // silent-ok: 取得失敗は通知済み / トーストを表示
            var catalog = _catalog.GetCurrent();
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            if (!result.TryGetProcess(material, out var process) || !ProcessMachineMath.TryGetMachine(process.Process, out var machine) ||
                index < 0 || Math.Min(machine.ModuleSlotCount, global::Game.ProductionPlan.ProductionPlanValidator.MaxModulesPerProcess) <= index)
            {
                ProductionPlanEditReporter.Report(_toaster, EditCommandName, ProductionPlanEditOutcome.NotFound);
                return;
            }
            var owner = process.EquipmentOwner;
            var current = plan.GetProcessSetting(owner);
            var slots = Math.Min(machine.ModuleSlotCount, global::Game.ProductionPlan.ProductionPlanValidator.MaxModulesPerProcess);
            var modules = ModuleSlotCycle.Next(current.ModuleItemGuids, index, slots, machine.AllowQualityModule, catalog.Modules);
            Send(ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(owner, current.Machine, modules, current.Endpoint))).Forget();
        }

        public void SetBelt(PlanBeltChoice belt) => SetBeltAsync(belt).Forget();
        private async UniTaskVoid SetBeltAsync(PlanBeltChoice belt)
        {
            var plan = await LatestSelected();
            if (plan != null) Send(ProductionPlanEditing.SetBelt(plan, belt)).Forget();
        }

        public void MoveNode(MaterialKey material, Vector2 treePosition) => MoveNodeAsync(material, treePosition).Forget();
        private async UniTaskVoid MoveNodeAsync(MaterialKey material, Vector2 treePosition)
        {
            var plan = await LatestSelected();
            if (plan != null) Send(ProductionPlanEditing.SetNodePosition(plan, material, treePosition)).Forget();
        }

        private UniTask<ProductionPlanSnapshot> LatestSelected() =>
            TryGetSelected(out var selected)
                ? _planList.Latest(EditCommandName, selected.PlanGuid, _session.ScreenLifetime)
                : UniTask.FromResult<ProductionPlanSnapshot>(null);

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
