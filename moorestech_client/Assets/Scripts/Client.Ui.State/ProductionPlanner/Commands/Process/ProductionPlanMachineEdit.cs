using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Game.ProductionPlan;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    internal static class ProductionPlanMachineEdit
    {
        internal static PlanMachineChoice StandardManualChoice(ResolvedProcess candidate) =>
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

        internal static bool TryCycleModule(ProductionCatalog catalog, ProductionPlanSnapshot plan, ProcessKey processKey, int index, out ProductionPlanSnapshot edited, out UiCommandRejectReason reason)
        {
            edited = plan;
            reason = UiCommandRejectReason.RecipeInvalid;
            // 待機後の計画で枠を検証し、装着は現在の設備の持ち主へ書く
            // Validate against the latest queued state and write to the current equipment owner.
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            // silent-ok: 工程または機械が消えた / Edit が工程の拒否をログとトーストに出す
            if (!result.TryGetProcess(processKey, out var process) || !ProcessMachineMath.TryGetMachine(process.Process, out var machine)) return false;
            reason = UiCommandRejectReason.BlockSlotUnavailable;
            var slots = CappedSlots(machine);
            if (index < 0 || slots <= index) return false; // silent-ok: 枠が無い / Edit が拒否をログとトーストに出す

            var owner = process.ModuleOwner;
            var modules = ModuleSlotCycle.Next(plan.ModulesOf(owner), index, slots, machine.AllowQualityModule, catalog.Modules);
            edited = ProductionPlanEditing.SetModules(plan, owner, modules);
            reason = default;
            return true;
        }

        internal static ProductionPlanSnapshot ApplyStandardChoice(ProductionCatalog catalog, ProductionPlanSnapshot plan, MaterialKey material, ProcessResult current, ResolvedProcess candidate, PlanMachineChoice choice)
        {
            // 分離する場合に備え、元の設備の有効な装着を保つ
            // Preserve valid modules on the previous equipment in case the choice splits the equipment.
            var originalOwner = current.ModuleOwner.Material;
            var originalModules = plan.GetStandardProcessSetting(originalOwner).ModuleItemGuids;
            var edited = FitOwner(plan, originalOwner, current.Process, originalModules, catalog);
            var fittedForChoice = Fit(originalModules, candidate, catalog);
            edited = ProductionPlanEditing.SetStandardProcessSetting(edited, new PlanStandardProcessSetting(material, choice, fittedForChoice, ProcessEndpoint.Produce));

            // 共有設備の受け持ち素材は変更後の計算で決まる。装着列は設備の持ち主へ置く
            // The recalculation identifies the equipment owner after the change. Store the module slots on that owner.
            var resolution = ProductionPlanCalculator.Calculate(catalog, edited);
            if (!resolution.TryGetProcess(material, out var chosen) || chosen.ModuleOwner.Equals(ProcessKey.Standard(material)))
                return TransferRecipeModules(catalog, plan, edited, resolution);
            var newOwner = chosen.ModuleOwner.Material;
            var ownerModules = newOwner.Equals(originalOwner) ? originalModules : edited.GetStandardProcessSetting(newOwner).ModuleItemGuids;
            edited = FitOwner(edited, newOwner, chosen.Process, ownerModules, catalog);
            edited = ProductionPlanEditing.SetStandardProcessSetting(edited, new PlanStandardProcessSetting(material, choice, Array.Empty<Guid>(), ProcessEndpoint.Produce));
            return TransferRecipeModules(catalog, plan, edited, resolution);
        }

        internal static ProductionPlanSnapshot TransferRecipeModules(ProductionCatalog catalog, ProductionPlanSnapshot before, ProductionPlanSnapshot edited)
        {
            if (ReferenceEquals(before, edited) || !before.StandardProcesses.Any(setting => setting.ModuleItemGuids.Count != 0)) return edited;
            return TransferRecipeModules(catalog, before, edited, ProductionPlanCalculator.Calculate(catalog, edited));
        }

        private static ProductionPlanSnapshot TransferRecipeModules(ProductionCatalog catalog, ProductionPlanSnapshot before, ProductionPlanSnapshot edited, ProductionPlanResult resolution)
        {
            // 同じレシピを担当する素材が替わっても、装着は稼働している設備に引き継ぐ
            // Carry modules with active recipe equipment when its representative material changes.
            if (!before.StandardProcesses.Any(setting => setting.ModuleItemGuids.Count != 0)) return edited;
            var previous = ProductionPlanCalculator.Calculate(catalog, before);
            var owners = previous.Processes.Where(IsCarrier).ToDictionary(row => ((RecipeProcess)row.Process).Recipe, row => row.ModuleOwner.Material);
            foreach (var row in resolution.Processes)
            {
                if (!IsCarrier(row) || !owners.TryGetValue(((RecipeProcess)row.Process).Recipe, out var owner) || owner.Equals(row.ModuleOwner.Material)) continue;
                var recipe = (RecipeProcess)row.Process;
                edited = FitOwner(edited, row.ModuleOwner.Material, recipe, before.GetStandardProcessSetting(owner).ModuleItemGuids, catalog);
                // 選び直した素材が別の機械を動かす場合は、その機械向けの装着を残す
                // Retain modules fitted to a different machine chosen for the previous material.
                if (resolution.TryGetProcess(owner, out var other) && other.ModuleOwner.Equals(ProcessKey.Standard(owner)) &&
                    ProcessMachineMath.TryGetMachine(other.Process, out _)) continue;
                var setting = edited.GetStandardProcessSetting(owner);
                edited = ProductionPlanEditing.SetStandardProcessSetting(edited, new PlanStandardProcessSetting(owner, setting.Machine, Array.Empty<Guid>(), setting.Endpoint));
            }
            return edited;

            #region Internal

            // 動いている通常のレシピ工程だけが引き継ぎの対象。再生工程は自分のキーでモジュールを持ち、作り方の付け替えでは引き継がない（同じレシピが通常工程にも出ると重複キーになるため外す）
            // Only running standard recipe processes carry modules; regeneration keeps its own key and is not carried over (a shared recipe would duplicate a key)
            static bool IsCarrier(ProcessResult row) => !row.IsRegeneration && row.Process is RecipeProcess && 0d < row.MachineCount;

            #endregion
        }

        private static ProductionPlanSnapshot FitOwner(ProductionPlanSnapshot plan, MaterialKey material, ResolvedProcess process, IReadOnlyList<Guid> modules, ProductionCatalog catalog)
        {
            var setting = plan.GetStandardProcessSetting(material);
            var fitted = Fit(modules, process, catalog);
            if (fitted.SequenceEqual(setting.ModuleItemGuids)) return plan;
            return ProductionPlanEditing.SetStandardProcessSetting(plan, new PlanStandardProcessSetting(material, setting.Machine, fitted, setting.Endpoint));
        }

        private static IReadOnlyList<Guid> Fit(IReadOnlyList<Guid> modules, ResolvedProcess process, ProductionCatalog catalog) =>
            ProcessMachineMath.TryGetMachine(process, out var machine)
                ? ProcessMachineMath.FitModules(modules, CappedSlots(machine), machine.AllowQualityModule, catalog)
                : Array.Empty<Guid>();
    }
}
