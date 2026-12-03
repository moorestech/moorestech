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
            // silent-ok: 手動・供給・循環代用の素材は追加加工を使わない / 画面の通常工程に選んだ作り方が残る
            if (!table.IsAutoChoice(material) || standard is SuppliedProcess || standard is RecipeProcess { IsAutoCycleFallback: true }) return result;
            foreach (var candidate in ProcessResolver.ListCandidates(catalog, material).OfType<RecipeProcess>())
            {
                // 通常工程と同じ系列、素材自身を食う工程は二重に計上しない
                // Exclude the standard recipe family and recipes that consume their own target material.
                var recipe = candidate.Recipe;
                if (standard is RecipeProcess chosen && chosen.Recipe.BaseRecipeGuid == recipe.BaseRecipeGuid) continue;
                if (recipe.Inputs.Any(input => input.Material.Equals(material))) continue;
                var spent = new HashSet<MaterialKey>(RecyclingRecipeFilter.SpentInputs(catalog, recipe, material));
                // 戻りのない原料は個別に発生元を辿る。独立調達できる補助原料が加工で戻る場合は再投入に使う
                // Trace each non-returned input to its active origin; independently obtainable auxiliary inputs can reuse their own returns.
                foreach (var input in recipe.Inputs)
                {
                    if (!spent.Contains(input.Material) && recipe.OutputPerCraft(input.Material) <= 0 && ordinary.IsCoproductFromConsuming(input.Material, material))
                        spent.Add(input.Material);
                }
                // 他に回収原料がない場合は、同じ加工から一部戻る品も通常の併産分から全量を回収する
                // Without another spent input, collect even partially returned ingredients in full from ordinary co-production.
                if (spent.Count == 0)
                {
                    foreach (var input in recipe.Inputs)
                    {
                        if (0 < recipe.OutputPerCraft(input.Material) && ordinary.IsCoproductFromConsuming(input.Material, material))
                            spent.Add(input.Material);
                    }
                }
                if (spent.Count != 0) result.Add(new RegenerationCandidate(candidate, spent));
            }
            return result;
        }

        internal bool Precedes(RegenerationCandidate other) =>
            ProcessResolver.CandidateRank(Recipe).CompareTo(ProcessResolver.CandidateRank(other.Recipe)) < 0;
    }
}
