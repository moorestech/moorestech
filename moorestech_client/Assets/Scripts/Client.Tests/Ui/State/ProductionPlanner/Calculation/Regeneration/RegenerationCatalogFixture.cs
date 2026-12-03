using System;
using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration
{
    /// <summary>
    /// v8のゼオライトと金属シリコンを模す
    /// Models v8 zeolite and metal silicon.
    /// </summary>
    public static class RegenerationCatalogFixture
    {
        public static readonly MaterialKey AirTank = Item("00000000-0000-0000-0000-00000000a101");
        public static readonly MaterialKey OxygenTank = Item("00000000-0000-0000-0000-00000000a102");
        public static readonly MaterialKey Zeolite = Item("00000000-0000-0000-0000-00000000a103");
        public static readonly MaterialKey SpentZeolite = Item("00000000-0000-0000-0000-00000000a104");
        public static readonly MaterialKey Stone = Item("00000000-0000-0000-0000-00000000a105");
        public static readonly MaterialKey Coal = Item("00000000-0000-0000-0000-00000000a106");
        public static readonly MaterialKey Sand = Item("00000000-0000-0000-0000-00000000a107");
        public static readonly MaterialKey PolySilicon = Item("00000000-0000-0000-0000-00000000a108");
        public static readonly MaterialKey BlankWafer = Item("00000000-0000-0000-0000-00000000a109");
        public static readonly MaterialKey ExposedChip = Item("00000000-0000-0000-0000-00000000a10a");
        public static readonly MaterialKey RejectedWafer = Item("00000000-0000-0000-0000-00000000a10b");
        public static readonly MaterialKey CutDie = Item("00000000-0000-0000-0000-00000000a10c");
        public static readonly MaterialKey RejectedDie = Item("00000000-0000-0000-0000-00000000a10d");
        public static readonly MaterialKey Charcoal = Item("00000000-0000-0000-0000-00000000a10e");

        public static readonly Guid OxygenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b101");
        public static readonly Guid ZeoliteNewRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b102");
        public static readonly Guid ZeoliteRegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b103");
        public static readonly Guid SiliconNewRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b104");
        public static readonly Guid WaferRegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b108");
        public static readonly Guid DieRegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b109");
        public static readonly Guid ZeoliteCharcoalRegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b10a");

        // 酸素1回でゼオライト2個が使用済みになる。再生は15秒で5個戻し（石炭1個）、新規は5秒で1個
        // One oxygen craft spends 2 zeolite; regen returns 5 in 15 s (1 coal), new makes 1 in 5 s
        public static ProductionCatalog ZeoliteLine()
        {
            return BuildCatalog(ZeoliteRecipes(), ZeoliteSources());
        }

        // 木炭版の再生（使用済み1＋木炭5→ゼオライト1、5秒）も足す。v8 と同じく候補の先頭は石炭版（毎分出力が多い）
        // Adds the charcoal regen (1 spent + 5 charcoal -> 1 zeolite, 5 s); as in v8 the coal regen leads (more output per minute)
        public static ProductionCatalog ZeoliteLineWithCharcoal()
        {
            var recipes = ZeoliteRecipes();
            recipes.Add(BuildRecipe(ZeoliteCharcoalRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 1), Amount(Charcoal, 5) }, new[] { Amount(Zeolite, 1) }));
            var sources = new List<ProductionSource>(ZeoliteSources()) { new(Miner, Charcoal, 60) };
            return BuildCatalog(recipes, sources);
        }

        // モジュールを選べるゼオライトの系列（再生の炉の枠は 2）
        // The zeolite line with selectable modules (the regen furnace has 2 slots)
        public static ProductionCatalog ZeoliteLineWith(IReadOnlyList<ProductionModule> modules)
        {
            return new ProductionCatalog(ZeoliteRecipes(), ZeoliteSources(), ZeoliteLine().Belts, modules, 1, new HashSet<Guid>());
        }

        public static ProductionPlanSnapshot PlanWith(IReadOnlyList<PlanTarget> targets, IReadOnlyList<PlanRegenerationSetting> regenerations)
        {
            return new ProductionPlanSnapshot(Guid.Parse("00000000-0000-0000-0000-00000000d002"), "regen", targets, AutoBeltChoice.Instance, Array.Empty<PlanStandardProcessSetting>(), regenerations, Array.Empty<PlanNodePosition>());
        }

        // 同じ系列で石炭の採掘元だけが無い（燃料が未解放の形）
        // The same line without a coal source (fuel still locked)
        public static ProductionCatalog ZeoliteLineWithoutCoalSource()
        {
            return BuildCatalog(ZeoliteRecipes(), new[] { new ProductionSource(Miner, AirTank, 60), new ProductionSource(Miner, Stone, 60) });
        }

        // 露光1回で失敗ウェハ1枚、切断1回で失敗ダイ300個。再生はウェハ1枚→シリコン8、ダイ60個→シリコン1。新規は砂2→シリコン1
        // One exposure yields 1 failed wafer, one cut 300 failed dies; regen: wafer 1 -> silicon 8, dies 60 -> silicon 1; new: sand 2 -> silicon 1
        public static ProductionCatalog SiliconLine()
        {
            var recipes = new List<ProductionRecipe>
            {
                BuildRecipe(SiliconNewRecipe, Furnace, 8, new[] { Amount(Sand, 2) }, new[] { Amount(PolySilicon, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b105"), Furnace, 8, new[] { Amount(PolySilicon, 10) }, new[] { Amount(BlankWafer, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b106"), NewFurnace, 10, new[] { Amount(BlankWafer, 1) }, new[] { Amount(ExposedChip, 1), Amount(RejectedWafer, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b107"), NewFurnace, 10, new[] { Amount(ExposedChip, 1) }, new[] { Amount(CutDie, 300), Amount(RejectedDie, 300) }),
                BuildRecipe(WaferRegenRecipe, Crusher, 4, new[] { Amount(RejectedWafer, 1) }, new[] { Amount(PolySilicon, 8) }),
                BuildRecipe(DieRegenRecipe, Crusher, 4, new[] { Amount(RejectedDie, 60) }, new[] { Amount(PolySilicon, 1) }),
            };
            return BuildCatalog(recipes, new[] { new ProductionSource(Miner, Sand, 60) });
        }

        private static List<ProductionRecipe> ZeoliteRecipes()
        {
            return new List<ProductionRecipe>
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(AirTank, 1), Amount(Zeolite, 2) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 2) }),
                BuildRecipe(ZeoliteNewRecipe, Furnace, 5, new[] { Amount(Stone, 1), Amount(Coal, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 15, new[] { Amount(SpentZeolite, 5), Amount(Coal, 1) }, new[] { Amount(Zeolite, 5) }),
            };
        }

        private static ProductionSource[] ZeoliteSources()
        {
            return new[] { new ProductionSource(Miner, AirTank, 60), new ProductionSource(Miner, Stone, 60), new ProductionSource(Miner, Coal, 60) };
        }

        internal static ProductionPlanResult WithRegeneratedWafers(int ordinary, int regenerated, int fuelPerCraft, MaterialAmount[] grapheneInputs, PlanTarget[] targets)
        {
            var recipes = SharedWaferRecipes(ordinary, fuelPerCraft).Concat(new[]
            {
                BuildRecipe(SplitRecipe, Crusher, 10, grapheneInputs, new[] { Amount(Graphene, 1), Amount(SpentIngot, 1) }),
                BuildRecipe(NewSmeltRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Ingot, 1) }),
                BuildRecipe(RegenRecipe, Furnace, 40, new[] { Amount(SpentIngot, 1) }, new[] { Amount(Ingot, 1), Amount(RejectedWafer, regenerated) }),
            }).ToArray();
            var catalog = BuildCatalog(recipes, new[] { new ProductionSource(Miner, Stone, 60) });
            return ProductionPlanCalculator.Calculate(catalog, Plan(targets, Array.Empty<PlanStandardProcessSetting>()));
        }

        internal static ProductionRecipe[] SharedWaferRecipes(int wafersPerTank, int wafersPerCraft)
        {
            // 空気タンクの副産物のウェハはゼオライト再生の補助原料にも石炭再生の回収原料にもなる
            // The air tank’s by-product wafer can fuel zeolite regeneration or supply coal regeneration.
            return new[]
            {
                BuildRecipe(OxygenRecipe, Crusher, 10, new[] { Amount(Zeolite, 1) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 1) }),
                BuildRecipe(DieRegenRecipe, Crusher, 5, new[] { Amount(Coal, 1) }, new[] { Amount(AirTank, 1), Amount(RejectedWafer, wafersPerTank) }),
                BuildRecipe(ZeoliteNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(SiliconNewRecipe, NewFurnace, 5, new[] { Amount(Stone, 1) }, new[] { Amount(Coal, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 4, new[] { Amount(SpentZeolite, 1), Amount(RejectedWafer, wafersPerCraft) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(WaferRegenRecipe, Furnace, 4, new[] { Amount(RejectedWafer, 1) }, new[] { Amount(Coal, 1) }),
            };
        }


        private static MaterialKey Item(string guid) => MaterialKey.Item(Guid.Parse(guid));
    }
}
