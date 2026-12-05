using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Game.InGame.ProductionPlan;
using Client.Tests.Ui.Screens;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.Modal;
using UnityEngine;
using UnityEngine.TestTools;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    public class ProductionPlanMachineEditTest : ScreenTestHost
    {
        [TestCase(true)]
        [TestCase(false)]
        public void 編集待ちで工程が消えた場合と枠が減った場合を別の理由で未送信にする(bool missingProcess)
        {
            var normal = BuildRecipe(SmeltRecipe, NewFurnace, 1, new[] { Amount(Ore, 1) }, new[] { Amount(Ingot, 1) });
            var noSlots = BuildRecipe(CrushRecipe, Crusher, 1, new[] { Amount(Ore, 1) }, new[] { Amount(Ingot, 1) });
            var catalog = BuildCatalog(new[] { normal, noSlots }, new[] { new ProductionSource(Miner, Ore, 60) });
            var target = new[] { Target(Ingot, 10) };
            var plan = Plan(target, Array.Empty<PlanStandardProcessSetting>());
            var store = new ClientProductionPlanStore();
            store.Apply(new[] { ProductionPlanWireWriter.ToWire(plan) });
            var session = new ProductionPlannerSession();
            session.SelectPlan(plan.PlanGuid);
            var sender = new FakeProductionPlanEditSender();
            var list = new ProductionPlannerPlanListCommands(store, session, sender, new ModalRequestService(), Toaster);
            var commands = new ProductionPlannerCommands(store, session, sender, list, new FixedCatalogLookup(catalog), Toaster);

            // 待機中の全量放送で計画を差し替え、送信の直前に再検証させる
            // Replace the snapshot while queued so the command must revalidate immediately before sending.
            using (store.EnterEdit(plan.PlanGuid).GetAwaiter().GetResult())
            {
                commands.CycleModule(ProcessKey.Standard(Ingot), 1);
                var manual = new PlanStandardProcessSetting(Ingot, new ManualRecipeChoice(CrushRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
                var changed = missingProcess ? Plan(Array.Empty<PlanTarget>(), Array.Empty<PlanStandardProcessSetting>()) : Plan(target, new[] { manual });
                store.Apply(new[] { ProductionPlanWireWriter.ToWire(changed) });
                var reason = missingProcess ? UiCommandRejectReason.RecipeInvalid : UiCommandRejectReason.BlockSlotUnavailable;
                LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(reason.ToString()));
            }
            Assert.IsEmpty(sender.Updates);
            Assert.AreEqual(1, ShownToasts.Count);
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
