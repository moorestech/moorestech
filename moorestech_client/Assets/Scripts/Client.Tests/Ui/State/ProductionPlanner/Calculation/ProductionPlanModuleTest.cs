using System;
using System.Linq;
using System.IO;
using Newtonsoft.Json.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    public class ProductionPlanModuleTest
    {
        private ProductionModule _speed;
        private ProductionModule _productivity;
        private ProductionModule _quality;

        [SetUp]
        public void SetUp()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _speed = ModuleNamed("TestSpeedModule");
            _productivity = ModuleNamed("TestProductivityModule");
            _quality = ModuleNamed("TestQualityModule");

            #region Internal

            ProductionModule ModuleNamed(string name)
            {
                var master = MasterHolder.ItemMaster.Items.Modules.Single(m => m.Name == name);
                return new ProductionModule(MasterHolder.ItemMaster.GetItemId(master.ItemGuid), master, 1);
            }

            #endregion
        }

        [TestCase("TestElectricMiner", 0.16d, 1, 400d, 1d)]
        [TestCase("GearMiner", 11d, 1, 60d, 11d)]
        [TestCase("ElectricPump", 6d, 5, 50d, 2d)]
        [TestCase("GearPump", 9d, 1, 60d, 9d)]
        public void 採取設定の実機能力で整数台数を確定する(string blockName, double seconds, int amount, double demand, double expected)
        {
            // 実マスタのコピーで採取条件だけを変え、製品と同じ経路で取り方を読む
            // Change only the extraction settings in a copy of the mod, then use the production reader.
            var path = Path.Combine(TestModDirectory.ForUnitTestModDirectory, "mods", "forUnitTest", "master", "blocks.json");
            var json = JObject.Parse(File.ReadAllText(path));
            var block = json["data"].Single(row => (string)row["name"] == blockName);
            var param = block["blockParam"];
            if (param["mineSettings"] is JArray mining)
            {
                mining[0]["time"] = seconds;
            }
            else
            {
                var fluid = param["generateFluid"][0];
                fluid["generateTime"] = seconds;
                fluid["amount"] = amount;
            }

            var master = new BlockMaster(json).Blocks.Data.Single(row => row.Name == blockName);
            var source = ProductionBlockSpecReader.ReadSources(master).Single();
            var count = ProcessMachineMath.MachineCount(new SourceProcess(source), demand, ProcessModifiers.None);
            Assert.AreEqual(expected, ProcessMachineMath.Ceiling(count));
        }

        [Test]
        public void 上限を超える加工時間でも実機と計画の加工周期が巻き戻らない()
        {
            const double seconds = 220000000d;
            var recipe = BuildRecipe(SmeltRecipe, Furnace, seconds, Array.Empty<MaterialAmount>(), new[] { Amount(Ingot, 1) });
            Assert.AreEqual(uint.MaxValue, global::Game.Block.Blocks.Machine.Module.MachineModuleEffect.ProcessingTicks(seconds, 1f));
            Assert.AreEqual(1d + uint.MaxValue, recipe.CycleTicks(1d));
            Assert.AreEqual(1200d / (1d + uint.MaxValue), recipe.PerMinutePerMachine(Ingot));
        }

        [Test]
        public void 速度モジュールは処理時間を縮め電力を増やす()
        {
            // 処理時間 1/1.5・電力 1.5 倍 → 炉 2.0125 台が 1.35 台（2 台）、電力 2 × 30 × 1.5
            // Time ×1/1.5 and power ×1.5 → furnace 2.0125 becomes 1.35 (2 machines), power 2 × 30 × 1.5
            var result = Calculate(_speed);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(1.35d, ingot.MachineCount, 1e-6);
            Assert.AreEqual(90d, ingot.Power.ElectricWatts, 1e-6);
        }

        [Test]
        public void 生産性モジュールはアイテムの出力を期待値で増やす()
        {
            // 追加出力の確率 1 で 1 回 4 個 → 7.5 回/分、処理時間 1.5 倍 → 1.50625 台。粉の需要は半分の 7.5
            // Extra-output chance 1 gives 4 per craft → 7.5 crafts/min, time ×1.5 → 1.50625 machines; dust demand halves to 7.5
            var result = Calculate(_productivity);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(1.50625d, ingot.MachineCount, 1e-6);
            Assert.IsTrue(result.TryGetProcess(Dust, out var dust));
            Assert.AreEqual(7.5d, dust.DemandPerMinute, 1e-6);
        }

        [TestCase(false, 1d)]
        [TestCase(true, 2d)]
        public void 速度モジュール装着時も複数個生産の定格直上で台数と電力が増える(bool above, double requiredCount)
        {
            // 12tickの加工を速度モジュールで8tickに短縮し、開始tick込みで400個/分
            // The speed module cuts 12 processing ticks to eight, giving 400/min with the start tick.
            var recipe = BuildRecipe(SmeltRecipe, Furnace, 0.6d, new[] { Amount(Ore, 1) }, new[] { Amount(Ingot, 3) });
            var sources = new[] { new ProductionSource(Miner, Ore, 60) };
            var catalog = new ProductionCatalog(new[] { recipe }, sources, Array.Empty<ProductionBelt>(), new[] { _speed }, 1, Array.Empty<Guid>());
            var setting = new PlanStandardProcessSetting(Ingot, AutoMachineChoice.Instance, new[] { _speed.ItemGuid }, ProcessEndpoint.Produce);
            var demand = above ? BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(400d) + 1) : 400d;
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(Ingot, demand) }, new[] { setting }));

            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(requiredCount, ingot.MachineCountCeiling);
            Assert.AreEqual(requiredCount * 45d, ingot.Power.ElectricWatts, 1e-9);
        }

        [Test]
        public void 空の枠はログを出さず効果も無い()
        {
            // 枠 0 が空・枠 1 が速度モジュールなら、速度モジュール 1 つと同じ台数
            // Slot 0 empty and slot 1 a speed module gives the same count as one speed module
            var result = Calculate(_speed, new[] { Guid.Empty, _speed.ItemGuid });
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(1.35d, ingot.MachineCount, 1e-6);
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void 枠より多いモジュールは枠の数に切り詰め全部空なら既定の空の列にする()
        {
            // 炉は 2 枠。3 つ渡すと 2 つに切り、空の枠だけなら空の列（PlanStandardProcessSetting.IsDefault になる）
            // The furnace has 2 slots; three become two, and empty-only becomes the empty list (PlanStandardProcessSetting.IsDefault)
            var catalog = CatalogWith(_speed);
            Assert.AreEqual(2, ProcessMachineMath.FitModules(new[] { _speed.ItemGuid, _speed.ItemGuid, _speed.ItemGuid }, Furnace.ModuleSlotCount, Furnace.AllowQualityModule, catalog).Count);
            CollectionAssert.IsEmpty(ProcessMachineMath.FitModules(new[] { Guid.NewGuid(), Guid.Empty }, Furnace.ModuleSlotCount, Furnace.AllowQualityModule, catalog));
            Assert.IsTrue(new PlanStandardProcessSetting(Ingot, AutoMachineChoice.Instance, new[] { Guid.Empty, Guid.Empty }, ProcessEndpoint.Produce).IsDefault);
        }

        [Test]
        public void 候補と自動選択は枠数と品質条件に合うモジュールだけを引き継ぐ()
        {
            var source = OreChain();
            var recipes = source.RecipesProducing(Dust).Concat(source.RecipesProducing(Ingot)).ToList();
            var catalog = new ProductionCatalog(recipes, source.SourcesFor(Ore), source.Belts, new[] { _speed, _quality }, 9, Array.Empty<Guid>());
            var modules = new[] { _speed.ItemGuid, _quality.ItemGuid, _speed.ItemGuid };
            var setting = new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(SmeltRecipe), modules, ProcessEndpoint.Produce);
            var plan = Plan(new[] { Target(Ingot, 30) }, new[] { setting });
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            var context = new Client.Ui.State.ProductionPlanner.ViewModel.PlanContext(plan, result, catalog, ProcessKey.Standard(Ingot), false);
            Assert.IsTrue(new Client.Ui.State.ProductionPlanner.ViewModel.Side.ProcessSettingsBuilder().TryBuildStandard(context, out var settings));
            var expected = new[] { _speed.ItemGuid, Guid.Empty };
            CollectionAssert.AreEqual(expected, settings.AutoFittedModules);
            var manual = settings.Candidates.Single(row => row.IsSelected);
            CollectionAssert.AreEqual(expected, manual.FittedModules);
            Assert.AreEqual(1.35d, manual.MachineCount, 1e-6);
            Assert.AreEqual(manual.MachineCount, settings.AutoMachineCount);
        }

        [Test]
        public void 同じレシピの残った目標に装着を引き継ぐ()
        {
            var source = WetSmeltWithSlag();
            var catalog = new ProductionCatalog(source.RecipesProducing(Ingot), source.SourcesFor(Water), source.Belts,
                new[] { _speed }, 1, Array.Empty<Guid>());
            var setting = new PlanStandardProcessSetting(Ingot, AutoMachineChoice.Instance, new[] { _speed.ItemGuid }, ProcessEndpoint.Produce);
            var before = Plan(new[] { Target(Ingot, 30), Target(Slag, 20) }, new[] { setting });
            var edited = ProductionPlanMachineEdit.TransferRecipeModules(catalog, before, ProductionPlanEditing.RemoveTarget(before, Ingot.Guid));
            Assert.AreEqual(_speed.ItemGuid, edited.GetStandardProcessSetting(Slag).ModuleItemGuids.First());
            Assert.IsEmpty(edited.GetStandardProcessSetting(Ingot).ModuleItemGuids);
        }

        private ProductionPlanResult Calculate(ProductionModule module) => Calculate(module, new[] { module.ItemGuid });

        private ProductionPlanResult Calculate(ProductionModule module, Guid[] slots)
        {
            var catalog = CatalogWith(module);
            var setting = new PlanStandardProcessSetting(Ingot, AutoMachineChoice.Instance, slots, ProcessEndpoint.Produce);
            return ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(Ingot, 30) }, new[] { setting }));
        }

        private static ProductionCatalog CatalogWith(ProductionModule module)
        {
            var source = OreChain();
            return new ProductionCatalog(source.RecipesProducing(Dust).Concat(source.RecipesProducing(Ingot)).ToList(), source.SourcesFor(Ore), source.Belts, new[] { module }, 1, new System.Collections.Generic.HashSet<Guid>());
        }

    }
}
