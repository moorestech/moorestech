using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.State.Recipe.Source;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.V8
{
    /// <summary>
    /// v8 実マスタ全解放で、ゼオライト・銅板・金属シリコンの使用済み品が再生に回り新規が 0 になることを確かめる
    /// With the real v8 master fully unlocked, checks spent zeolite, copper plate and metal silicon inputs go to regeneration and new production is 0
    /// </summary>
    [Explicit("v8 の実マスタを読む確認。MOORES_PP_V8_SERVER_DIR を設定して手で流す")]
    public class ProductionPlanV8RegenerationTest
    {
        private const string ServerDirVariable = "MOORES_PP_V8_SERVER_DIR";
        private static readonly MaterialKey OxygenTank = MaterialKey.Item(Guid.Parse("019e06db-bdad-745a-af33-fc1a063a2c5c"));
        private static readonly MaterialKey Zeolite = MaterialKey.Item(Guid.Parse("019e06dc-7e71-755a-b346-7a6d8089d28b"));
        private static readonly MaterialKey GrapheneSheet = MaterialKey.Item(Guid.Parse("01a16297-4724-73b9-82c3-2e77120be77d"));
        private static readonly MaterialKey CopperPlate = MaterialKey.Item(Guid.Parse("019e0a92-1907-707a-8625-630d86a076ee"));
        private static readonly Guid ZeoliteCoalRegen = Guid.Parse("019e071b-b53c-747b-af55-da721506c90f");
        private static readonly Guid CopperRegen = Guid.Parse("01a167e9-21ee-7339-b7b6-351ad1775730");
        private static readonly MaterialKey SiliconDieLv1 = MaterialKey.Item(Guid.Parse("019e3c26-9808-765d-ace7-ea1845a7e072"));
        private static readonly MaterialKey MetalSilicon = MaterialKey.Item(Guid.Parse("019e3c14-9157-75df-be7c-ed1e41ad212a"));
        private static readonly MaterialKey FailedWafer = MaterialKey.Item(Guid.Parse("019e3ec7-f417-751f-9d89-2490baa12a36"));
        private static readonly MaterialKey FailedDie = MaterialKey.Item(Guid.Parse("019e3ec8-189d-7391-8ea2-45e69b3c21bb"));
        private static readonly Guid FailedWaferRegen = Guid.Parse("01a17349-9327-763a-9219-5a24a98c75fe");
        private static readonly Guid FailedDieRegen = Guid.Parse("01a17349-9327-763a-9219-5a25906aa6ff");

        [TearDown]
        public void RestoreTestMaster()
        {
            // 後続のテストが forUnitTest のマスタを前提にするので戻す
            // Later tests assume the forUnitTest master, so restore it
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [Test]
        public void v8のゼオライトと銅板は使用済みを再生に回す()
        {
            var catalog = LoadV8Catalog();

            // 酸素タンク毎分 6: 使用済みゼオライト 12 個を石炭版の再生（15 秒 5 個）で 2.4 回。木炭版の再生レシピもあるが再生工程は 1 つ（ADR 追補）
            // Oxygen tank 6/min: 12 spent zeolite through the coal regen (5 per 15 s) at 2.4 crafts; the charcoal regen exists too but only one process runs (ADR addendum)
            var oxygen = ProductionPlanCalculator.Calculate(catalog, Plan(OxygenTank, 6));
            Assert.AreEqual(DemandSolveStatus.Converged, oxygen.Status);
            var zeoliteRegen = oxygen.Processes.Single(p => p.IsRegeneration && p.Key.Material.Equals(Zeolite));
            Assert.AreEqual(ProcessKey.Regeneration(Zeolite, ZeoliteCoalRegen), zeoliteRegen.Key);
            Assert.AreEqual(12d, zeoliteRegen.ProducedPerMinute, 1e-9);
            Assert.IsTrue(oxygen.TryGetProcess(Zeolite, out var newZeolite));
            Assert.AreEqual(0d, newZeolite.ProducedPerMinute, 1e-9);

            // グラフェン毎分 10: 使用済み銅板 10 枚を電気炉 3 秒の再生で 10 回
            // Graphene 10/min: 10 spent copper plates through the 3 s electric-furnace regen at 10 crafts
            var graphene = ProductionPlanCalculator.Calculate(catalog, Plan(GrapheneSheet, 10));
            Assert.AreEqual(DemandSolveStatus.Converged, graphene.Status);
            var copperRegen = graphene.Processes.Single(p => p.IsRegeneration && p.Key.Material.Equals(CopperPlate));
            Assert.AreEqual(ProcessKey.Regeneration(CopperPlate, CopperRegen), copperRegen.Key);
            Assert.AreEqual(10d, copperRegen.ProducedPerMinute, 1e-9);
            Assert.AreEqual(10d * 61d / 1200d, copperRegen.MachineCount, 1e-9);
            Assert.IsTrue(graphene.TryGetProcess(CopperPlate, out var newCopper));
            Assert.AreEqual(0d, newCopper.ProducedPerMinute, 1e-9);
        }

        [Test]
        public void v8のシリコンは失敗ウェハの再生だけで足り失敗ダイは全部余る()
        {
            var catalog = LoadV8Catalog();

            // シリコンダイLv1 毎分 300: 完成パターンウェハ 1 枚を切る。金属シリコンの需要 10、失敗ウェハは露光 3 段で 3 枚、失敗ダイは 300 個
            // Silicon die Lv1 300/min: cut one finished pattern wafer; metal silicon demand 10, three exposure steps give 3 failed wafers, and 300 failed dies
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(SiliconDieLv1, 300));
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);

            // 候補順で先の失敗ウェハ（1 枚→5 個、4 秒）が 2 回で需要 10 を満たし、失敗ダイ（60 個→1 個）は回らない
            // The failed wafer regen comes first (1 -> 5, 4 s) and covers the 10 in 2 crafts, so the failed die regen (60 -> 1) never runs
            Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(MetalSilicon, FailedWaferRegen), out var waferRegen));
            Assert.AreEqual(10d, waferRegen.ProducedPerMinute, 1e-9);
            Assert.AreEqual(2d * 81d / 1200d, waferRegen.MachineCount, 1e-9);
            Assert.IsFalse(result.TryGetProcess(ProcessKey.Regeneration(MetalSilicon, FailedDieRegen), out _), "需要が残らないので失敗ダイの再生工程は出ない");
            Assert.IsTrue(result.TryGetProcess(MetalSilicon, out var newSilicon));
            Assert.AreEqual(0d, newSilicon.ProducedPerMinute, 1e-9);

            // 余りは失敗ウェハ 1 枚と失敗ダイ 300 個
            // Leftovers: 1 failed wafer and all 300 failed dies
            Assert.IsTrue(result.TryGetProcess(FailedWafer, out var wafer));
            Assert.AreEqual(1d, wafer.SurplusPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(FailedDie, out var die));
            Assert.AreEqual(300d, die.SurplusPerMinute, 1e-9);
        }

        private static ProductionCatalog LoadV8Catalog()
        {
            // マスタの場所が無ければ失敗させる（黙って通すと確認したことにならない）
            // Fail when the master location is missing (passing silently would not be a check)
            var serverDir = Environment.GetEnvironmentVariable(ServerDirVariable);
            if (string.IsNullOrEmpty(serverDir)) Assert.Fail($"{ServerDirVariable} is not set; point it at <master pin worktree>/server_v8");
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(serverDir));
            var unlock = new FakeGameUnlockStateData();
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data) unlock.SetBlock(block.BlockGuid, true);
            foreach (var itemId in MasterHolder.ItemMaster.GetItemAllIds()) unlock.SetItem(itemId, true);
            foreach (var recipe in MasterHolder.MachineRecipesMaster.MachineRecipes.Data) unlock.SetMachineRecipe(recipe.MachineRecipeGuid, true);
            return ProductionCatalogFromMaster.Build(unlock, 1, new FixedCraftCapLookup(), new Client.Tests.Ui.State.ItemMove.FixedMaxStackLookup(64));
        }

        private static ProductionPlanSnapshot Plan(MaterialKey target, double perMinute)
            => new(Guid.NewGuid(), "v8", new[] { new PlanTarget(target.Guid, perMinute) }, AutoBeltChoice.Instance, Array.Empty<PlanStandardProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());
    }
}
