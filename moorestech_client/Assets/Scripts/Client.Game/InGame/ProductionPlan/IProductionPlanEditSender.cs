using System;
using System.Threading;
using Client.Game.InGame.ProductionPlan.Model;
using Cysharp.Threading.Tasks;

namespace Client.Game.InGame.ProductionPlan
{
    public enum ProductionPlanEditOutcome
    {
        Success,
        Invalid,
        NotFound,
        TooManyPlans,
        RequestFailed,
        ProcessesFull,
        NodePositionsFull,
        AlreadyExists,
    }

    /// <summary>
    /// 画面が使う送信口。テストでは差し替える
    /// UI edit transport, replaceable in tests.
    /// </summary>
    public interface IProductionPlanEditSender
    {
        UniTask<ProductionPlanEditOutcome> Create(ProductionPlanSnapshot plan, CancellationToken ct);
        UniTask<ProductionPlanEditOutcome> Update(ProductionPlanSnapshot plan, CancellationToken ct);
        UniTask<ProductionPlanEditOutcome> Delete(Guid planGuid, CancellationToken ct);
    }
}
