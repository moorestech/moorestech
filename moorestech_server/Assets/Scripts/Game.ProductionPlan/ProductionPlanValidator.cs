using System;
using System.Collections.Generic;

namespace Game.ProductionPlan
{
    /// <summary>
    /// 計画の形の検証（Guid の形・数の範囲・件数の上限・重複）
    /// Shape validation of a plan (Guid shape, numeric ranges, size limits, duplicates)
    /// </summary>
    public static class ProductionPlanValidator
    {
        public const int MaxPlans = 64;
        public const int MaxNameLength = 40;
        public const int MaxTargets = 32;
        public const int MaxProcesses = 512;
        public const int MaxModulesPerProcess = 16;
        private const double MaxPerMinute = 1_000_000d;

        public static bool IsValidPerMinute(double value) => 0d < value && value <= MaxPerMinute;

        public static bool TryValidate(ProductionPlanJsonObject plan, out string reason)
        {
            return Validate(plan, out reason) == ProductionPlanEditResult.Success;
        }

        internal static ProductionPlanEditResult Validate(ProductionPlanJsonObject plan, out string reason)
        {
            if (plan?.Processes != null && MaxProcesses < plan.Processes.Count)
            {
                reason = $"processes must be 0..{MaxProcesses}";
                return ProductionPlanEditResult.ProcessesFull;
            }
            if (plan?.NodePositions != null && MaxProcesses < plan.NodePositions.Count)
            {
                reason = $"nodePositions must be 0..{MaxProcesses}";
                return ProductionPlanEditResult.NodePositionsFull;
            }
            reason = Check();
            return reason == null ? ProductionPlanEditResult.Success : ProductionPlanEditResult.Invalid;

            #region Internal

            string Check()
            {
                if (plan == null) return "plan is null";
                if (!IsGuid(plan.PlanGuidStr)) return $"planGuid '{plan.PlanGuidStr}' is not a Guid";
                if (string.IsNullOrWhiteSpace(plan.Name) || MaxNameLength < plan.Name.Length) return $"name must be 1..{MaxNameLength} characters";
                if (plan.Targets == null || MaxTargets < plan.Targets.Count) return $"targets must be 0..{MaxTargets}";
                if (plan.Belt == null) return "belt is null";
                if (plan.Processes == null) return $"processes must be 0..{MaxProcesses}";
                if (plan.NodePositions == null) return $"nodePositions must be 0..{MaxProcesses}";
                return CheckTargets() ?? CheckBelt() ?? CheckProcesses() ?? CheckNodes();
            }

            string CheckTargets()
            {
                var seen = new HashSet<Guid>();
                foreach (var target in plan.Targets)
                {
                    if (target == null || !IsGuid(target.ItemGuidStr)) return "target itemGuid is not a Guid";
                    if (!seen.Add(Guid.Parse(target.ItemGuidStr))) return $"target {target.ItemGuidStr} is duplicated";
                    if (!IsValidPerMinute(target.PerMinute)) return $"target perMinute {target.PerMinute} is out of range";
                }
                return null;
            }

            string CheckBelt()
            {
                if (!Enum.IsDefined(typeof(PlanBeltModeJson), plan.Belt.Mode)) return $"belt mode {plan.Belt.Mode} is unknown";
                if (plan.Belt.Mode == PlanBeltModeJson.Fixed && !IsGuid(plan.Belt.BlockGuidStr)) return "fixed belt has no block Guid";
                return null;
            }

            string CheckProcesses()
            {
                var seen = new HashSet<(PlanMaterialKindJson, Guid)>();
                foreach (var process in plan.Processes)
                {
                    if (process == null || !Enum.IsDefined(typeof(PlanMaterialKindJson), process.MaterialKind) || !IsGuid(process.MaterialGuidStr)) return "process material is malformed";
                    if (!seen.Add((process.MaterialKind, Guid.Parse(process.MaterialGuidStr)))) return $"process {process.MaterialGuidStr} is duplicated";
                    if (!Enum.IsDefined(typeof(PlanMachineModeJson), process.MachineMode) || !Enum.IsDefined(typeof(PlanEndpointJson), process.Endpoint)) return "process mode is unknown";
                    if (process.MachineMode != PlanMachineModeJson.Auto && !IsGuid(process.ChoiceGuidStr)) return "manual process has no choice Guid";
                    if (process.ModuleItemGuidStrs == null || MaxModulesPerProcess < process.ModuleItemGuidStrs.Count) return $"modules must be 0..{MaxModulesPerProcess}";
                    // 空の枠は Guid.Empty で保存する（判断記録 D17）ので、モジュールだけは Empty も通す
                    // Empty slots are saved as Guid.Empty (decision D17), so modules alone accept Empty
                    foreach (var module in process.ModuleItemGuidStrs) if (!IsGuidOrEmptySlot(module)) return "module item Guid is malformed";
                }
                return null;
            }

            string CheckNodes()
            {
                var seen = new HashSet<(PlanMaterialKindJson, Guid)>();
                foreach (var node in plan.NodePositions)
                {
                    if (node == null || !IsGuid(node.MaterialGuidStr) || !Enum.IsDefined(typeof(PlanMaterialKindJson), node.MaterialKind)) return "node position material is malformed";
                    if (!seen.Add((node.MaterialKind, Guid.Parse(node.MaterialGuidStr)))) return $"node position {node.MaterialGuidStr} is duplicated";
                    if (!float.IsFinite(node.X) || !float.IsFinite(node.Y)) return "node position is not finite";
                }
                return null;
            }

            bool IsGuid(string value) => Guid.TryParse(value, out var guid) && guid != Guid.Empty;

            bool IsGuidOrEmptySlot(string value) => Guid.TryParse(value, out _);

            #endregion
        }

    }
}
