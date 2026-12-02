namespace Game.ProductionPlan
{
    // セーブと通信で数値として持つ。並びを変えない（数値がセーブに残る）
    // Stored as numbers in saves and packets; never reorder (the numbers persist in saves)
    public enum PlanMaterialKindJson { Item = 0, Fluid = 1 }

    public enum PlanMachineModeJson { Auto = 0, Recipe = 1, Source = 2 }

    public enum PlanBeltModeJson { Auto = 0, Fixed = 1 }

    public enum PlanEndpointJson { Produce = 0, Supply = 1 }
}
