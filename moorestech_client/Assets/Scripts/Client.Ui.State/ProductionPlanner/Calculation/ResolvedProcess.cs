using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 素材1つの決まった作り方（レシピ・取り方・供給・未解放のどれか）
    /// The resolved way to obtain one material (recipe, source, supplied or locked)
    /// </summary>
    public abstract class ResolvedProcess
    {
        public MaterialKey Material { get; }
        public bool IsAuto { get; }

        protected ResolvedProcess(MaterialKey material, bool isAuto)
        {
            Material = material;
            IsAuto = isAuto;
        }

        public abstract bool SameChoiceAs(ResolvedProcess other);
    }

    public sealed class RecipeProcess : ResolvedProcess
    {
        public ProductionRecipe Recipe { get; }

        public RecipeProcess(MaterialKey material, bool isAuto, ProductionRecipe recipe) : base(material, isAuto)
        {
            Recipe = recipe;
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is RecipeProcess r && r.Recipe.RecipeGuid == Recipe.RecipeGuid;
    }

    public sealed class SourceProcess : ResolvedProcess
    {
        public ProductionSource Source { get; }

        public SourceProcess(MaterialKey material, bool isAuto, ProductionSource source) : base(material, isAuto)
        {
            Source = source;
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is SourceProcess s && s.Source.Machine.BlockGuid == Source.Machine.BlockGuid;
    }

    public sealed class SuppliedProcess : ResolvedProcess
    {
        public SuppliedProcess(MaterialKey material) : base(material, false)
        {
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is SuppliedProcess;
    }

    public sealed class LockedProcess : ResolvedProcess
    {
        public LockedProcess(MaterialKey material) : base(material, true)
        {
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is LockedProcess;
    }
}
