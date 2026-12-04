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

        // 目標を足さずに、選択中（無ければ先頭か 0 件の案内）の計画を開く。一覧が未取得なら取り寄せてから開く
        // Open the selected plan (or the first, or the empty-state hint) without adding a target; fetch the list first when missing
        void OpenPlanner(System.Threading.CancellationToken lifetime);
    }
}
