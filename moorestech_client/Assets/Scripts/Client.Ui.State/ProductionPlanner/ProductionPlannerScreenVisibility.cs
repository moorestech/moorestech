using Client.Ui.State.Routing;

namespace Client.Ui.State.ProductionPlanner
{
    /// <summary>
    /// 生産計画画面を出すかの判定の 1 か所
    /// The single planner screen visibility predicate
    /// </summary>
    public static class ProductionPlannerScreenVisibility
    {
        public static bool IsShown(UiRoutingSnapshot snapshot) => snapshot.Screen == UiScreen.ProductionPlanner;
    }
}
