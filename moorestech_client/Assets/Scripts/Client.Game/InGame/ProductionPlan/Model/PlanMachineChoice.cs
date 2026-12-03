using System;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// 工程の機械の選び方。自動は保存せず開くたびに最新を選び直す
    /// How a process picks its machine; Auto is never pinned and re-picks the newest on every open
    /// </summary>
    public abstract class PlanMachineChoice
    {
    }

    public sealed class AutoMachineChoice : PlanMachineChoice
    {
        public static readonly AutoMachineChoice Instance = new();

        private AutoMachineChoice()
        {
        }
    }

    public sealed class ManualRecipeChoice : PlanMachineChoice
    {
        public Guid RecipeGuid { get; }

        public ManualRecipeChoice(Guid recipeGuid)
        {
            RecipeGuid = recipeGuid;
        }
    }

    public sealed class ManualSourceChoice : PlanMachineChoice
    {
        public Guid BlockGuid { get; }

        public ManualSourceChoice(Guid blockGuid)
        {
            BlockGuid = blockGuid;
        }
    }
}
