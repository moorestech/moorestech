using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Client.Game.InGame.ProductionPlan.Model;
using Cysharp.Threading.Tasks;
using MessagePack;
using UniRx;

namespace Client.Game.InGame.ProductionPlan
{
    internal sealed class ProductionPlanEditObservation : IDisposable
    {
        private readonly ClientProductionPlanStore _store;
        private readonly Guid _planGuid;
        private readonly byte[] _expected;
        private readonly UniTaskCompletionSource _completed = new();
        private readonly IDisposable _subscription;
        private bool _seen;

        internal bool WasApplied { get; private set; }
        internal bool WasRemoved { get; private set; }
        internal bool MatchesCurrent => Matches(Find(_store.Plans.Value));

        internal ProductionPlanEditObservation(ClientProductionPlanStore store, Guid planGuid, ProductionPlanSnapshot expected)
        {
            _store = store;
            _planGuid = planGuid;
            _expected = expected == null ? null : Serialize(expected);
            _seen = Find(store.Plans.Value) != null;
            _subscription = store.Plans.Skip(1).Subscribe(Observe);
        }

        private void Observe(IReadOnlyList<ProductionPlanSnapshot> plans)
        {
            if (!_store.HasCompleteList) return; // silent-ok: 不完全な一覧は変更の証拠にならない / 取得で再確認
            var plan = Find(plans);
            WasRemoved |= _expected != null && _seen && plan == null;
            _seen |= plan != null;
            // 同じ計画の無関係な放送で列を進めない。削除は対象の不在を照合する
            // Unrelated broadcasts for the same plan cannot advance the queue. Deletion matches its absence.
            WasApplied |= Matches(plan);
            if (WasApplied || WasRemoved) _completed.TrySetResult();
        }

        internal async UniTask Wait(TimeSpan timeout)
        {
            if (WasApplied || WasRemoved || timeout == TimeSpan.Zero) return;
            using var deadline = new CancellationTokenSource();
            using var timer = deadline.CancelAfterSlim(timeout, DelayType.Realtime);
            await _completed.Task.AttachExternalCancellation(deadline.Token).SuppressCancellationThrow();
        }

        private ProductionPlanSnapshot Find(IReadOnlyList<ProductionPlanSnapshot> plans) => plans.FirstOrDefault(plan => plan.PlanGuid == _planGuid);

        private bool Matches(ProductionPlanSnapshot plan) =>
            _expected == null ? plan == null : plan != null && _expected.AsSpan().SequenceEqual(Serialize(plan));

        private static byte[] Serialize(ProductionPlanSnapshot plan) => MessagePackSerializer.Serialize(ProductionPlanWireWriter.ToWire(plan));

        public void Dispose() => _subscription.Dispose();
    }
}
