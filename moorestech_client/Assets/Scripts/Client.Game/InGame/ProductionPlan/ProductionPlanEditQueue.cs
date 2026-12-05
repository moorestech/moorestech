using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;

namespace Client.Game.InGame.ProductionPlan
{
    internal sealed class ProductionPlanEditQueue
    {
        private readonly Dictionary<Guid, Turn> _tails = new();

        internal async UniTask<IDisposable> Enter(Guid planGuid)
        {
            // 待つ前に末尾へ並ぶ。同じ計画の次の操作は、前の操作が破棄されてから最新値を読む
            // Join the tail before waiting. The next edit of the same plan reads current state after its predecessor releases.
            _tails.TryGetValue(planGuid, out var preceding);
            var turn = new Turn(this, planGuid);
            _tails[planGuid] = turn;
            if (preceding != null) await preceding.Finished.Task;
            return turn;
        }

        private sealed class Turn : IDisposable
        {
            private readonly ProductionPlanEditQueue _queue;
            private readonly Guid _planGuid;
            internal UniTaskCompletionSource Finished { get; } = new();

            internal Turn(ProductionPlanEditQueue queue, Guid planGuid)
            {
                _queue = queue;
                _planGuid = planGuid;
            }

            public void Dispose()
            {
                if (_queue._tails[_planGuid] == this) _queue._tails.Remove(_planGuid);
                Finished.TrySetResult();
            }
        }
    }
}
