using System;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// 計画で本数を数えるベルトの選び方
    /// Which belt the plan counts with
    /// </summary>
    public abstract class PlanBeltChoice
    {
    }

    public sealed class AutoBeltChoice : PlanBeltChoice
    {
        public static readonly AutoBeltChoice Instance = new();

        private AutoBeltChoice()
        {
        }
    }

    public sealed class FixedBeltChoice : PlanBeltChoice
    {
        public Guid BlockGuid { get; }

        public FixedBeltChoice(Guid blockGuid)
        {
            BlockGuid = blockGuid;
        }
    }
}
