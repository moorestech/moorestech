using System.Collections.Generic;
using System.Linq;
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

            session.TryGetSelectedProcessKey(out var selectedProcessKey);
            if (catalog != _catalog || !HasSameInputs(selected, _plan))
            {
                _result = ProductionPlanCalculator.Calculate(catalog, selected);
                _plan = selected;
                _catalog = catalog;
            }
            var context = new PlanContext(selected, _result, catalog, selectedProcessKey, session.ShowPower);
            return new ProductionPlannerViewModel(entries, context, session.Tab);

            #region Internal

            static bool HasSameInputs(ProductionPlanSnapshot plan, ProductionPlanSnapshot previous)
            {
                if (ReferenceEquals(plan, previous)) return true;
                if (previous == null || plan.Targets.Count != previous.Targets.Count || plan.StandardProcesses.Count != previous.StandardProcesses.Count || plan.RegenerationSettings.Count != previous.RegenerationSettings.Count) return false;
                if (plan.Belt.GetType() != previous.Belt.GetType() ||
                    plan.Belt is FixedBeltChoice belt && belt.BlockGuid != ((FixedBeltChoice)previous.Belt).BlockGuid) return false;

                // 目標順は自動配置と収支の探索順にも使う
                // Preserve target order, which drives layout and traversal.
                for (var i = 0; i < plan.Targets.Count; i++)
                {
                    var current = plan.Targets[i];
                    var old = previous.Targets[i];
                    if (current.ItemGuid != old.ItemGuid || current.PerMinute != old.PerMinute) return false;
                }

                // 放送で複製された設定は中身で照合する
                // Match settings copied by a broadcast by their actual values.
                for (var i = 0; i < plan.StandardProcesses.Count; i++)
                {
                    var current = plan.StandardProcesses[i];
                    var old = previous.StandardProcesses[i];
                    if (!current.Material.Equals(old.Material) || current.Endpoint != old.Endpoint || !current.ModuleItemGuids.SequenceEqual(old.ModuleItemGuids)) return false;
                    if (current.Machine.GetType() != old.Machine.GetType()) return false;
                    if (current.Machine is ManualRecipeChoice recipe && recipe.RecipeGuid != ((ManualRecipeChoice)old.Machine).RecipeGuid) return false;
                    if (current.Machine is ManualSourceChoice source && source.BlockGuid != ((ManualSourceChoice)old.Machine).BlockGuid) return false;
                }
                // 再生の設定（モジュール）も計算の入力。替えたら計算し直す
                // Regeneration settings (modules) are calculation inputs too; recalculate when they change
                for (var i = 0; i < plan.RegenerationSettings.Count; i++)
                {
                    var current = plan.RegenerationSettings[i];
                    var old = previous.RegenerationSettings[i];
                    if (!current.Key.Equals(old.Key) || !current.ModuleItemGuids.SequenceEqual(old.ModuleItemGuids)) return false;
                }
                return true;
            }

            #endregion
        }
    }
}
