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
    }

    /// <summary>
    /// 計画の編集をサーバーへ送る口（画面のコマンドが使い、テストでは偽に替える）
    /// Port that sends plan edits to the server (used by screen commands, faked in tests)
    /// </summary>
    public interface IProductionPlanEditSender
    {
        UniTask<ProductionPlanEditOutcome> Create(ProductionPlanSnapshot plan, CancellationToken ct);
        UniTask<ProductionPlanEditOutcome> Update(ProductionPlanSnapshot plan, CancellationToken ct);
        UniTask<ProductionPlanEditOutcome> Delete(Guid planGuid, CancellationToken ct);
    }
}
