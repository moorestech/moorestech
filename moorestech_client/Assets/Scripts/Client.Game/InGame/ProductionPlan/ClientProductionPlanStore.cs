using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Client.Game.InGame.ProductionPlan.Model;
using Cysharp.Threading.Tasks;
using Server.Event.EventReceive.ProductionPlan;
using UniRx;
using UnityEngine;
using VContainer;

namespace Client.Game.InGame.ProductionPlan
{
    /// <summary>
    /// ワールドの計画一覧のクライアント側の写し。サーバーの一覧取得と放送だけが書き換える
    /// Client-side copy of the world's plan list; only the server's list fetch and broadcasts rewrite it
    /// </summary>
    public sealed class ClientProductionPlanStore
    {
        private readonly ReactiveProperty<IReadOnlyList<ProductionPlanSnapshot>> _plans = new(Array.Empty<ProductionPlanSnapshot>());

        private enum ListState { NotFetched, Incomplete, Complete }
        private ListState _state;
        private int _revision;
        public bool HasCompleteList => _state == ListState.Complete;

        public IReadOnlyReactiveProperty<IReadOnlyList<ProductionPlanSnapshot>> Plans => _plans;

        public void Apply(IReadOnlyList<ProductionPlanMessagePack> plans)
        {
            // 壊れた一覧で直前の計画を消さない
            // Preserve the previous plans when a malformed list arrives
            _revision++;
            if (plans == null)
            {
                _state = ListState.Incomplete;
                _plans.SetValueAndForceNotify(_plans.Value);
                Debug.LogWarning("[ClientProductionPlanStore] received a production plan broadcast without a list; keeping the previous list");
                return;
            }
            var converted = ProductionPlanSnapshotConverter.FromWire(plans);
            if (converted.Count != plans.Count || global::Game.ProductionPlan.ProductionPlanValidator.MaxPlans < plans.Count ||
                new HashSet<Guid>(System.Linq.Enumerable.Select(converted, plan => plan.PlanGuid)).Count != plans.Count)
            {
                _state = ListState.Incomplete;
                _plans.SetValueAndForceNotify(_plans.Value);
                Debug.LogWarning("[ClientProductionPlanStore] incomplete production plan list; keeping the last complete list");
                return;
            }
            _state = ListState.Complete;
            _plans.Value = converted;
        }

        private readonly ProductionPlanEditQueue _edits = new();
        private readonly IProductionPlanListSource _source;
        private readonly TimeSpan _confirmationTimeout;

        // DI はネットワーク用の生成経路を使う
        // DI uses the constructor wired to the live network.
        [Inject]
        public ClientProductionPlanStore() : this(new VanillaProductionPlanListSource(), Client.Network.API.PacketExchangeManager.ResponseTimeout)
        {
        }

        internal ClientProductionPlanStore(IProductionPlanListSource source, TimeSpan confirmationTimeout)
        {
            _source = source;
            _confirmationTimeout = confirmationTimeout;
        }

        public UniTask<IDisposable> EnterEdit(Guid planGuid) => _edits.Enter(planGuid);

        public async UniTask<ProductionPlanEditOutcome> Create(IProductionPlanEditSender sender, ProductionPlanSnapshot plan)
        {
            using var observation = new ProductionPlanEditObservation(this, plan.PlanGuid, plan);
            return await Confirm(await sender.Create(plan, CancellationToken.None), observation);
        }

        public async UniTask<ProductionPlanEditOutcome> Update(IProductionPlanEditSender sender, ProductionPlanSnapshot plan)
        {
            using var observation = new ProductionPlanEditObservation(this, plan.PlanGuid, plan);
            return await Confirm(await sender.Update(plan, CancellationToken.None), observation);
        }

        public async UniTask<ProductionPlanEditOutcome> Delete(IProductionPlanEditSender sender, Guid planGuid)
        {
            using var observation = new ProductionPlanEditObservation(this, planGuid, null);
            return await Confirm(await sender.Delete(planGuid, CancellationToken.None), observation);
        }

        private async UniTask<ProductionPlanEditOutcome> Confirm(ProductionPlanEditOutcome outcome, ProductionPlanEditObservation observation)
        {
            // 送信後は元画面を閉じても反映を確認する。次の操作が古い計画を使わないようにする
            // Finish confirmation even after the originating screen closes so the next edit cannot use stale state
            if (outcome == ProductionPlanEditOutcome.NotFound) _state = ListState.Incomplete;
            if (outcome != ProductionPlanEditOutcome.Success && outcome != ProductionPlanEditOutcome.RequestFailed) return outcome;

            if (outcome == ProductionPlanEditOutcome.Success) await observation.Wait(_confirmationTimeout);
            if (observation.WasRemoved) return ProductionPlanEditOutcome.NotFound;
            if (observation.WasApplied && HasCompleteList && (outcome == ProductionPlanEditOutcome.Success || observation.MatchesCurrent)) return ProductionPlanEditOutcome.Success;

            // 期限後は取得で確かめる。失敗時は古い一覧を編集に使わせない
            // Reconcile after the deadline. A failed fetch keeps the old list unavailable for edits.
            _state = ListState.Incomplete;
            if (!await Fetch(CancellationToken.None)) return ProductionPlanEditOutcome.RequestFailed;
            if (observation.WasRemoved) return ProductionPlanEditOutcome.NotFound;
            return observation.MatchesCurrent ? ProductionPlanEditOutcome.Success : ProductionPlanEditOutcome.RequestFailed;
        }

        public bool TryGetPlan(Guid planGuid, out ProductionPlanSnapshot plan)
        {
            plan = Plans.Value.FirstOrDefault(value => value.PlanGuid == planGuid);
            return plan != null;
        }

        public UniTask<bool> EnsureComplete(CancellationToken ct) =>
            HasCompleteList ? UniTask.FromResult(true) : Fetch(ct);

        private async UniTask<bool> Fetch(CancellationToken ct)
        {
            var revision = _revision;
            var plans = await _source.GetAll(ct);
            ct.ThrowIfCancellationRequested();
            // 取得中に受けた全量放送を古い応答で上書きしない
            // A newer broadcast takes precedence over an in-flight response
            if (revision != _revision) return _state == ListState.Complete;
            if (plans == null)
            {
                Debug.LogError("[ClientProductionPlanStore] could not fetch production plans; retry on planner entry");
                return false;
            }
            Apply(plans);
            return _state == ListState.Complete;
        }
    }
}
