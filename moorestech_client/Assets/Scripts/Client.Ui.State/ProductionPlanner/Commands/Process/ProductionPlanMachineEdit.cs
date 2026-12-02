using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Game.ProductionPlan;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    internal static class ProductionPlanMachineEdit
    {
        internal static PlanMachineChoice ManualChoice(ResolvedProcess candidate) =>
            candidate switch
            {
                RecipeProcess recipe => new ManualRecipeChoice(recipe.Recipe.RecipeGuid),
                SourceProcess source => new ManualSourceChoice(source.Source.Machine.BlockGuid),
                _ => throw new ArgumentException("Only recipe and source candidates can be selected.", nameof(candidate)),
            };

        internal static int CappedSlots(ProductionMachine machine)
        {
            if (machine.ModuleSlotCount <= ProductionPlanValidator.MaxModulesPerProcess) return machine.ModuleSlotCount;
            Debug.LogWarning($"[ProductionPlanner] machine {machine.BlockGuid} has {machine.ModuleSlotCount} module slots; capped at {ProductionPlanValidator.MaxModulesPerProcess}");
            return ProductionPlanValidator.MaxModulesPerProcess;
        }

        internal static ProductionPlanSnapshot Apply(ProductionCatalog catalog, ProductionPlanSnapshot plan, MaterialKey material, ProcessResult current, ResolvedProcess candidate, PlanMachineChoice choice)
        {
            // 分離する場合に備え、元の設備の有効な装着を保つ
            // Preserve valid modules on the previous equipment in case the choice splits the equipment.
            var originalOwner = current.EquipmentOwner;
            var originalModules = plan.GetProcessSetting(originalOwner).ModuleItemGuids;
            var edited = FitOwner(plan, originalOwner, current.Process, originalModules, catalog);
            var fittedForChoice = Fit(originalModules, candidate, catalog);
            edited = ProductionPlanEditing.SetProcessSetting(edited, new PlanProcessSetting(material, choice, fittedForChoice, ProcessEndpoint.Produce));

            // 共有設備の受け持ち素材は変更後の計算で決まる。装着列は設備の持ち主へ置く
            // The recalculation identifies the equipment owner after the change. Store the module slots on that owner.
            var resolution = ProductionPlanCalculator.Calculate(catalog, edited);
            if (!resolution.TryGetProcess(material, out var chosen) || chosen.EquipmentOwner.Equals(material)) return edited;
            var newOwner = chosen.EquipmentOwner;
            var ownerModules = newOwner.Equals(originalOwner) ? originalModules : edited.GetProcessSetting(newOwner).ModuleItemGuids;
            edited = FitOwner(edited, newOwner, chosen.Process, ownerModules, catalog);
            return ProductionPlanEditing.SetProcessSetting(edited, new PlanProcessSetting(material, choice, Array.Empty<Guid>(), ProcessEndpoint.Produce));
        }

        private static ProductionPlanSnapshot FitOwner(ProductionPlanSnapshot plan, MaterialKey material, ResolvedProcess process, IReadOnlyList<Guid> modules, ProductionCatalog catalog)
        {
            var setting = plan.GetProcessSetting(material);
            var fitted = Fit(modules, process, catalog);
            if (fitted.SequenceEqual(setting.ModuleItemGuids)) return plan;
            return ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, setting.Machine, fitted, setting.Endpoint));
        }

        private static IReadOnlyList<Guid> Fit(IReadOnlyList<Guid> modules, ResolvedProcess process, ProductionCatalog catalog) =>
            ProcessMachineMath.TryGetMachine(process, out var machine)
                ? ProcessMachineMath.FitModules(modules, CappedSlots(machine), machine.AllowQualityModule, catalog)
                : Array.Empty<Guid>();
    }
}
