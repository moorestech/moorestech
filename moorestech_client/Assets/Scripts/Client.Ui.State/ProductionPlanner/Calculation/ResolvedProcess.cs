using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 素材ごとに決まる工程／レシピ・採取・供給・未解放
    /// One resolved process per material / Recipe, source, external supply, or locked
    /// </summary>
    public abstract class ResolvedProcess
    {
        public MaterialKey Material { get; }

        protected ResolvedProcess(MaterialKey material)
        {
            Material = material;
        }

        public abstract bool SameChoiceAs(ResolvedProcess other);
    }

    public sealed class RecipeProcess : ResolvedProcess
    {
        public ProductionRecipe Recipe { get; }

        internal RecipeProcess(MaterialKey material, ProductionRecipe recipe) : base(material)
        {
            Recipe = recipe;
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is RecipeProcess r && r.Recipe == Recipe;
    }

    public sealed class SourceProcess : ResolvedProcess
    {
        public ProductionSource Source { get; }

        internal SourceProcess(ProductionSource source) : base(source.Material)
        {
            Source = source;
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is SourceProcess s && s.Source.Machine.BlockGuid == Source.Machine.BlockGuid;
    }

    public sealed class SuppliedProcess : ResolvedProcess
    {
        internal SuppliedProcess(MaterialKey material) : base(material)
        {
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is SuppliedProcess;
    }

    public sealed class LockedProcess : ResolvedProcess
    {
        internal LockedProcess(MaterialKey material) : base(material)
        {
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is LockedProcess;
    }
}
