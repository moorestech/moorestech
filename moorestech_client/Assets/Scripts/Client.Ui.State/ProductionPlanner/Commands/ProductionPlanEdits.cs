using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    // 待機列に載せるのは操作の値だけ。計画のコピーは順番が来てから作る
    // Queue only the edit values. Create the updated snapshot after the edit reaches the front.
    internal abstract class PlanEdit
    {
        internal abstract ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalog, out UiCommandRejectReason reason);

        protected static bool HasTarget(ProductionPlanSnapshot plan, Guid target) => plan.Targets.Any(item => item.ItemGuid == target);

        protected static bool TryGetProcess(ProductionPlanSnapshot plan, ProductionCatalog catalog, MaterialKey material, out ProcessResult process) =>
            ProductionPlanCalculator.Calculate(catalog, plan).TryGetProcess(material, out process);
    }

    internal sealed class SetTargetRateEdit : PlanEdit
    {
        private readonly Guid _itemGuid;
        private readonly double _perMinute;

        internal SetTargetRateEdit(Guid itemGuid, double perMinute)
        {
            _itemGuid = itemGuid;
            _perMinute = perMinute;
        }

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalog, out UiCommandRejectReason reason)
        {
            reason = UiCommandRejectReason.ProductionPlanInvalid;
            if (!HasTarget(plan, _itemGuid)) return null;
            return ProductionPlanMachineEdit.TransferRecipeModules(catalog.GetCurrent(), plan, ProductionPlanEditing.SetTargetPerMinute(plan, _itemGuid, _perMinute));
        }
    }

    internal sealed class RemoveTargetEdit : PlanEdit
    {
        private readonly Guid _itemGuid;

        internal RemoveTargetEdit(Guid itemGuid)
        {
            _itemGuid = itemGuid;
        }

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalog, out UiCommandRejectReason reason)
        {
            reason = UiCommandRejectReason.ProductionPlanInvalid;
            if (!HasTarget(plan, _itemGuid)) return null;
            return ProductionPlanMachineEdit.TransferRecipeModules(catalog.GetCurrent(), plan, ProductionPlanEditing.RemoveTarget(plan, _itemGuid));
        }
    }

    internal sealed class AddTargetEdit : PlanEdit
    {
        private readonly Guid _itemGuid;

        internal AddTargetEdit(Guid itemGuid)
        {
            _itemGuid = itemGuid;
        }

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalog, out UiCommandRejectReason reason) =>
            ProductionPlanEditing.TryAddTarget(catalog.GetCurrent(), plan, _itemGuid, out var edited, out reason) ? edited : null;
    }

    internal sealed class ChooseMachineEdit : PlanEdit
    {
        private readonly MaterialKey _material;
        private readonly ResolvedProcess _candidate;
        private readonly bool _isAuto;

        internal ChooseMachineEdit(MaterialKey material, ResolvedProcess candidate, bool isAuto)
        {
            _material = material;
            _candidate = candidate;
            _isAuto = isAuto;
        }

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalogLookup, out UiCommandRejectReason reason)
        {
            var catalog = catalogLookup.GetCurrent();
            reason = UiCommandRejectReason.ProductionPlanInvalid;
            if (!TryGetProcess(plan, catalog, _material, out var current)) return null;

            // 毎回現在の候補から引き、別素材・供給・未解放を手動にしない
            // Resolve against the latest candidates and reject different materials, supply, and locked choices.
            if (_isAuto)
                return ProductionPlanMachineEdit.Apply(catalog, plan, _material, current, ProcessResolver.ResolveAuto(catalog, _material), AutoMachineChoice.Instance);
            if (_candidate is not (RecipeProcess or SourceProcess) || !_candidate.Material.Equals(_material)) return null;
            var candidate = ProcessResolver.ListCandidates(catalog, _material).FirstOrDefault(value => value.SameChoiceAs(_candidate));
            if (candidate == null) return null;
            return ProductionPlanMachineEdit.Apply(catalog, plan, _material, current, candidate, ProductionPlanMachineEdit.ManualChoice(candidate));
        }
    }

    internal sealed class SetEndpointEdit : PlanEdit
    {
        private readonly MaterialKey _material;
        private readonly ProcessEndpoint _endpoint;

        internal SetEndpointEdit(MaterialKey material, ProcessEndpoint endpoint)
        {
            _material = material;
            _endpoint = endpoint;
        }

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalog, out UiCommandRejectReason reason)
        {
            reason = UiCommandRejectReason.ProductionPlanInvalid;
            var currentCatalog = catalog.GetCurrent();
            if (!TryGetProcess(plan, currentCatalog, _material, out _)) return null;
            var current = plan.GetProcessSetting(_material);
            var edited = ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(_material, current.Machine, current.ModuleItemGuids, _endpoint));
            return ProductionPlanMachineEdit.TransferRecipeModules(currentCatalog, plan, edited);
        }
    }

    internal sealed class CycleModuleEdit : PlanEdit
    {
        private readonly ProcessKey _processKey;
        private readonly int _index;

        internal CycleModuleEdit(ProcessKey processKey, int index)
        {
            _processKey = processKey;
            _index = index;
        }

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalogLookup, out UiCommandRejectReason reason)
        {
            var catalog = catalogLookup.GetCurrent();
            reason = UiCommandRejectReason.ProductionPlanInvalid;
            // 編集の順番が来た時点で工程と機械の枠を確認する
            // Resolve the process and its machine slots when the queued edit runs.
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            // silent-ok: 工程か機械が消えた / Edit が拒否理由をログとトーストに出す
            if (!result.TryGetProcess(_processKey, out var process) || !ProcessMachineMath.TryGetMachine(process.Process, out var machine)) return null;
            var slots = ProductionPlanMachineEdit.CappedSlots(machine);
            if (_index < 0 || slots <= _index) return null; // silent-ok: 枠が無い / Edit が拒否理由をログとトーストに出す
            var owner = process.ModuleOwner;
            var modules = ModuleSlotCycle.Next(plan.ModulesOf(owner), _index, slots, machine.AllowQualityModule, catalog.Modules);
            return ProductionPlanEditing.SetModules(plan, owner, modules);
        }
    }

    internal sealed class SetBeltEdit : PlanEdit
    {
        private readonly PlanBeltChoice _belt;

        internal SetBeltEdit(PlanBeltChoice belt)
        {
            _belt = belt;
        }

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalog, out UiCommandRejectReason reason)
        {
            reason = default;
            return ProductionPlanEditing.SetBelt(plan, _belt);
        }
    }

    internal sealed class MoveNodeEdit : PlanEdit
    {
        private readonly ProcessKey _processKey;
        private readonly Vector2 _position;

        internal MoveNodeEdit(ProcessKey processKey, Vector2 position)
        {
            _processKey = processKey;
            _position = position;
        }

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalog, out UiCommandRejectReason reason)
        {
            reason = UiCommandRejectReason.ProductionPlanInvalid;
            // 通常と再生とも、現在のグラフにある箱の位置だけを保存する
            // Save positions only for standard or regeneration nodes still in the current graph.
            var graph = ProductionPlanCalculator.Calculate(catalog.GetCurrent(), plan);
            if (!graph.TryGetProcess(_processKey, out _)) return null; // silent-ok: 工程が消えた / Edit が拒否理由をログとトーストに出す
            var edited = ProductionPlanEditing.SetNodePosition(plan, _processKey, _position);
            if (edited.NodePositions.Count <= global::Game.ProductionPlan.ProductionPlanValidator.MaxProcesses) return edited;
            reason = UiCommandRejectReason.ProductionPlanNodePositionsFull;
            return ProductionPlanEditing.RemoveUnusedPosition(edited, graph);
        }
    }
}
