using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    public class ProductionPlanMachineEditTest
    {
        [TestCase(true)]
        [TestCase(false)]
        public void 編集時に工程が消えた場合と枠が無くなった場合を区別する(bool missingProcess)
        {
            var plan = Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanStandardProcessSetting>());
            ProcessKey key = missingProcess ? ProcessKey.Regeneration(Ingot, SmeltRecipe) : ProcessKey.Standard(Ingot);
            Assert.IsFalse(ProductionPlanMachineEdit.TryCycleModule(OreChain(), plan, key, 99, out var edited, out var reason));
            Assert.AreSame(plan, edited);
            Assert.AreEqual(missingProcess ? UiCommandRejectReason.RecipeInvalid : UiCommandRejectReason.BlockSlotUnavailable, reason);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void 共有設備の副産物で機械を選ぶと元の設備から未解放モジュールを外す(bool chooseAuto)
        {
            var source = WetSmeltWithSlag();
            var recipe = source.RecipesProducing(Ingot).Single();
            var catalog = new ProductionCatalog(new[] { recipe }, source.SourcesFor(Water),
                source.Belts, source.Modules, source.ModuleStackLimit, Array.Empty<Guid>());
            var setting = new PlanStandardProcessSetting(Ingot, AutoMachineChoice.Instance, new[] { Guid.NewGuid() }, ProcessEndpoint.Produce);
            var plan = Plan(new[] { Target(Ingot, 30), Target(Slag, 20) }, new[] { setting });
            var before = ProductionPlanCalculator.Calculate(catalog, plan);
            Assert.IsTrue(before.TryGetProcess(Slag, out var byproduct));
            Assert.AreEqual(ProcessKey.Standard(Ingot), byproduct.ModuleOwner);

            var candidate = chooseAuto ? null : ProcessResolver.ListCandidates(catalog, Slag).Single();
            var edit = new ChooseStandardMachineEdit(Slag, candidate, chooseAuto);
            var after = edit.Apply(plan, new FixedCatalogLookup(catalog), out _);
            Assert.IsNotNull(after);
            Assert.IsEmpty(after.GetStandardProcessSetting(Ingot).ModuleItemGuids);
            Assert.IsEmpty(after.GetStandardProcessSetting(Slag).ModuleItemGuids);
        }

        private sealed class FixedCatalogLookup : IProductionCatalogLookup
        {
            private readonly ProductionCatalog _catalog;

            public FixedCatalogLookup(ProductionCatalog catalog)
            {
                _catalog = catalog;
            }

            public ProductionCatalog GetCurrent() => _catalog;
        }
    }
}
