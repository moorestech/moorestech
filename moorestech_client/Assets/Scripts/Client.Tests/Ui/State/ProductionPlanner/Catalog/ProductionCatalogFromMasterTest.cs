using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Game.ProductionPlan;
using Newtonsoft.Json;
using Server.Event.EventReceive.ProductionPlan;
using Client.Tests.Ui.State.Recipe.Source;
using Client.Ui.State.ProductionPlanner.Catalog;
using Core.Master;
using Core.Item.Interface;
using Game.Block.Interface.MachineUpgrade;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;

namespace Client.Tests.Ui.State.ProductionPlanner.Catalog
{
    public class ProductionCatalogFromMasterTest
    {
        private static readonly Guid TestElectricMachine = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private static readonly Guid TestElectricMiner = Guid.Parse("00000000-0000-0000-0000-000000000006");
        private static readonly Guid Recipe1 = Guid.Parse("bd3d4d7d-9c3b-4ae1-875b-950327eedd9d");
        private static readonly Guid Item1 = Guid.Parse("00000000-0000-0000-1234-000000000001");
        private static readonly Guid Item3 = Guid.Parse("00000000-0000-0000-1234-000000000003");
        private static readonly Guid FastBelt = Guid.Parse("7b3e1a10-0001-4000-8000-000000000013");
        private static readonly Guid BeltConveyorSplitter = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
        private FakeGameUnlockStateData _unlock;
        private ServiceProvider _services;

        [SetUp]
        public void SetUp()
        {
            // テスト用Modの全解放を再現
            // Simulate all unlocks in the test mod.
            (_, _services) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _unlock = new FakeGameUnlockStateData();
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data) _unlock.SetBlock(block.BlockGuid, true);
            foreach (var itemId in MasterHolder.ItemMaster.GetItemAllIds()) _unlock.SetItem(itemId, true);
            foreach (var recipe in MasterHolder.MachineRecipesMaster.MachineRecipes.Data) _unlock.SetMachineRecipe(recipe.MachineRecipeGuid, true);
        }

        private ProductionCatalog BuildCatalog() => ProductionCatalogFromMaster.Build(_unlock, 3, _services.GetService<ILevelInheritanceCraftCapLookup>(), _services.GetService<IItemStackLevelLookup>());

