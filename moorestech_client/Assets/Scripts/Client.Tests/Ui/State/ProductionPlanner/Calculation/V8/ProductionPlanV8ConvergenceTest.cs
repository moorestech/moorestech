using System;
using System.Collections.Generic;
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
    /// v8 実マスタ全解放で、機械レシピの出力になる全品目を 10/分で解き、既定の自動選定で未収束が 0 件であることを確かめる
    /// With the real v8 master fully unlocked, solves every machine-recipe output at 10/min and checks the default auto selection never fails to converge
    /// </summary>
    [Explicit("v8 の実マスタを読む確認。MOORES_PP_V8_SERVER_DIR を設定して手で流す")]
    public class ProductionPlanV8ConvergenceTest
    {
        private const string ServerDirVariable = "MOORES_PP_V8_SERVER_DIR";

        [TearDown]
        public void RestoreTestMaster()
        {
            // 後続のテストが forUnitTest のマスタを前提にするので戻す
            // Later tests assume the forUnitTest master, so restore it
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [Test]
        public void v8全解放で全品目が既定の自動選定で収束する()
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
            var catalog = ProductionCatalogFromMaster.Build(unlock, 1, new FixedCraftCapLookup(), new Client.Tests.Ui.State.ItemMove.FixedMaxStackLookup(64));

            // 機械出力を品目ごとに計算
            // Solve separately for each machine output item.
            var outputs = MasterHolder.MachineRecipesMaster.MachineRecipes.Data.SelectMany(r => r.OutputItems).Select(o => o.ItemGuid).Distinct().ToList();
            var notConverged = new List<string>();
            foreach (var itemGuid in outputs)
            {
                var plan = new ProductionPlanSnapshot(Guid.NewGuid(), "v8", new[] { new PlanTarget(itemGuid, 10) }, AutoBeltChoice.Instance, Array.Empty<PlanStandardProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());
                if (ProductionPlanCalculator.Calculate(catalog, plan).Status == DemandSolveStatus.NotConverged) notConverged.Add(MasterHolder.ItemMaster.GetItemMaster(itemGuid).Name);
            }
            CollectionAssert.IsEmpty(notConverged, $"{outputs.Count} 品目中 {notConverged.Count} 品目が未収束: {string.Join(", ", notConverged)}");
        }
    }
}
