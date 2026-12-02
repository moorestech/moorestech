using System;
using System.Threading;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Game.InGame.ProductionPlan;
using Client.Localization;
using Client.Ui.State.Commands;
using Client.Ui.State.Modal;
using Client.Ui.State.Modal.Logic;
using Client.Ui.State.Toast;
using Cysharp.Threading.Tasks;
using Mooresmaster.Localization.Generated;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 計画の作成・改名・削除／名前入力と削除確認はモーダル
    /// Create, rename, or delete plans / Use modals for names and deletion confirmation
    /// </summary>
    public sealed class ProductionPlannerPlanListCommands
    {
        public const string CreateCommandName = "productionPlanner.createPlan";
        public const string RenameCommandName = "productionPlanner.renamePlan";
        public const string DeleteCommandName = "productionPlanner.deletePlan";

        private readonly ClientProductionPlanStore _store;
        private readonly ProductionPlannerSession _session;
        private readonly IProductionPlanEditSender _sender;
        private readonly ModalRequestService _modal;
        private readonly IUiCommandResultToaster _toaster;

        public ProductionPlannerPlanListCommands(ClientProductionPlanStore store, ProductionPlannerSession session, IProductionPlanEditSender sender, ModalRequestService modal, IUiCommandResultToaster toaster)
        {
            _store = store;
            _session = session;
            _sender = sender;
            _modal = modal;
            _toaster = toaster;
        }

        internal async UniTaskVoid Create()
        {
            // 計画の数の上限は名前を聞く前に弾く。名前を聞いて空の計画を作り、作った計画を選ぶ
            // Refuse the plan-count limit before asking; then ask for a name, create an empty plan and select it
            var lifetime = _session.ScreenLifetime;
            var selection = _session.SelectionVersion;
            if (!await EnsureList(CreateCommandName, lifetime)) return;
            if (!ProductionPlanEditGuard.TryAcceptNewPlan(_store.Plans.Value.Count, out var countReason))
            {
                Reject(CreateCommandName, countReason);
                return;
            }
            if (!TryReadName(CreateCommandName, await AskName(Localize.Get(LocalizationKeys.Ui.ProductionPlanner.NewPlanTitle), string.Empty), out var name)) return;
            if (!await EnsureList(CreateCommandName, lifetime)) return;
            if (!ProductionPlanEditGuard.TryAcceptNewPlan(_store.Plans.Value.Count, out countReason))
            {
                Reject(CreateCommandName, countReason);
                return;
            }
            var plan = ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), name);
            using var turn = await _store.EnterEdit(plan.PlanGuid);
            var outcome = await _store.Create(_sender, plan);
            if (lifetime.IsCancellationRequested || selection != _session.SelectionVersion) return; // silent-ok: 操作元の選択を離れた / 利用者の選択を保つ
            if (ProductionPlanEditReporter.Report(_toaster, CreateCommandName, outcome)) _session.SelectPlan(plan.PlanGuid);
        }

        internal async UniTaskVoid Rename()
        {
            var lifetime = _session.ScreenLifetime;
            if (!TrySelected(out var plan)) return;
            if (!TryReadName(RenameCommandName, await AskName(Localize.Get(LocalizationKeys.Ui.ProductionPlanner.RenamePlanTitle), plan.Name), out var name)) return;
            using var turn = await _store.EnterEdit(plan.PlanGuid);
            plan = await Latest(RenameCommandName, plan.PlanGuid, lifetime);
            if (plan == null) return; // silent-ok: 取得失敗は Latest が通知済み / 入力元にトーストを表示
            ProductionPlanEditReporter.Report(_toaster, RenameCommandName, await _store.Update(_sender, ProductionPlanEditing.Rename(plan, name)));
        }

        internal async UniTaskVoid Delete()
        {
            var lifetime = _session.ScreenLifetime;
            if (!TrySelected(out var plan)) return;
            using var request = _modal.RequestModal(Localize.Get(LocalizationKeys.Ui.ProductionPlanner.DeletePlanTitle), plan.Name, Localize.Get(LocalizationKeys.Ui.ProductionPlanner.DeletePlanConfirm), ModalVariant.Confirm, _session.ScreenLifetime);
            var (result, _) = await request.Response;
            // silent-ok: 確認で取り消した / 利用者自身の操作なので知らせる相手はいない
            if (result != ModalResult.Confirm) return;
            using var turn = await _store.EnterEdit(plan.PlanGuid);
            plan = await Latest(DeleteCommandName, plan.PlanGuid, lifetime);
            if (plan == null) return; // silent-ok: 取得失敗は Latest が通知済み / 入力元にトーストを表示
            ProductionPlanEditReporter.Report(_toaster, DeleteCommandName, await _store.Delete(_sender, plan.PlanGuid));
        }

        private async UniTask<bool> EnsureList(string command, CancellationToken lifetime)
        {
            if (lifetime.IsCancellationRequested) return false; // silent-ok: 操作元の画面を閉じた / 送信を取り消す
            var (cancelled, complete) = await _store.EnsureComplete(lifetime).SuppressCancellationThrow();
            if (cancelled || lifetime.IsCancellationRequested) return false; // silent-ok: 操作元の画面を閉じた / 送信を取り消す
            if (!complete) Reject(command, UiCommandRejectReason.ProductionPlanRequestFailed);
            return complete;
        }

        internal async UniTask<ProductionPlanSnapshot> Latest(string command, Guid planGuid, CancellationToken lifetime)
        {
            // 再取得で対象が消えたときに別の計画へ操作を移さない
            // Preserve the operation's identity if a refresh removes the target plan
            if (!await EnsureList(command, lifetime)) return null; // silent-ok: 一覧取得の失敗は通知済み / 画面で理由が見える
            var plan = _store.Plans.Value.FirstOrDefault(value => value.PlanGuid == planGuid);
            if (plan == null) Reject(command, UiCommandRejectReason.ProductionPlanNotFound);
            return plan;
        }

        private async UniTask<(ModalResult result, string text)> AskName(string title, string current)
        {
            using var request = _modal.RequestInputModal(title, current, Localize.Get(LocalizationKeys.Ui.ProductionPlanner.NameConfirm), _session.ScreenLifetime);
            return await request.Response;
        }

        private bool TryReadName(string commandName, (ModalResult result, string text) response, out string name)
        {
            // 空白だけの名前はモーダルの確定ボタンが押せない形と同じ規則で弾く（取り消しと同じで知らせない）
            // Whitespace-only names are refused by the same rule the modal's confirm button uses (like a cancel, nothing to report)
            name = response.text?.Trim();
            // silent-ok: 取り消し・空の名前は利用者自身の操作 / モーダルが閉じたのが見えている
            if (response.result != ModalResult.Confirm || !ModalLogic.HasConfirmableText(response.text)) return false;

            // 長すぎる名前はサーバーへ送る前に理由つきで弾く（サーバーの検証と同じ上限）
            // Refuse over-long names with a reason before sending (the same limit as the server validation)
            if (ProductionPlanEditGuard.TryAcceptName(name, out var reason)) return true;
            Reject(commandName, reason);
            return false;
        }

        private void Reject(string commandName, UiCommandRejectReason reason)
        {
            UnityEngine.Debug.LogWarning($"[{commandName}] refused before sending: {reason}");
            _toaster.Report(commandName, UiCommandRejected.Of(reason));
        }

        private bool TrySelected(out Game.InGame.ProductionPlan.Model.ProductionPlanSnapshot plan)
        {
            // 選んでいる計画は表示と同じ導出（ProductionPlannerSelection）で引く
            // Resolve the selected plan with the same derivation as the view (ProductionPlannerSelection)
            if (ProductionPlannerSelection.TryResolve(_store.Plans.Value, _session, out plan)) return true;
            // 計画が無い状態ではボタンが出ないので、ここへ来るのは描画とのずれ
            // Buttons are hidden without a plan, so reaching here means drift from the rendering
            UnityEngine.Debug.LogWarning("[productionPlanner] no plan for the plan-list command; ignored");
            return false;
        }
    }
}
