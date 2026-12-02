using Core.Master;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// レシピビューアから生産計画へ入る操作
    /// Entry from the recipe viewer into the production planner
    /// </summary>
    public interface IProductionPlannerEntryCommands
    {
        void AddTargetAndOpen(ItemId itemId, System.Threading.CancellationToken lifetime);
    }
}
