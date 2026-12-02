using System;
using System.Threading;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.UI.UIState;
using Client.Localization;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.Routing;
using Client.Ui.State.Toast;
using Core.Master;
using Cysharp.Threading.Tasks;
using Mooresmaster.Localization.Generated;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 選んだ計画（無ければ新しい計画）の目標にアイテムを毎分10で足し、生産計画画面を開く
    /// Adds the item at 10/min to the selected plan (or a new one) and opens the planner
    /// </summary>
    public sealed class ProductionPlannerEntryCommands : IProductionPlannerEntryCommands
    {
        public const string CommandName = "productionPlanner.addTarget";

        private readonly ClientProductionPlanStore _store;
        private readonly ProductionPlannerSession _session;
        private readonly IProductionPlanEditSender _sender;
        private readonly IProductionCatalogLookup _catalog;
        private readonly IUiStateTransitionRequester _requester;
        private readonly IUiCommandResultToaster _toaster;

        private CancellationToken? _pendingLifetime;

        public ProductionPlannerEntryCommands(ClientProductionPlanStore store, ProductionPlannerSession session, IProductionPlanEditSender sender, IProductionCatalogLookup catalog, IUiStateTransitionRequester requester, IUiCommandResultToaster toaster)
        {
            _store = store;
            _session = session;
            _sender = sender;
            _catalog = catalog;
            _requester = requester;
            _toaster = toaster;
        }

        public void AddTargetAndOpen(ItemId itemId, System.Threading.CancellationToken lifetime)
        {
            var selection = _session.SelectionVersion;
            Run().Forget();

            #region Internal

            async UniTaskVoid Run()
            {
                // 選択中の計画へ足す。無ければ「計画 N」を作る。未解放・機械で作れない・目標の上限は画面内の一覧と同じ規則で弾く
                // Add to the selected plan, or create "Plan N"; locked, not machine-made and the target limit use the same rule as the in-screen list
                var (cancelled, complete) = await _store.EnsureComplete(lifetime).SuppressCancellationThrow();
                if (cancelled || lifetime.IsCancellationRequested || selection != _session.SelectionVersion) return; // silent-ok: 入口は閉じられた / 現在の選択を保つ
                if (!complete)
                {
                    ProductionPlanEditReporter.Report(_toaster, CommandName, ProductionPlanEditOutcome.RequestFailed);
                    return;
                }
                var isNew = _store.Plans.Value.Count == 0;
                var plan = SelectedOrNew();
                var itemGuid = MasterHolder.ItemMaster.GetItemGuid(itemId);
                if (!ProductionPlanEditing.TryAddTarget(_catalog.GetCurrent(), plan, itemGuid, out var edited, out var reason))
                {
                    Debug.LogWarning($"[{CommandName}] item {itemId} refused: {reason}; not added");
                    _toaster.Report(CommandName, UiCommandRejected.Of(reason));
                    return;
                }
                if (_pendingLifetime == lifetime)
                {
                    Debug.LogWarning($"[{CommandName}] entry edit already pending for this screen");
                    return;
                }
                if (edited == plan)
                {
                    Open(plan.PlanGuid);
                    return;
                }
                // 表示期間ごとに、応答と放送の双方が揃うまで再送を止める
                // Coalesce edits for this opening until both the response and the broadcast arrive
                _pendingLifetime = lifetime;
                using var target = _store.ObserveTarget(edited.PlanGuid, itemGuid);
                try
                {
                    var outcome = await (isNew ? _sender.Create(edited, CancellationToken.None) : _sender.Update(edited, CancellationToken.None));
                    if (lifetime.IsCancellationRequested || selection != _session.SelectionVersion) return; // silent-ok: 元の画面を離れた / 現在の選択を保つ
                    if (outcome != ProductionPlanEditOutcome.Success)
                    {
                        ProductionPlanEditReporter.Report(_toaster, CommandName, outcome);
                        return;
                    }
                    var confirmed = await target.Confirm(lifetime);
                    if (lifetime.IsCancellationRequested || selection != _session.SelectionVersion) return; // silent-ok: 元の画面を離れた / 現在の選択を保つ
                    if (confirmed) Open(edited.PlanGuid);
                    else ProductionPlanEditReporter.Report(_toaster, CommandName, ProductionPlanEditOutcome.RequestFailed);
                }
                finally
                {
                    if (_pendingLifetime == lifetime) _pendingLifetime = null;
                }
            }

            void Open(Guid planGuid)
            {
                if (_requester.RequestTransition(UIStateEnum.ProductionPlanner)) _session.SelectPlan(planGuid);
                else _toaster.Report(CommandName, UiCommandRejected.Of(UiCommandRejectReason.ProductionPlanRequestFailed));
            }

            Game.InGame.ProductionPlan.Model.ProductionPlanSnapshot SelectedOrNew()
            {
                // 選んでいる計画は画面と同じ導出（消えていたら先頭）。1 件も無いときだけ新しく作る
                // The selected plan uses the screen's derivation (first when gone); only with no plans is a new one made
                if (ProductionPlannerSelection.TryResolve(_store.Plans.Value, _session, out var selected)) return selected;
                var name = Localize.GetFormatted(LocalizationKeys.Ui.ProductionPlanner.DefaultPlanName, new[] { new LocalizationTextParam("number", "1") });
                return ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), name);
            }

            #endregion
        }
    }
}
