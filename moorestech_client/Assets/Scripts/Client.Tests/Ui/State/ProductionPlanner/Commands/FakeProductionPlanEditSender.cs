using System;
using System.Collections.Generic;
using System.Threading;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Cysharp.Threading.Tasks;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 送った計画を記録し、決めた結果を返す偽
    /// Fake that records sent plans and returns a preset outcome
    /// </summary>
    public sealed class FakeProductionPlanEditSender : IProductionPlanEditSender
    {
        public List<ProductionPlanSnapshot> Creates { get; } = new();
        public List<ProductionPlanSnapshot> Updates { get; } = new();
        public List<Guid> Deletes { get; } = new();
        public ProductionPlanEditOutcome NextOutcome { get; private set; } = ProductionPlanEditOutcome.Success;

        private UniTaskCompletionSource<ProductionPlanEditOutcome> _pending;
        public void HoldResponse() => _pending = new UniTaskCompletionSource<ProductionPlanEditOutcome>();

        public void Complete(ProductionPlanEditOutcome outcome)
        {
            var pending = _pending;
            _pending = null;
            pending.TrySetResult(outcome);
        }

        public void SetNextOutcome(ProductionPlanEditOutcome outcome)
        {
            NextOutcome = outcome;
        }

        public UniTask<ProductionPlanEditOutcome> Create(ProductionPlanSnapshot plan, CancellationToken ct)
        {
            Creates.Add(plan);
            if (_pending != null) return _pending.Task;
            return UniTask.FromResult(NextOutcome);
        }

        public UniTask<ProductionPlanEditOutcome> Update(ProductionPlanSnapshot plan, CancellationToken ct)
        {
            Updates.Add(plan);
            if (_pending != null) return _pending.Task;
            return UniTask.FromResult(NextOutcome);
        }

        public UniTask<ProductionPlanEditOutcome> Delete(Guid planGuid, CancellationToken ct)
        {
            Deletes.Add(planGuid);
            return UniTask.FromResult(NextOutcome);
        }
    }
}
