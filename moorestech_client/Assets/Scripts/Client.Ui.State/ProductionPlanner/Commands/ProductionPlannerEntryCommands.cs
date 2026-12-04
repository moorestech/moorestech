using System;
using System.Threading;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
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
    /// 品目指定時は選択中または新規の計画に毎分10を追加
    /// Add a target at 10 per minute to the selected or new plan when an item is specified.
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

        private Guid _unconfirmedCreateGuid;
        private Guid? _lastItem;
        private CancellationToken _lastLifetime;
        private ulong _lastOperation;
        private bool _hasPendingOperation;

        public ProductionPlannerEntryCommands(ClientProductionPlanStore store, ProductionPlannerSession session, IProductionPlanEditSender sender, IProductionCatalogLookup catalog, IUiStateTransitionRequester requester, IUiCommandResultToaster toaster)
        {
            _store = store;
            _session = session;
            _sender = sender;
            _catalog = catalog;
            _requester = requester;
            _toaster = toaster;
        }

        public void AddTargetAndOpen(ItemId itemId, CancellationToken lifetime)
        {
            var itemGuid = MasterHolder.ItemMaster.GetItemGuid(itemId);
            // 同じ入口の連打だけをまとめる。別品目は順に受け、最後の操作だけが遷移を行う
            // Coalesce repeated clicks on the same item. Queue distinct items and let only the last open the planner.
            if (!BeginEntry(itemGuid, lifetime)) return;
            Run().Forget();

            #region Internal

            async UniTaskVoid Run()
            {
                var operation = ++_lastOperation;
                var selection = _session.SelectionVersion;
                ProductionPlannerSelection.TryResolve(_store.Plans.Value, _session, out var original);
                try
                {
                    // 計画が未確定の入口も直列化する。作成を画面の寿命で取り消した扱いにしない
                    // Serialize entry actions even before a plan exists. Closing the UI does not undo a sent create.
                    using var entryTurn = await _store.EnterEdit(Guid.Empty);
                    var selected = original;
                    if (selected == null)
                    {
                        if (!StillAtOrigin() || !await EnsureList(lifetime) || !StillAtOrigin()) return; // silent-ok: 対象決定前の離脱か一覧取得失敗 / 現在の画面かトースト
                        selected = ResolveCurrent();
                    }
                    var planGuid = selected?.PlanGuid ?? PendingCreateGuid();
                    using var planTurn = await _store.EnterEdit(planGuid);
                    // 確定した既存計画の編集は、入口を閉じても最新の一覧で再確認して送る
                    // Revalidate a confirmed existing plan and send its edit even after leaving the entry screen.
                    if (selected == null && !StillAtOrigin()) return; // silent-ok: 新規作成前に入口を離れた / 現在の画面を保つ
                    if (!await EnsureList(selected == null ? lifetime : CancellationToken.None)) return; // silent-ok: 一覧取得失敗か新規作成前の離脱 / トーストか現在の画面
                    if (selected == null && !StillAtOrigin()) return; // silent-ok: 一覧取得中に入口を離れた / 現在の画面を保つ
                    var exists = _store.TryGetPlan(planGuid, out var plan);
                    if (!exists && selected != null)
                    {
                        ProductionPlanEditReporter.Report(_toaster, CommandName, ProductionPlanEditOutcome.NotFound);
                        return;
                    }

                    plan = exists ? plan : EmptyPlan(planGuid);
                    var canOpen = await TryAddTargetOrOpenFullPlan(plan, itemGuid, exists);
                    if (!StillAtOrigin() || !canOpen) return; // silent-ok: 失敗は通知済み・入口を離れた / トーストか現在の画面
                    if (operation == _lastOperation && RequestPlannerTransition()) _session.SelectPlan(planGuid);
                }
                finally
                {
                    if (operation == _lastOperation) _hasPendingOperation = false;
                }

                bool StillAtOrigin() => !lifetime.IsCancellationRequested && selection == _session.SelectionVersion;
            }

            #endregion
        }

        public void OpenPlanner(CancellationToken lifetime)
        {
            if (!BeginEntry(null, lifetime)) return;
            Run().Forget();

            #region Internal

            async UniTaskVoid Run()
            {
                var operation = ++_lastOperation;
                try
                {
                    // 追加を含む先行操作が終わるまで遷移しない。後続があれば最後の入口が遷移する
                    // Wait for earlier edits and let only the latest entry perform the transition.
                    using var turn = await _store.EnterEdit(Guid.Empty);
                    if (operation == _lastOperation && !lifetime.IsCancellationRequested && await EnsureList(lifetime) && operation == _lastOperation)
                        RequestPlannerTransition();
                }
                finally
                {
                    if (operation == _lastOperation) _hasPendingOperation = false;
                }
            }

            #endregion
        }

        private bool BeginEntry(Guid? item, CancellationToken lifetime)
        {
            if (_hasPendingOperation && _lastItem == item && _lastLifetime == lifetime)
            {
                Debug.Log($"[{CommandName}] entry already pending for {item}");
                return false;
            }
            _lastItem = item;
            _lastLifetime = lifetime;
            _hasPendingOperation = true;
            return true;
        }

        private Guid PendingCreateGuid()
        {
            if (_unconfirmedCreateGuid == Guid.Empty) _unconfirmedCreateGuid = Guid.NewGuid();
            return _unconfirmedCreateGuid;
        }

        private ProductionPlanSnapshot ResolveCurrent()
        {
            if (_unconfirmedCreateGuid != Guid.Empty && _store.TryGetPlan(_unconfirmedCreateGuid, out var pending)) return pending;
            return ProductionPlannerSelection.TryResolve(_store.Plans.Value, _session, out var selected) ? selected : null;
        }

        private async UniTask<bool> EnsureList(CancellationToken lifetime)
        {
            var (cancelled, complete) = await _store.EnsureComplete(lifetime).SuppressCancellationThrow();
            if (cancelled || lifetime.IsCancellationRequested) return false; // silent-ok: 元の入口を離れた / 現在の画面を保つ
            return complete || ProductionPlanEditReporter.Report(_toaster, CommandName, ProductionPlanEditOutcome.RequestFailed);
        }

        private async UniTask<bool> TryAddTargetOrOpenFullPlan(ProductionPlanSnapshot plan, Guid itemGuid, bool exists)
        {
            if (!ProductionPlanEditing.TryAddTarget(_catalog.GetCurrent(), plan, itemGuid, out var edited, out var reason))
            {
                Debug.LogWarning($"[{CommandName}] item {itemGuid} refused: {reason}; not added");
                _toaster.Report(CommandName, UiCommandRejected.Of(reason));
                return exists && reason == UiCommandRejectReason.ProductionPlanTargetsFull;
            }
            if (exists && plan.PlanGuid == _unconfirmedCreateGuid) _unconfirmedCreateGuid = Guid.Empty;
            if (edited == plan) return true;

            var outcome = exists ? await _store.Update(_sender, edited) : await _store.Create(_sender, edited);
            // 受理の有無が不明なら、次も同じ GUID を使う。違う入口を開いても二重に作らない
            // Reuse the same GUID when acceptance is unknown, including when the entry UI is opened again.
            if (!exists && outcome != ProductionPlanEditOutcome.RequestFailed) _unconfirmedCreateGuid = Guid.Empty;
            return ProductionPlanEditReporter.Report(_toaster, CommandName, outcome);
        }

        private static ProductionPlanSnapshot EmptyPlan(Guid planGuid)
        {
            var name = Localize.GetFormatted(LocalizationKeys.Ui.ProductionPlanner.DefaultPlanName, new[] { new LocalizationTextParam("number", "1") });
            return ProductionPlanEditing.CreateEmpty(planGuid, name);
        }

        // 閲覧と目標追加で遷移拒否のトーストを共有
        // Share the transition refusal toast between viewing and adding a target.
        private bool RequestPlannerTransition()
        {
            if (_requester.RequestTransition(UIStateEnum.ProductionPlanner)) return true;
            _toaster.Report(CommandName, UiCommandRejected.Of(UiCommandRejectReason.ProductionPlanRequestFailed));
            return false;
        }
    }
}
