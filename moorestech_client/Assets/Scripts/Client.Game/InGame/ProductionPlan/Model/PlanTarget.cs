using System;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// 計画の目標1行（アイテムと毎分量）
    /// One plan target row (item and per-minute amount)
    /// </summary>
    public sealed class PlanTarget
    {
        public Guid ItemGuid { get; }
        public double PerMinute { get; }

        public PlanTarget(Guid itemGuid, double perMinute)
        {
            ItemGuid = itemGuid;
            PerMinute = perMinute;
        }
    }
}
