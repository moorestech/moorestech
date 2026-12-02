using System;

namespace Game.ProductionPlan
{
    public enum ProductionPlanEditResult
    {
        Success = 0,
        Invalid = 1,
        NotFound = 2,
        TooManyPlans = 3,
        ProcessesFull = 4,
        NodePositionsFull = 5,
        AlreadyExists = 6,
    }

    /// <summary>
    /// ワールドの計画一覧の書き口。計画は丸ごと置き換える（後から届いた編集が勝つ）
    /// Write side of the world's plan list; a plan is replaced as a whole (the later edit wins)
    /// </summary>
    public interface IProductionPlanMutation
    {
        ProductionPlanEditResult Create(ProductionPlanJsonObject plan);
        ProductionPlanEditResult Update(ProductionPlanJsonObject plan);
        ProductionPlanEditResult Delete(Guid planGuid);
    }
}
