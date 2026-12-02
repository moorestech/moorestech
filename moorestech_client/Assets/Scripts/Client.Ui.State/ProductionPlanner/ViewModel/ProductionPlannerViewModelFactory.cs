using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 計画一覧・カタログ・セッションから画面の VM を組む純関数
    /// Pure builder of the screen VM from the plan list, catalog and session
    /// </summary>
    internal sealed class ProductionPlannerViewModelFactory
    {
        private ProductionPlanSnapshot _plan;
        private ProductionCatalog _catalog;
        private ProductionPlanResult _result;

        internal ProductionPlannerViewModel Build(IReadOnlyList<ProductionPlanSnapshot> plans, ProductionCatalog catalog, ProductionPlannerSession session)
        {
            // 選んでいる計画はコマンドと同じ導出で引く（消えていたら先頭。表示と編集先が食い違わない）
            // Pick the selected plan with the same derivation the commands use (first when gone), so view and edit target agree
            var hasSelected = ProductionPlannerSelection.TryResolve(plans, session, out var selected);
            var entries = new List<PlanListEntry>();
            foreach (var plan in plans) entries.Add(new PlanListEntry(plan.PlanGuid, plan.Name, plan == selected));
            if (!hasSelected) return new ProductionPlannerViewModel(entries, NoPlanState.Instance, session.Tab);

            var hasProcess = session.TryGetSelectedProcess(out var process);
            if (selected != _plan || catalog != _catalog)
            {
                _result = ProductionPlanCalculator.Calculate(catalog, selected);
                _plan = selected;
                _catalog = catalog;
            }
            var context = new PlanContext(selected, _result, catalog, hasProcess, process, session.ShowPower);
            return new ProductionPlannerViewModel(entries, context, session.Tab);
        }
    }
}
