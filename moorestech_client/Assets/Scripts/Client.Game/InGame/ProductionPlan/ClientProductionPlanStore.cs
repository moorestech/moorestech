using System;
using System.Collections.Generic;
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

        public IReadOnlyReactiveProperty<IReadOnlyList<ProductionPlanSnapshot>> Plans => _plans;

        public void Apply(IReadOnlyList<ProductionPlanMessagePack> plans)
        {
            // 壊れた一覧で直前の計画を消さない
            // Preserve the previous plans when a malformed list arrives
            if (plans == null)
            {
                Debug.LogWarning("[ClientProductionPlanStore] received a production plan broadcast without a list; keeping the previous list");
                return;
            }
            _plans.Value = ProductionPlanSnapshotConverter.FromWire(plans);
        }

        public async UniTask Refresh(CancellationToken ct)
        {
            // 取れなければ空のまま始め、次の放送で揃う。取れなかった事実はログに残す
            // If the fetch fails, start empty and catch up on the next broadcast; the failure is logged
            var plans = await ClientContext.VanillaApi.Response.ProductionPlan.GetAll(ct);
            if (plans == null)
            {
                Debug.LogError("[ClientProductionPlanStore] failed to fetch production plans at login; the planner shows none until the next change");
                return;
            }
            ct.ThrowIfCancellationRequested();
            Apply(plans);
        }

        public bool TryGetPlan(Guid planGuid, out ProductionPlanSnapshot plan)
        {
            foreach (var candidate in _plans.Value)
            {
                if (candidate.PlanGuid != planGuid) continue;
                plan = candidate;
                return true;
            }
            plan = null;
            return false;
        }
    }
}
