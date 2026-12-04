using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class ProcessSettingsBuilderTest
    {
        private readonly ProcessSettingsBuilder _builder = new();

        [Test]
        public void 候補は自動の順で並び先頭に印があり各候補での台数を出す()
        {
            var context = Context(Array.Empty<PlanStandardProcessSetting>(), true);
            Assert.IsTrue(_builder.TryBuildStandard(context, out var settings));
            Assert.IsTrue(settings.IsAuto);
            // 新炉3秒、新炉6秒、旧炉8秒の順
            // Expect newer furnace (3 s), newer (6 s), then older (8 s).
            var recipes = settings.Candidates.Select(c => ((RecipeProcess)c.Candidate).Recipe.RecipeGuid).ToArray();
            CollectionAssert.AreEqual(new[] { NewSmeltFastRecipe, NewSmeltRecipe, SmeltRecipe }, recipes);
            Assert.IsTrue(settings.Candidates[0].IsAutoPick);
            Assert.IsFalse(settings.Candidates.Any(c => c.IsSelected), "自動のときは「自動」の行が選ばれ、候補はどれも選ばれていない");
            // インゴット 30/分: 速いレシピは61 tick、古い炉は161 tickの周期で毎回2個作る
            // Ingot 30/min: the fast and old recipes make two items every 61 and 161 ticks respectively
            Assert.AreEqual(0.7625d, settings.Candidates[0].MachineCount, 1e-9);
            Assert.AreEqual(2.0125d, settings.Candidates[2].MachineCount, 1e-9);
            Assert.AreEqual(2, settings.ModuleSlotCount);
        }

        [Test]
        public void 手動で選んだ候補に印が付き自動ではない()
        {
            var manual = new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(SmeltRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            Assert.IsTrue(_builder.TryBuildStandard(Context(new[] { manual }, true), out var settings));
            Assert.IsFalse(settings.IsAuto);
            Assert.AreEqual(SmeltRecipe, ((RecipeProcess)settings.Candidates.Single(c => c.IsSelected).Candidate).Recipe.RecipeGuid);
        }

        [Test]
        public void 先頭の候補も手動で固定でき自動とは区別される()
        {
            var manual = new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(NewSmeltFastRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            Assert.IsTrue(_builder.TryBuildStandard(Context(new[] { manual }, true), out var settings));
            Assert.IsFalse(settings.IsAuto);
            Assert.IsTrue(settings.Candidates[0].IsSelected);
        }

        [Test]
        public void 工程を押していなければ作らない()
        {
            Assert.IsFalse(_builder.TryBuildStandard(Context(Array.Empty<PlanStandardProcessSetting>(), false), out _));
        }

        [Test]
        public void 循環する先頭の候補には自動の印を付けず自動が選ぶ候補に付ける()
        {
            // 再生レシピは順位で先頭に並ぶが、自動では採らない（裁定「ループに陥るなら採用しない」）
            // The regen recipe ranks first but auto never takes it (ruling "do not adopt it if it loops")
            var catalog = RegenCycle();
            var plan = Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanStandardProcessSetting>());
            var context = new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, ProcessKey.Standard(Ingot), false);
            Assert.IsTrue(_builder.TryBuildStandard(context, out var settings));
            Assert.IsFalse(settings.Candidates[0].IsAutoPick);
            Assert.AreEqual(SmeltRecipe, ((RecipeProcess)settings.Candidates.Single(c => c.IsAutoPick).Candidate).Recipe.RecipeGuid);
        }

        [Test]
        public void 今の候補の台数はグラフの箱の台数と同じ()
        {
            // 同じ ProcessMachineMath の式を通すので、モジュールの倍率を含めて一致する（裁定「5件とも直す」の⑤）
            // Both go through ProcessMachineMath, so they agree including module multipliers (ruling item 5)
            var context = Context(Array.Empty<PlanStandardProcessSetting>(), true);
            Assert.IsTrue(_builder.TryBuildStandard(context, out var settings));
            Assert.IsTrue(context.Result.TryGetProcess(Ingot, out var current));
            Assert.AreEqual(current.MachineCount, settings.Candidates.Single(c => c.IsAutoPick).MachineCount, 1e-9);
        }

        [Test]
        public void 自己投入を除いた毎分量で全候補の台数を比較する()
        {
            var recycle = Guid.NewGuid();
            var catalog = BuildCatalog(new[]
            {
                BuildRecipe(recycle, NewFurnace, 3, new[] { Amount(Ingot, 99) }, new[] { Amount(Ingot, 100) }),
                BuildRecipe(SmeltRecipe, Furnace, 2, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 1) }),
            }, Array.Empty<Client.Ui.State.ProductionPlanner.Catalog.ProductionSource>());
            var setting = new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(recycle), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var plan = Plan(new[] { Target(Ingot, 30) }, new[] { setting });
            var context = new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, ProcessKey.Standard(Ingot), false);

            Assert.IsTrue(_builder.TryBuildStandard(context, out var settings));
            Assert.IsTrue(context.Result.TryGetProcess(Ingot, out var current));
            Assert.AreEqual(3000d, current.ProducedPerMinute, 1e-9);
            Assert.AreEqual(1.525d, current.MachineCount, 1e-9);
            Assert.AreEqual(current.MachineCount, settings.Candidates.Single(c => c.IsSelected).MachineCount, 1e-9);
            Assert.AreEqual(1.025d, settings.Candidates.Single(c => !c.IsSelected).MachineCount, 1e-9);
        }

        [TestCase(1200d / 21d, 1)]
        [TestCase(60d, 2)]
        public void 加工二十tickは開始を含め二十一tickごとに一個を出す(double demand, int machines)
        {
            var recipe = BuildRecipe(SmeltRecipe, Furnace, 1, Array.Empty<Client.Ui.State.ProductionPlanner.Catalog.MaterialAmount>(), new[] { Amount(Ingot, 1) });
            var catalog = BuildCatalog(new[] { recipe }, Array.Empty<Client.Ui.State.ProductionPlanner.Catalog.ProductionSource>());
            var plan = Plan(new[] { Target(Ingot, demand) }, Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var process));
            Assert.AreEqual(machines, process.MachineCountCeiling);
        }

        [Test]
        public void 共有設備を持たない副産物は自動行と候補行にもゼロ台と出る()
        {
            var catalog = Splitter();
            var plan = Plan(new[] { Target(Dust, 10), Target(Slag, 10) }, Array.Empty<PlanStandardProcessSetting>());
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            var context = new PlanContext(plan, result, catalog, ProcessKey.Standard(Slag), false);
            Assert.IsTrue(_builder.TryBuildStandard(context, out var settings));
            Assert.AreEqual(Dust, settings.EquipmentOwner);
            Assert.AreEqual(0d, settings.AutoMachineCount);
            Assert.AreEqual(0d, settings.Candidates.Single().MachineCount);
        }

        [Test]
        public void 同じ収支と選択素材の候補試算を再利用する()
        {
            var context = Context(Array.Empty<PlanStandardProcessSetting>(), true);
            Assert.IsTrue(_builder.TryBuildStandard(context, out var first));
            var otherTab = new PlanContext(context.Plan, context.Result, context.Catalog, ProcessKey.Standard(Ingot), true);
            Assert.IsTrue(_builder.TryBuildStandard(otherTab, out var next));
            Assert.AreSame(first, next);
            Assert.IsTrue(_builder.TryBuildStandard(Context(Array.Empty<PlanStandardProcessSetting>(), true), out var newResult));
            Assert.AreNotSame(first, newResult);
        }

        private static PlanContext Context(PlanStandardProcessSetting[] processes, bool selectIngot)
        {
            var catalog = OreChainWithNewFurnace();
            var plan = Plan(new[] { Target(Ingot, 30) }, processes);
            return new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, selectIngot ? ProcessKey.Standard(Ingot) : null, false);
        }
    }
}
