using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 計画内で余る使用済み品を、作り方が自動の素材の不足を上限に再生レシピへ割り当てる（ADR 0108 追補 2026-12-03・2026-12-04）
    /// Assigns spare spent items to recycling recipes, capped by the shortfall of materials on the automatic route (ADR 0108 addendum 2026-12-03 / 12-04)
    /// </summary>
    internal static class RegenerationAssignment
    {
        internal static RegenerationRuns Assign(ProductionCatalog catalog, ProcessTable table, DemandSolution solution, RegenerationRuns current)
        {
            // 使用済み品は通常工程の余りだけを配る。素材の不足は前回の再生を含む符号付きの収支から始める
            // Allocate only ordinary surplus as spent feedstock. Start material deficits from the signed balance including the previous runs.
            var spare = new Dictionary<MaterialKey, MaterialRunRatio>();
            var need = new Dictionary<MaterialKey, MaterialRunRatio>();
            foreach (var material in solution.Materials)
            {
                var demand = Value(solution.ExactDemand, material);
                var credit = Value(solution.ExactCredit, material);
                need[material] = demand - credit;
                var unused = credit - current.Flows.SupplyOf(material) - (demand - current.Flows.DemandOf(material));
                if (unused.Sign > 0) spare[material] = unused;
            }

            if (spare.Count == 0) return RegenerationRuns.None;

            // 素材は計算の順、再生レシピは自動選定の候補順。1 素材に使用済み品が複数なら先頭から全部、1 つの使用済み品には先の 1 レシピだけ
            // Materials in calculation order, recipes in auto-selection order; several spent items for one material all run from the top, one spent item feeds only the first recipe
            var runs = new List<RegenerationRun>();
            var assignedSpent = new HashSet<MaterialKey>();
            var previousByMaterial = current.Runs.ToLookup(run => run.Key.Material);
            foreach (var material in solution.Materials)
            {
                // この素材の前回分だけ戻す。他の素材の再生が使う原料と、そこから受け取る副産物は収支に残す
                // Undo only this material's previous runs, retaining other processes' input demand and co-product supply.
                foreach (var previous in previousByMaterial[material]) AdjustNeed(previous.Outputs(), previous.Inputs());
                var standard = table.Get(material);
                // silent-ok: 手動の作り方（裁定 2026-12-04）・供給・循環レシピの代用は再生しない / 箱の作り方・「計算しない」・「循環するレシピで計算」の表示と、使用済み品の余剰
                if (need[material].Sign <= 0 || !table.IsAutoChoice(material) || standard is SuppliedProcess || standard is RecipeProcess { IsAutoCycleFallback: true }) continue;
                var usedRecipes = new HashSet<Guid>();
                if (standard is RecipeProcess chosen) usedRecipes.Add(chosen.Recipe.BaseRecipeGuid);
                foreach (var candidate in ProcessResolver.ListCandidates(catalog, material))
                {
                    if (need[material].Sign <= 0) break;
                    if (candidate is not RecipeProcess recipe || !usedRecipes.Add(recipe.Recipe.BaseRecipeGuid)) continue;
                    // 素材自身を入力に使うレシピ（触媒・自己投入）は再生に数えない
                    // Recipes that take the material itself as input (catalysts, self-feed) are not regeneration
                    if (recipe.Recipe.Inputs.Any(input => input.Material.Equals(material))) continue;
                    var spent = RecyclingRecipeFilter.SpentInputs(catalog, recipe.Recipe, material);
                    // silent-ok: 計画内で使用済み品が余っていなければ再生しない / 使用済み品は箱に需要0・余剰0で見える
                    if (spent.Count == 0 || !spent.All(spare.ContainsKey)) continue;
                    // silent-ok: 同じ使用済み品は候補順で先の再生レシピに回した（石炭版と木炭版を並べない） / 先の再生工程の箱が見える
                    if (spent.Any(assignedSpent.Contains)) continue;
                    var key = ProcessKey.Regeneration(material, recipe.Recipe.BaseRecipeGuid);
                    var modifiers = table.RegenerationModifiersOf(key, recipe);
                    var run = new RegenerationRun(key, recipe, modifiers, Take(recipe, modifiers, material, spent));
                    runs.Add(run);
                    AdjustNeed(run.Inputs(), run.Outputs());
                    assignedSpent.UnionWith(spent);
                }
            }
            return new RegenerationRuns(runs);

            #region Internal

            MaterialRunRatio Take(RecipeProcess recipe, ProcessModifiers modifiers, MaterialKey material, IReadOnlyCollection<MaterialKey> spent)
            {
                // 不足と、各使用済み品の余りのうち一番小さい回数まで回す（量は RegenerationRun の導出を使う）
                // Run up to the smallest of the shortfall and each spent item's spare (amounts come from RegenerationRun)
                var output = RegenerationRun.OutputPerRun(recipe, modifiers, material);
                var amount = need[material] / output;
                foreach (var input in spent)
                {
                    var limit = spare[input] / RegenerationRun.InputPerRun(recipe, input);
                    if (limit.CompareTo(amount) < 0) amount = limit;
                }
                foreach (var input in spent) Subtract(spare, input, amount * RegenerationRun.InputPerRun(recipe, input));
                return amount;
            }

            // 確定した加工の全入出力をその場で反映し、次の候補と同じ需要を取り合わないようにする
            // Apply the entire craft balance immediately so the next candidate only covers the remaining demand.
            void AdjustNeed(IEnumerable<(MaterialKey Material, MaterialRunRatio PerMinute)> additions, IEnumerable<(MaterialKey Material, MaterialRunRatio PerMinute)> deductions)
            {
                foreach (var (material, amount) in additions) need[material] = Value(need, material) + amount;
                foreach (var (material, amount) in deductions) need[material] = Value(need, material) - amount;
            }

            static void Subtract(Dictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material, MaterialRunRatio used)
            {
                var rest = amounts[material] - used;
                if (rest.Sign > 0) amounts[material] = rest;
                else amounts.Remove(material);
            }

            #endregion
        }

        private static MaterialRunRatio Value(IReadOnlyDictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material) => amounts.TryGetValue(material, out var amount) ? amount : default;
    }
}
