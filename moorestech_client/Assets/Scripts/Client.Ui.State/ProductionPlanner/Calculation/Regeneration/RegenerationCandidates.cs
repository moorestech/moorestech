using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    internal sealed class RegenerationCandidate
    {
        internal RecipeProcess Recipe { get; }
        internal HashSet<MaterialKey> Spent { get; }

        private RegenerationCandidate(RecipeProcess recipe, HashSet<MaterialKey> spent)
        {
            Recipe = recipe;
            Spent = spent;
        }

        internal static List<RegenerationCandidate> For(ProductionCatalog catalog, ProcessTable table, RegenerationOrdinarySupply ordinary, MaterialKey material)
        {
            var result = new List<RegenerationCandidate>();
            var standard = table.Get(material);
            if (!table.IsAutoChoice(material) || standard is SuppliedProcess || standard is RecipeProcess { IsAutoCycleFallback: true }) return result;
            foreach (var candidate in ProcessResolver.ListCandidates(catalog, material).OfType<RecipeProcess>())
            {
                // 通常工程と同じ系列、素材自身を食う工程は二重に計上しない
                // Exclude the standard recipe family and recipes that consume their own target material.
                var recipe = candidate.Recipe;
                if (standard is RecipeProcess chosen && chosen.Recipe.BaseRecipeGuid == recipe.BaseRecipeGuid) continue;
                if (recipe.Inputs.Any(input => input.Material.Equals(material))) continue;
                var spent = new HashSet<MaterialKey>(RecyclingRecipeFilter.SpentInputs(catalog, recipe, material));
                // 使用済み品を既に特定できたレシピでは、独立して調達できる燃料を回収原料へ取り違えない
                // Preserve identifiable spent inputs; independently obtainable fuel stays auxiliary to that regeneration route.
                if (spent.Count == 0)
                {
                    foreach (var input in recipe.Inputs)
                        if (ordinary.ComesFromConsuming(input.Material, material)) spent.Add(input.Material);
                }
                if (spent.Count != 0) result.Add(new RegenerationCandidate(candidate, spent));
            }
            return result;
        }

        internal bool Precedes(RegenerationCandidate other)
        {
            var recipe = Recipe.Recipe;
            var rival = other.Recipe.Recipe;
            var priority = recipe.Machine.SortPriority.CompareTo(rival.Machine.SortPriority);
            if (priority != 0) return 0 < priority;
            var output = recipe.PerMinutePerMachine(Recipe.Material).CompareTo(rival.PerMinutePerMachine(other.Recipe.Material));
            return output != 0 ? 0 < output : recipe.BaseRecipeGuid.CompareTo(rival.BaseRecipeGuid) < 0;
        }
    }
}
