using System;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    public class ProcessResolverTest
    {
        [Test]
        public void 自動はsortPriorityの大きい機械の中で毎分出力の多いレシピを選ぶ()
        {
            var process = ProcessResolver.Resolve(OreChainWithNewFurnace(), PlanStandardProcessSetting.Default(Ingot));
            var recipe = (RecipeProcess)process;
            Assert.AreEqual(NewSmeltFastRecipe, recipe.Recipe.RecipeGuid);
        }

        [Test]
        public void 候補は自動の順で並び先頭が自動の選択と同じ()
        {
            var candidates = ProcessResolver.ListCandidates(OreChainWithNewFurnace(), Ingot);
            Assert.AreEqual(new[] { NewSmeltFastRecipe, NewSmeltRecipe, SmeltRecipe }, new[] { RecipeAt(0), RecipeAt(1), RecipeAt(2) });

            Guid RecipeAt(int index) => ((RecipeProcess)candidates[index]).Recipe.RecipeGuid;
        }

        [Test]
        public void 同じ機械で毎分出力も同じならGuidの順で決まる()
        {
            var tieA = System.Guid.Parse("00000000-0000-0000-0000-00000000f00a");
            var tieB = System.Guid.Parse("00000000-0000-0000-0000-00000000f00b");
            var catalog = BuildCatalog(new[]
            {
                BuildRecipe(tieB, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
                BuildRecipe(tieA, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
            }, System.Array.Empty<Client.Ui.State.ProductionPlanner.Catalog.ProductionSource>());
            Assert.AreEqual(tieA, ((RecipeProcess)ProcessResolver.Resolve(catalog, PlanStandardProcessSetting.Default(Ingot))).Recipe.RecipeGuid);
        }

        [Test]
        public void 手動のレシピは新しい機械があっても維持される()
        {
            var setting = new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(SmeltRecipe), System.Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var process = ProcessResolver.Resolve(OreChainWithNewFurnace(), setting);
            Assert.AreEqual(SmeltRecipe, ((RecipeProcess)process).Recipe.RecipeGuid);
        }

        [Test]
        public void 取り方は採掘機で作り方も取り方も無ければ未解放()
        {
            Assert.IsInstanceOf<SourceProcess>(ProcessResolver.Resolve(OreChain(), PlanStandardProcessSetting.Default(Ore)));
            Assert.IsInstanceOf<LockedProcess>(ProcessResolver.Resolve(OreChain(), PlanStandardProcessSetting.Default(Slag)));
        }

        [Test]
        public void ここで止めると供給になり手動の機械より優先する()
        {
            var setting = new PlanStandardProcessSetting(Dust, new ManualRecipeChoice(CrushRecipe), System.Array.Empty<Guid>(), ProcessEndpoint.Supply);
            Assert.IsInstanceOf<SuppliedProcess>(ProcessResolver.Resolve(OreChain(), setting));
        }

        [Test]
        public void 自動は採ると循環する再生レシピを飛ばして次の候補を選ぶ()
        {
            // 再生（使用済み→インゴット）は新しい炉で順位が上だが、使用済みはインゴットを食う工程からしか出ない
            // Regen ranks higher on the newer furnace, but spent ingots only come from a process that eats ingots
            var process = ProcessResolver.Resolve(RegenCycle(), PlanStandardProcessSetting.Default(Ingot));
            Assert.AreEqual(SmeltRecipe, ((RecipeProcess)process).Recipe.RecipeGuid);
            Assert.AreEqual(RegenRecipe, ((RecipeProcess)ProcessResolver.ListCandidates(RegenCycle(), Ingot)[0]).Recipe.RecipeGuid, "候補の並びは順位どおりで、再生は先頭に残る");
        }

        [Test]
        public void 部分解放で作り方の無い素材を経てしか賄えない再生は自動で採らない()
        {
            // 失敗ウェハは未解放の 2 層ウェハからも作れるが、作り方の無い素材は得られると数えないので再生は飛ばす
            // Failed wafers could come from the locked layered wafer, but a material with no way is not obtainable, so regen is skipped
            Assert.AreEqual(SiliconFromDieRecipe, ((RecipeProcess)ProcessResolver.Resolve(PartialRegen(), PlanStandardProcessSetting.Default(Silicon))).Recipe.RecipeGuid);
            Assert.AreEqual(FailedFromWaferRecipe, ((RecipeProcess)ProcessResolver.Resolve(PartialRegen(), PlanStandardProcessSetting.Default(FailedWafer))).Recipe.RecipeGuid, "シリコンを食う経路でも、シリコンが外から得られるので順位どおり先頭を採る");
        }

        [Test]
        public void 素材へ戻る道の無い候補は入力に作り方が無くても順位どおり採る()
        {
            // 新しい炉の鉱滓→インゴットは鉱滓の作り方が無いが、インゴットへ戻る道も無くループしないので先頭のまま（未解放の箱で止まる）
            // The newer furnace's slag→ingot has no way to make slag, but no path back to ingot, so it cannot loop and stays first (stops at a locked box)
            var fromSlag = Guid.Parse("00000000-0000-0000-0000-00000000b061");
            var catalog = BuildCatalog(new[]
            {
                BuildRecipe(CrushRecipe, Crusher, 4, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 2) }),
                BuildRecipe(SmeltRecipe, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
                BuildRecipe(fromSlag, NewFurnace, 4, new[] { Amount(Slag, 1) }, new[] { Amount(Ingot, 2) }),
            }, new[] { new ProductionSource(Miner, Ore, 60) });
            Assert.AreEqual(fromSlag, ((RecipeProcess)ProcessResolver.Resolve(catalog, PlanStandardProcessSetting.Default(Ingot))).Recipe.RecipeGuid);
        }

        [Test]
        public void 再生レシピも手動なら選べる()
        {
            var setting = new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(RegenRecipe), System.Array.Empty<Guid>(), ProcessEndpoint.Produce);
            Assert.AreEqual(RegenRecipe, ((RecipeProcess)ProcessResolver.Resolve(RegenCycle(), setting)).Recipe.RecipeGuid);
        }

        [Test]
        public void 全候補が循環するなら先頭を採りログに出す()
        {
            // TankCycle は外からタンクを得る道が無く、空タンクの作り方は満タンを食う工程だけ
            // TankCycle has no outside source of tanks; the only way to an empty tank eats a full one
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("ProcessResolver.*loops"));
            Assert.IsInstanceOf<RecipeProcess>(ProcessResolver.Resolve(TankCycle(), PlanStandardProcessSetting.Default(EmptyTank)));
        }

        [Test]
        public void 手動のレシピがカタログに無ければ未解放として出す()
        {
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("ProcessResolver"));
            var setting = new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(NewSmeltRecipe), System.Array.Empty<Guid>(), ProcessEndpoint.Produce);
            Assert.IsInstanceOf<LockedProcess>(ProcessResolver.Resolve(OreChain(), setting));
        }
    }
}