        [Test]
        public void 製作上限の解放で対応する継承素材が候補になる()
        {
            var target = MaterialKey.Item(MasterHolder.ItemMaster.GetItemGuid(ForUnitTestLevelInheritanceIds.CappedTarget(2)));
            var input = MaterialKey.Item(MasterHolder.ItemMaster.GetItemGuid(ForUnitTestLevelInheritanceIds.Source(2)));
            Assert.IsEmpty(BuildCatalog().RecipesProducing(target));
            _services.GetService<ILevelInheritanceCraftCapUnlocker>().ApplyUnlockLevelInheritanceCraftLevelAction(MasterHolder.ResearchMaster.GetResearch(ForUnitTestLevelInheritanceIds.CraftCapResearchGuid).ClearedActions.items[0]);
            var catalog = BuildCatalog();
            Assert.IsTrue(catalog.CanBeTarget(target.Guid));
            var recipe = catalog.RecipesProducing(target).Single(row => row.InputPerCraft(input) > 0d);
            Assert.IsTrue(0d < recipe.InputPerCraft(input));
            var legacy = new PlanStandardProcessSetting(target, new ManualRecipeChoice(ForUnitTestLevelInheritanceIds.CappedInheritRecipeGuid), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            Assert.AreEqual(recipe.RecipeGuid, ((RecipeProcess)ProcessResolver.Resolve(catalog, legacy)).Recipe.RecipeGuid);
        }

        [Test]
        public void 継承レベルの共通副産物から上位を選んでも保存復元で切り替わらない()
        {
            _services.GetService<ILevelInheritanceCraftCapUnlocker>().ApplyUnlockLevelInheritanceCraftLevelAction(MasterHolder.ResearchMaster.GetResearch(ForUnitTestLevelInheritanceIds.CraftCapResearchGuid).ClearedActions.items[0]);
            var catalog = BuildCatalog();
            var levelOne = Variant(catalog, 1);
            var levelTwo = Variant(catalog, 2);
            Assert.AreEqual(ForUnitTestLevelInheritanceIds.CappedInheritRecipeGuid, levelOne.RecipeGuid);
            Assert.AreNotEqual(levelOne.RecipeGuid, levelTwo.RecipeGuid);
            var common = MaterialKey.Fluid(Item1);
            var choices = WithCommonOutput(catalog, levelOne, levelTwo);
            var candidates = ProcessResolver.ListCandidates(choices, common).Cast<RecipeProcess>().ToArray();
            Assert.AreEqual(2, candidates.Length);
            Assert.IsFalse(candidates[0].SameChoiceAs(candidates[1]));
            var second = candidates.Single(candidate => candidate.Recipe.RecipeGuid == levelTwo.RecipeGuid);

            var setting = new PlanStandardProcessSetting(common, new ManualRecipeChoice(second.Recipe.RecipeGuid), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var plan = new ProductionPlanSnapshot(Guid.NewGuid(), "test", Array.Empty<PlanTarget>(), AutoBeltChoice.Instance, new[] { setting }, Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());
            var save = JsonConvert.SerializeObject(ProductionPlanWireWriter.ToWire(plan).ToJson());
            var wire = ProductionPlanMessagePack.FromJson(JsonConvert.DeserializeObject<ProductionPlanJsonObject>(save));
            var restored = ProductionPlanSnapshotConverter.FromWire(new[] { wire }).Single();
            var rebuilt = BuildCatalog();
            var resolved = (RecipeProcess)ProcessResolver.Resolve(WithCommonOutput(rebuilt, Variant(rebuilt, 1), Variant(rebuilt, 2)), restored.GetStandardProcessSetting(common));
            Assert.IsTrue(resolved.SameChoiceAs(second));
            Assert.Greater(resolved.Recipe.InputPerCraft(InputAt(2)), 0d);
            Assert.AreEqual(0d, resolved.Recipe.InputPerCraft(InputAt(1)));

            #region Internal

            ProductionRecipe Variant(ProductionCatalog source, int level)
            {
                var target = MaterialKey.Item(MasterHolder.ItemMaster.GetItemGuid(ForUnitTestLevelInheritanceIds.CappedTarget(level)));
                return source.RecipesProducing(target).Single(recipe => recipe.InputPerCraft(InputAt(level)) > 0d);
            }

            MaterialKey InputAt(int level) => MaterialKey.Item(MasterHolder.ItemMaster.GetItemGuid(ForUnitTestLevelInheritanceIds.Source(level)));

            ProductionCatalog WithCommonOutput(ProductionCatalog source, ProductionRecipe first, ProductionRecipe secondLevel)
            {
                // 実マスタから生成したレベル別IDを、副産物を共通にした2候補へ移す
                // Use the level IDs generated from master data in two candidates with a shared by-product.
                var recipes = new[] { WithOutput(first, 1), WithOutput(secondLevel, 2) };
                return new ProductionCatalog(recipes, Array.Empty<ProductionSource>(), source.Belts, source.Modules, source.ModuleStackLimit, Array.Empty<Guid>());
            }

            ProductionRecipe WithOutput(ProductionRecipe recipe, int level) => new(recipe.RecipeGuid, recipe.Machine, recipe.Seconds,
                new[] { new MaterialAmount(InputAt(level), 1d) }, new[] { new MaterialAmount(common, 1d) });

            #endregion
        }

        [Test]
        public void 解放済みのレシピは1回あたりの量と機械の定格で入る()
        {
            var catalog = BuildCatalog();
            var recipe = catalog.RecipesProducing(MaterialKey.Item(Item3)).Single(r => r.RecipeGuid == Recipe1);
            Assert.AreEqual(1.5d, recipe.Seconds, 1e-9);
            Assert.AreEqual(3d, recipe.InputPerCraft(MaterialKey.Item(Item1)), 1e-9);
            Assert.AreEqual(1d, recipe.OutputPerCraft(MaterialKey.Item(Item3)), 1e-9);
            Assert.AreEqual(TestElectricMachine, recipe.Machine.BlockGuid);
            Assert.AreEqual(100d, ((ElectricPowerSpec)recipe.Machine.Power).Watts, 1e-9);
            Assert.AreEqual(4, recipe.Machine.ModuleSlotCount);
            Assert.AreEqual(3, catalog.ModuleStackLimit);
        }

        [Test]
        public void 未解放のレシピと未解放の機械のレシピは入らない()
        {
            _unlock.SetMachineRecipe(Recipe1, false);
            Assert.IsFalse(BuildCatalog().RecipesProducing(MaterialKey.Item(Item3)).Any(r => r.RecipeGuid == Recipe1), "レシピが未解放");

            _unlock.SetMachineRecipe(Recipe1, true);
            _unlock.SetBlock(TestElectricMachine, false);
            Assert.IsFalse(BuildCatalog().RecipesProducing(MaterialKey.Item(Item3)).Any(r => r.RecipeGuid == Recipe1), "機械が未解放");
        }

        [Test]
        public void 目標には品目と作り方の両方の解放が必要()
        {
            Assert.IsTrue(BuildCatalog().CanBeTarget(Item3));

            var itemId = MasterHolder.ItemMaster.GetItemId(Item3);
            _unlock.SetItem(itemId, false);
            Assert.IsFalse(BuildCatalog().CanBeTarget(Item3));

            _unlock.SetItem(itemId, true);
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data) _unlock.SetBlock(block.BlockGuid, false);
            Assert.IsFalse(BuildCatalog().CanBeTarget(Item3));
        }

        [TestCase(2d, true)]
        [TestCase(1d, false)]
        [TestCase(0.5d, false)]
        public void 自己入力のある素材は純増するときだけ候補と目標にできる(double outputAmount, bool canProduce)
        {
            // 同じ素材を消費するレシピしかない状態で、出力が入力を上回る場合だけ生産できる
            // With only one recipe consuming the same material, it can produce only when output exceeds input
            var machine = new ProductionMachine(TestElectricMachine, MasterHolder.BlockMaster.GetBlockId(TestElectricMachine), 0, NoPowerSpec.Instance, 0, false);
            var material = MaterialKey.Item(Item3);
            var recipe = new ProductionRecipe(Recipe1, machine, 1d, new[] { new MaterialAmount(material, 1d) }, new[] { new MaterialAmount(material, outputAmount) });
            var catalog = new ProductionCatalog(new[] { recipe }, Array.Empty<ProductionSource>(), Array.Empty<ProductionBelt>(), Array.Empty<ProductionModule>(), 3, new[] { Item3 });

            Assert.AreEqual(canProduce, catalog.RecipesProducing(material).Contains(recipe));
            Assert.AreEqual(canProduce, catalog.CanBeTarget(Item3));
        }

        [Test]
        public void 採掘機とポンプは毎分の取り方になる()
        {
            var catalog = BuildCatalog();
            Assert.IsTrue(catalog.TryGetSource(TestElectricMiner, MaterialKey.Item(Item1), out var miner));
            Assert.AreEqual(60d, miner.PerMinutePerMachine, 1e-9);
            var water = catalog.SourcesFor(MaterialKey.Fluid(Item1));
            Assert.IsTrue(water.Any(s => Math.Abs(s.PerMinutePerMachine - 150d) < 1e-9), "ポンプは 10/4 秒 = 150/分");
        }

        [Test]
        public void ベルトは直進1出口だけで既定は同点なら最速()
        {
            var catalog = BuildCatalog();
            Assert.IsFalse(catalog.TryGetBelt(BeltConveyorSplitter, out _), "分岐器は数えない");
            Assert.IsTrue(catalog.TryGetDefaultBelt(out var belt));
            Assert.AreEqual(FastBelt, belt.BlockGuid);
            Assert.AreEqual(600d, belt.ItemsPerMinute, 0d);
            Assert.IsTrue(catalog.TryGetBelt(Guid.Parse("00000000-0000-0000-0000-000000000003"), out var slowBelt));
            Assert.AreEqual(0.333333d * 60d, slowBelt.ItemsPerMinute, 1e-5d);
        }

        [Test]
        public void ブロックが1つも解放されていなければベルトの既定は無い()
        {
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data) _unlock.SetBlock(block.BlockGuid, false);
            var catalog = BuildCatalog();
            Assert.IsFalse(catalog.TryGetDefaultBelt(out _));
            Assert.AreEqual(0, catalog.Belts.Count);
        }
    }
}
