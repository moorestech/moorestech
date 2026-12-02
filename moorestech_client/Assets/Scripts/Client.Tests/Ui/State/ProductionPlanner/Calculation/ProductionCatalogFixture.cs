using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using Core.Master;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 計算エンジンのテスト用に手で組む生産カタログ
    /// Hand-built production catalogs for calculation-engine tests
    /// </summary>
    public static class ProductionCatalogFixture
    {
        public static readonly MaterialKey Ore = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a001"));
        public static readonly MaterialKey Dust = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a002"));
        public static readonly MaterialKey Ingot = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a003"));
        public static readonly MaterialKey Slag = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a004"));
        public static readonly MaterialKey Water = MaterialKey.Fluid(Guid.Parse("00000000-0000-0000-0000-00000000a005"));
        public static readonly MaterialKey EmptyTank = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a006"));
        public static readonly MaterialKey FullTank = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a007"));
        public static readonly MaterialKey Oxygen = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a008"));
        public static readonly MaterialKey Graphene = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a009"));
        public static readonly MaterialKey SpentIngot = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00a"));
        public static readonly MaterialKey Silicon = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00b"));
        public static readonly MaterialKey Wafer = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00c"));
        public static readonly MaterialKey FailedWafer = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00d"));
        public static readonly MaterialKey LayeredWafer = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00e"));
        public static readonly MaterialKey FailedDie = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00f"));

        public static readonly ProductionMachine Miner = Machine(1, 0, new ElectricPowerSpec(50), 0);
        public static readonly ProductionMachine Crusher = Machine(2, 0, new ElectricPowerSpec(40), 0);
        public static readonly ProductionMachine Furnace = Machine(3, 0, new ElectricPowerSpec(30), 2);
        public static readonly ProductionMachine NewFurnace = Machine(4, 5, new GearPowerSpec(10, 100), 2);
        public static readonly ProductionMachine Pump = Machine(5, 0, NoPowerSpec.Instance, 0);

        public static readonly Guid CrushRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b001");
        public static readonly Guid SmeltRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b002");
        public static readonly Guid NewSmeltRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b003");
        public static readonly Guid NewSmeltFastRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b004");
        public static readonly Guid WetSmeltRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b005");
        public static readonly Guid RegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b031");
        public static readonly Guid SplitRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b041");
        public static readonly Guid SiliconRegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b051");
        public static readonly Guid SiliconFromDieRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b052");
        public static readonly Guid FailedFromWaferRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b054");

        // 採掘 60/分 → 粉砕 4 秒 1 鉱石→2 粉 → 精錬 8 秒 1 粉→2 インゴット
        // Mining 60/min → crushing 4 s 1 ore→2 dust → smelting 8 s 1 dust→2 ingot
        public static ProductionCatalog OreChain()
        {
            var recipes = new List<ProductionRecipe>
            {
                BuildRecipe(CrushRecipe, Crusher, 4, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 2) }),
                BuildRecipe(SmeltRecipe, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
            };
            return BuildCatalog(recipes, new[] { new ProductionSource(Miner, Ore, 60) });
        }

        // 新しい炉（sortPriority 5）に、同じインゴットを作る遅いレシピと速いレシピがある
        // The newer furnace (sortPriority 5) has a slow and a fast recipe for the same ingot
        public static ProductionCatalog OreChainWithNewFurnace()
        {
            var recipes = new List<ProductionRecipe>
            {
                BuildRecipe(CrushRecipe, Crusher, 4, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 2) }),
                BuildRecipe(SmeltRecipe, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
                BuildRecipe(NewSmeltRecipe, NewFurnace, 6, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
                BuildRecipe(NewSmeltFastRecipe, NewFurnace, 3, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
            };
            return BuildCatalog(recipes, new[] { new ProductionSource(Miner, Ore, 60) });
        }

        // 精錬が鉱滓を副産物に出し、水（液体）も使う。鉱滓は鉱石からも直接作れる（30/分で精錬より速く自動で選ばれる）
        // Smelting yields slag as a by-product and uses water (a fluid); slag can also be made from ore (30/min, auto-picked over smelting)
        public static ProductionCatalog WetSmeltWithSlag()
        {
            var recipes = new List<ProductionRecipe>
            {
                BuildRecipe(CrushRecipe, Crusher, 4, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 2) }),
                BuildRecipe(WetSmeltRecipe, Furnace, 8, new[] { Amount(Dust, 1), Amount(Water, 100) }, new[] { Amount(Ingot, 2), Amount(Slag, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b006"), Crusher, 2, new[] { Amount(Ore, 1) }, new[] { Amount(Slag, 1) }),
            };
            return BuildCatalog(recipes, new[] { new ProductionSource(Miner, Ore, 60), new ProductionSource(Pump, Water, 600) });
        }

        // 空タンク→満タン→（酸素＋空タンク）の往復（空タンクは酸素の副産物で賄える）
        // Empty tank → full tank → (oxygen + empty tank) round trip; empty tanks are covered by the oxygen by-product
        public static ProductionCatalog TankCycle()
        {
            var recipes = new List<ProductionRecipe>
            {
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b011"), Crusher, 2, new[] { Amount(EmptyTank, 1) }, new[] { Amount(FullTank, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b012"), Furnace, 2, new[] { Amount(FullTank, 1) }, new[] { Amount(Oxygen, 1), Amount(EmptyTank, 1) }),
            };
            return BuildCatalog(recipes, Array.Empty<ProductionSource>());
        }

        // 鉱石チェーンに、インゴットを食って使用済みを出す工程と、新しい炉の再生（使用済み→インゴット）を足す（v8 の銅板と電気炉の形）
        // The ore chain plus a process that eats ingots and yields spent ones, and a newer-furnace regen (spent → ingot), like v8 copper plates
        public static ProductionCatalog RegenCycle()
        {
            var recipes = new List<ProductionRecipe>
            {
                BuildRecipe(CrushRecipe, Crusher, 4, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 2) }),
                BuildRecipe(SmeltRecipe, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b032"), Crusher, 4, new[] { Amount(Ingot, 1) }, new[] { Amount(Graphene, 1), Amount(SpentIngot, 1) }),
                BuildRecipe(RegenRecipe, NewFurnace, 2, new[] { Amount(SpentIngot, 1) }, new[] { Amount(Ingot, 1) }),
            };
            return BuildCatalog(recipes, new[] { new ProductionSource(Miner, Ore, 60) });
        }

        // 部分解放の再生（v8 の金属シリコンの形）。失敗ウェハは作り方の無い 2 層ウェハからも作れるが、自動が選ぶのはシリコンを食うウェハの経路
        // Partial-unlock regen (like v8 metal silicon): failed wafers could come from a no-way layered wafer, but auto picks the silicon-eating wafer route
        public static ProductionCatalog PartialRegen()
        {
            var recipes = new List<ProductionRecipe>
            {
                BuildRecipe(SiliconRegenRecipe, NewFurnace, 4, new[] { Amount(FailedWafer, 1) }, new[] { Amount(Silicon, 5) }),
                BuildRecipe(SiliconFromDieRecipe, Crusher, 4, new[] { Amount(FailedDie, 1) }, new[] { Amount(Silicon, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b053"), Furnace, 8, new[] { Amount(Silicon, 10) }, new[] { Amount(Wafer, 1) }),
                BuildRecipe(FailedFromWaferRecipe, NewFurnace, 10, new[] { Amount(Wafer, 1) }, new[] { Amount(FailedWafer, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b055"), Crusher, 15, new[] { Amount(LayeredWafer, 1) }, new[] { Amount(FailedWafer, 1) }),
            };
            return BuildCatalog(recipes, new[] { new ProductionSource(Miner, FailedDie, 60) });
        }

        // 1 回で粉と鉱滓を 1 つずつ出す分離（v8 の精密切断機の形）
        // A splitter yielding one dust and one slag per craft (like v8's precision cutter)
        public static ProductionCatalog Splitter()
        {
            var recipes = new List<ProductionRecipe>
            {
                BuildRecipe(SplitRecipe, Crusher, 2, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 1), Amount(Slag, 1) }),
            };
            return BuildCatalog(recipes, new[] { new ProductionSource(Miner, Ore, 60) });
        }

        // 粉とインゴットが互いを 1:1 で要求し合い、需要が際限なく増える
        // Dust and ingot each require the other 1:1, so demand grows without bound
        public static ProductionCatalog DivergentCycle()
        {
            var recipes = new List<ProductionRecipe>
            {
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b021"), Crusher, 1, new[] { Amount(Ingot, 1) }, new[] { Amount(Dust, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b022"), Furnace, 1, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 1) }),
            };
            return BuildCatalog(recipes, Array.Empty<ProductionSource>());
        }

        public static ProductionBelt Belt(int id, int sortPriority, double itemsPerMinute)
        {
            return new ProductionBelt(Guid.Parse($"00000000-0000-0000-0000-0000000c{id:D4}"), new BlockId(100 + id), sortPriority, itemsPerMinute);
        }

        public static ProductionCatalog WithBelts(ProductionCatalog source, IReadOnlyList<ProductionRecipe> recipes, IReadOnlyList<ProductionSource> sources, IReadOnlyList<ProductionBelt> belts)
        {
            return new ProductionCatalog(recipes, sources, belts, source.Modules, source.ModuleStackLimit, new HashSet<Guid>());
        }

        public static ProductionRecipe BuildRecipe(Guid guid, ProductionMachine machine, double seconds, MaterialAmount[] inputs, MaterialAmount[] outputs)
        {
            return new ProductionRecipe(guid, machine, seconds, inputs, outputs);
        }

        public static MaterialAmount Amount(MaterialKey material, double amount) => new(material, amount);

        public static ProductionCatalog BuildCatalog(IReadOnlyList<ProductionRecipe> recipes, IReadOnlyList<ProductionSource> sources)
        {
            return new ProductionCatalog(recipes, sources, new[] { Belt(1, 0, 120) }, Array.Empty<ProductionModule>(), 1, new HashSet<Guid>());
        }

        public static ProductionPlanSnapshot Plan(IReadOnlyList<PlanTarget> targets, IReadOnlyList<PlanProcessSetting> processes)
        {
            return new ProductionPlanSnapshot(Guid.Parse("00000000-0000-0000-0000-00000000d001"), "test", targets, AutoBeltChoice.Instance, processes, Array.Empty<PlanNodePosition>());
        }

        public static PlanTarget Target(MaterialKey item, double perMinute) => new(item.Guid, perMinute);

        private static ProductionMachine Machine(int id, int sortPriority, MachinePowerSpec power, int slots)
        {
            return new ProductionMachine(Guid.Parse($"00000000-0000-0000-0000-0000000e{id:D4}"), new BlockId(id), sortPriority, power, slots, false);
        }
    }
}
