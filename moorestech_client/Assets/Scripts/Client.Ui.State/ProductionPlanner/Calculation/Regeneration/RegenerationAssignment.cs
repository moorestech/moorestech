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
            => AssignWithinLimits(catalog, table, solution, current, false);

        internal static RegenerationRuns RecheckAtCurrentRates(ProductionCatalog catalog, ProcessTable table, DemandSolution solution, RegenerationRuns current)
            => AssignWithinLimits(catalog, table, solution, current, true);

        private static RegenerationRuns AssignWithinLimits(ProductionCatalog catalog, ProcessTable table, DemandSolution solution,
            RegenerationRuns current, bool retainCurrentOnly)
        {
            var ordinary = new RegenerationOrdinarySupply(solution, table);
            var inputs = new RegenerationInputBudget(solution, current, table, ordinary);
            if (!inputs.HasOrdinarySurplus) return RegenerationRuns.None;

            // 素材の不足は前回の再生を含む符号付きの収支から始める
            // Start material deficits from the signed balance including the previous runs.
            var need = solution.Materials.ToDictionary(material => material,
                material => Value(solution.ExactDemand, material) - ordinary.CreditOf(material));

            // 素材は計算の順、再生レシピは自動選定の候補順。1 素材に使用済み品が複数なら先頭から全部、1 つの使用済み品には先の 1 レシピだけ
            // Materials in calculation order, recipes in auto-selection order; several spent items for one material all run from the top, one spent item feeds only the first recipe
            var runs = new List<RegenerationRun>();
            var assignedSpent = new HashSet<MaterialKey>();
            var owners = solution.RecipeOwners(table);
            var previousByMaterial = current.Runs.ToLookup(run => run.Key.Material);
            var candidates = solution.Materials.ToDictionary(material => material, material => RegenerationCandidate.For(catalog, table, ordinary, material));
            var limits = current.Runs.ToDictionary(run => run.Key);
            if (retainCurrentOnly)
            {
                // 再確認では、残す工程に含まれない新規供給を割り当てない
                // During recheck, only retained runs may contribute regeneration supply.
                foreach (var list in candidates.Values)
                    list.RemoveAll(candidate => !limits.TryGetValue(ProcessKey.Regeneration(candidate.Recipe.Material, candidate.Recipe.Recipe.BaseRecipeGuid),
                        out var limit) || limit.Process.Recipe != candidate.Recipe.Recipe);
            }
            var restored = new HashSet<MaterialKey>();
            var used = new HashSet<RegenerationProcessKey>();
            var visiting = new HashSet<RegenerationCandidate>();
            foreach (var material in solution.Materials)
            {
                RestorePrevious(material);
                foreach (var candidate in candidates[material]) TryCandidate(candidate);
            }
            return new RegenerationRuns(runs);

            #region Internal

            void RestorePrevious(MaterialKey material)
            {
                if (!restored.Add(material)) return;
                foreach (var previous in previousByMaterial[material])
                {
                    inputs.RemovePreviousSupply(previous);
                    AdjustNeed(previous.CreditedOutputs(table), previous.Inputs());
                }
            }

            void TryCandidate(RegenerationCandidate candidate)
            {
                var recipe = candidate.Recipe;
                var material = recipe.Material;
                var key = ProcessKey.Regeneration(material, recipe.Recipe.BaseRecipeGuid);
                // silent-ok: 既に割り当てた工程・回収原料と検討中の候補は再試行不要 / 確定した再生量は箱に表示する
                if (used.Contains(key) || candidate.Spent.Overlaps(assignedSpent) || !visiting.Add(candidate)) return;
                RestorePrevious(material);
                if (0 < need[material].Sign)
                {
                    // 回収原料が競合するときだけ他素材の上位候補を先に試す。成立しない候補は原料を確保しない
                    // Try higher-ranked competing routes first; an infeasible route never reserves the shared spent input.
                    foreach (var rival in candidates.Values.SelectMany(list => list))
                    {
                        if (rival.Recipe.Material.Equals(material) || rival.Recipe.Recipe == recipe.Recipe || !rival.Precedes(candidate) || !rival.Spent.Overlaps(candidate.Spent)) continue;
                        foreach (var earlier in candidates[rival.Recipe.Material])
                        {
                            TryCandidate(earlier);
                            if (earlier == rival) break;
                        }
                    }

                    var constrained = recipe.Recipe.Inputs.Select(input => input.Material).Distinct()
                        .Where(input => !candidate.Spent.Contains(input) && IsConstrainedAuxiliary(input)).ToArray();
                    var modifiers = table.RegenerationModifiersOf(key, recipe);
                    var shortage = need[material];
                    if (retainCurrentOnly && 0 < shortage.CompareTo(limits[key].Returned)) shortage = limits[key].Returned;
                    if (!candidate.Spent.Overlaps(assignedSpent) && 0 < shortage.Sign &&
                        inputs.TryAssign(key, recipe, modifiers, shortage, retainCurrentOnly ? limits[key].Runs : default, candidate.Spent, constrained, out var run))
                    {
                        runs.Add(run);
                        used.Add(key);
                        AdjustNeed(run.Inputs(), run.CreditedOutputs(table));
                        assignedSpent.UnionWith(candidate.Spent);
                    }
                }
                visiting.Remove(candidate);
            }

            // 通常工程に付随する副産物は、その設備を余計に動かして補えない
            // A co-product tied to standard equipment cannot be replenished by scaling up that equipment.
            bool IsConstrainedAuxiliary(MaterialKey input)
                => assignedSpent.Contains(input)
                    || (table.Get(input) is RecipeProcess source && owners.TryGetValue(source.Recipe, out var owner) && !owner.Equals(input));

            // 確定した加工の全入出力をその場で反映し、次の候補と同じ需要を取り合わないようにする
            // Apply the entire craft balance immediately so the next candidate only covers the remaining demand.
            void AdjustNeed(IEnumerable<(MaterialKey Material, MaterialRunRatio PerMinute)> additions, IEnumerable<(MaterialKey Material, MaterialRunRatio PerMinute)> deductions)
            {
                foreach (var (material, amount) in additions) need[material] = Value(need, material) + amount;
                foreach (var (material, amount) in deductions) need[material] = Value(need, material) - amount;
            }

            #endregion
        }

        private static MaterialRunRatio Value(IReadOnlyDictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material) => amounts.TryGetValue(material, out var amount) ? amount : default;
    }
}
