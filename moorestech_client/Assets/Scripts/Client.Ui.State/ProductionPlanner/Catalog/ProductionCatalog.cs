using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 今の解放状態で計画に使えるレシピ・取り方・ベルト・モジュールの表
    /// Table of recipes, sources, belts and modules usable in plans under the current unlock state
    /// </summary>
    public sealed class ProductionCatalog
    {
        public static readonly ProductionCatalog Empty = new(Array.Empty<ProductionRecipe>(), Array.Empty<ProductionSource>(), Array.Empty<ProductionBelt>(), Array.Empty<ProductionModule>(), 0, new HashSet<Guid>());

        private readonly Dictionary<MaterialKey, IReadOnlyList<ProductionRecipe>> _recipesByOutput;
        private readonly Dictionary<MaterialKey, IReadOnlyList<ProductionSource>> _sourcesByMaterial;
        private readonly Dictionary<Guid, ProductionRecipe> _recipeByGuid = new();
        private readonly HashSet<Guid> _unlockedItemGuids;

        public IReadOnlyList<ProductionBelt> Belts { get; }
        public IReadOnlyList<ProductionModule> Modules { get; }
        public int ModuleStackLimit { get; }
        internal IEnumerable<MaterialKey> RecipeMaterials => _recipesByOutput.Keys;

        public ProductionCatalog(IReadOnlyList<ProductionRecipe> recipes, IReadOnlyList<ProductionSource> sources, IReadOnlyList<ProductionBelt> belts, IReadOnlyList<ProductionModule> modules, int moduleStackLimit, IReadOnlyCollection<Guid> unlockedItemGuids)
        {
            // 素材が純増するレシピを生産候補に残す。自動候補の循環判定は計算側で行う
            // Keep recipes that yield a net gain; automatic selection checks cycles in the calculation
            var recipesByOutput = new Dictionary<MaterialKey, List<ProductionRecipe>>();
            foreach (var recipe in recipes)
            {
                _recipeByGuid[recipe.RecipeGuid] = recipe;
                foreach (var output in recipe.Outputs)
                {
                    if (recipe.OutputPerCraft(output.Material) <= recipe.InputPerCraft(output.Material)) continue; // silent-ok: 純増しない素材は生産候補外 / 工程の候補一覧に出ない
                    if (!recipesByOutput.TryGetValue(output.Material, out var list)) recipesByOutput[output.Material] = list = new List<ProductionRecipe>();
                    if (!list.Contains(recipe)) list.Add(recipe);
                }
            }
            _recipesByOutput = recipesByOutput.ToDictionary(entry => entry.Key, entry => (IReadOnlyList<ProductionRecipe>)entry.Value.AsReadOnly());
            _sourcesByMaterial = sources.GroupBy(source => source.Material)
                .ToDictionary(group => group.Key, group => (IReadOnlyList<ProductionSource>)Array.AsReadOnly(group.ToArray()));
            Belts = Array.AsReadOnly(belts.ToArray());
            Modules = Array.AsReadOnly(modules.ToArray());
            ModuleStackLimit = moduleStackLimit;
            _unlockedItemGuids = new HashSet<Guid>(unlockedItemGuids);
        }

        public IReadOnlyList<ProductionRecipe> RecipesProducing(MaterialKey material)
        {
            return _recipesByOutput.TryGetValue(material, out var list) ? list : Array.Empty<ProductionRecipe>();
        }

        public IReadOnlyList<ProductionSource> SourcesFor(MaterialKey material)
        {
            return _sourcesByMaterial.TryGetValue(material, out var list) ? list : Array.Empty<ProductionSource>();
        }

        public bool TryGetRecipe(Guid recipeGuid, out ProductionRecipe recipe) => _recipeByGuid.TryGetValue(recipeGuid, out recipe);

        public bool TryGetSource(Guid blockGuid, MaterialKey material, out ProductionSource source)
        {
            source = SourcesFor(material).FirstOrDefault(s => s.Machine.BlockGuid == blockGuid);
            return source != null;
        }

        public bool TryGetBelt(Guid blockGuid, out ProductionBelt belt)
        {
            belt = Belts.FirstOrDefault(b => b.BlockGuid == blockGuid);
            return belt != null;
        }

        public bool TryGetDefaultBelt(out ProductionBelt belt)
        {
            // 研究で後に解放されるもの（sortPriority 最大）。同点は速い方、次に Guid の順で決める
            // The one unlocked later in research (largest sortPriority); ties go to the faster, then by Guid
            belt = Belts.OrderByDescending(b => b.SortPriority).ThenByDescending(b => b.ItemsPerMinute).ThenBy(b => b.BlockGuid.ToString(), StringComparer.Ordinal).FirstOrDefault();
            return belt != null;
        }

        public bool TryGetModule(Guid itemGuid, out ProductionModule module)
        {
            module = Modules.FirstOrDefault(m => m.ItemGuid == itemGuid);
            return module != null;
        }

        public bool IsItemUnlocked(Guid itemGuid) => _unlockedItemGuids.Contains(itemGuid);

        // 目標にできるか: 解放済みで、機械のレシピか採掘・ポンプで作れる（手作りだけの品目は機械の計画に乗らないので外す）
        // Whether it can be a target: unlocked and made by a machine recipe or a miner/pump (hand-craft-only items are excluded)
        public bool CanBeTarget(Guid itemGuid)
        {
            var material = MaterialKey.Item(itemGuid);
            return IsItemUnlocked(itemGuid) && (0 < RecipesProducing(material).Count || 0 < SourcesFor(material).Count);
        }
    }
}
