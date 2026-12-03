using System;
using System.Collections.Generic;
using UniRx;

namespace Game.ProductionPlan
{
    /// <summary>
    /// ワールドの計画一覧の読み口
    /// Read side of the world's production plan list
    /// </summary>
    public interface IProductionPlanLookup
    {
        IReadOnlyList<ProductionPlanJsonObject> Plans { get; }
        IObservable<Unit> OnPlansChanged { get; }
    }
}
