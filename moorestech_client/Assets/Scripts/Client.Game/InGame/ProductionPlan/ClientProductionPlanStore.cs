using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Client.Game.InGame.Context;
using Client.Game.InGame.ProductionPlan.Model;
using Cysharp.Threading.Tasks;
using Server.Event.EventReceive.ProductionPlan;
using UniRx;
using UnityEngine;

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

        public TargetObservation ObserveTarget(Guid planGuid, Guid itemGuid) => new(this, planGuid, itemGuid);

        public sealed class TargetObservation : IDisposable
        {
            private readonly ClientProductionPlanStore _store;
            private readonly Guid _planGuid;
            private readonly Guid _itemGuid;
            private readonly UniTaskCompletionSource _appeared = new();
            private readonly IDisposable _subscription;
            private bool _seen;
            private bool _removed;

            internal TargetObservation(ClientProductionPlanStore store, Guid planGuid, Guid itemGuid)
            {
                _store = store;
                _planGuid = planGuid;
                _itemGuid = itemGuid;
                _subscription = store.Plans.Subscribe(Observe);
            }

            private void Observe(IReadOnlyList<ProductionPlanSnapshot> plans)
            {
                if (!_store.HasCompleteList) return; // silent-ok: 不完全な放送は反映の証拠にならない / 一覧取得で再確認する
                if (!ContainsTarget(plans))
                {
                    _removed |= _seen;
                    return;
                }
                _seen = true;
                _appeared.TrySetResult();
            }

            private bool ContainsTarget(IReadOnlyList<ProductionPlanSnapshot> plans) =>
                plans.Any(plan => plan.PlanGuid == _planGuid && (_itemGuid == Guid.Empty || plan.Targets.Any(target => target.ItemGuid == _itemGuid)));

            public async UniTask<bool> Confirm(CancellationToken lifetime)
            {
                // 送信前から観測し、放送欠落時だけ既存の通信期限で全量取得する
                // Observe from before sending and refresh the full list on a missing echo using the network deadline
                if (!_seen && !lifetime.IsCancellationRequested)
                {
                    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
                    using var timer = deadline.CancelAfterSlim(Client.Network.API.PacketExchangeManager.ResponseTimeout, DelayType.Realtime);
                    await _appeared.Task.AttachExternalCancellation(deadline.Token).SuppressCancellationThrow();
                }
                if (lifetime.IsCancellationRequested || _removed) return false;
                if (!_seen || !_store.HasCompleteList)
                {
                    var (cancelled, complete) = await _store.Fetch(lifetime).SuppressCancellationThrow();
                    if (cancelled || !complete) return false;
                }
                return !_removed && ContainsTarget(_store.Plans.Value);
            }

            public void Dispose() => _subscription.Dispose();
        }

        public UniTask<bool> EnsureComplete(CancellationToken ct) =>
            HasCompleteList ? UniTask.FromResult(true) : Fetch(ct);

        private async UniTask<bool> Fetch(CancellationToken ct)
        {
            var revision = _revision;
            var plans = await ClientContext.VanillaApi.Response.ProductionPlan.GetAll(ct);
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
