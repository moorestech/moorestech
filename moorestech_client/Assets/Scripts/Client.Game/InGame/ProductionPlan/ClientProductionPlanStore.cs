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

        public async UniTask WaitForTarget(Guid planGuid, Guid itemGuid, CancellationToken lifetime)
        {
            // 応答と放送の到着順を問わず、要求した計画と目標が届いてから表示する
            // Display only once the requested plan and target arrive, regardless of response/broadcast order.
            await Plans.Where(plans => plans.Any(plan =>
                plan.PlanGuid == planGuid && (itemGuid == Guid.Empty || plan.Targets.Any(target => target.ItemGuid == itemGuid))))
                .First().ToUniTask(cancellationToken: lifetime).SuppressCancellationThrow();
        }

        public async UniTask<bool> EnsureComplete(CancellationToken ct)
        {
            if (_state == ListState.Complete) return true;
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
