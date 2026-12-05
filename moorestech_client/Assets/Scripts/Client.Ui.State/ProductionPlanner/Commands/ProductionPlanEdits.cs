using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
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

    internal sealed class ChooseStandardMachineEdit : PlanEdit
    {
        private readonly MaterialKey _material;
        private readonly ResolvedProcess _candidate;
        private readonly bool _isAuto;

        internal ChooseStandardMachineEdit(MaterialKey material, ResolvedProcess candidate, bool isAuto)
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
                return ProductionPlanMachineEdit.ApplyStandardChoice(catalog, plan, _material, current, ProcessResolver.ResolveAuto(catalog, _material), AutoMachineChoice.Instance);
            if (_candidate is not (RecipeProcess or SourceProcess) || !_candidate.Material.Equals(_material)) return null;
            var candidate = ProcessResolver.ListCandidates(catalog, _material).FirstOrDefault(value => value.SameChoiceAs(_candidate));
            if (candidate == null) return null;
            return ProductionPlanMachineEdit.ApplyStandardChoice(catalog, plan, _material, current, candidate, ProductionPlanMachineEdit.StandardManualChoice(candidate));
        }
    }

    internal sealed class SetStandardEndpointEdit : PlanEdit
    {
        private readonly MaterialKey _material;
        private readonly ProcessEndpoint _endpoint;

        internal SetStandardEndpointEdit(MaterialKey material, ProcessEndpoint endpoint)
        {
            _material = material;
            _endpoint = endpoint;
        }

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalog, out UiCommandRejectReason reason)
        {
            reason = UiCommandRejectReason.ProductionPlanInvalid;
            var currentCatalog = catalog.GetCurrent();
            if (!TryGetProcess(plan, currentCatalog, _material, out _)) return null;
            var current = plan.GetStandardProcessSetting(_material);
            var edited = ProductionPlanEditing.SetStandardProcessSetting(plan, new PlanStandardProcessSetting(_material, current.Machine, current.ModuleItemGuids, _endpoint));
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

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalog, out UiCommandRejectReason reason) =>
            ProductionPlanMachineEdit.TryCycleModule(catalog.GetCurrent(), plan, _processKey, _index, out var edited, out reason) ? edited : null;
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

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalog, out UiCommandRejectReason reason) =>
            ProductionPlanEditing.TryMoveNode(catalog.GetCurrent(), plan, _processKey, _position, out var edited, out reason) ? edited : null;
    }
}
