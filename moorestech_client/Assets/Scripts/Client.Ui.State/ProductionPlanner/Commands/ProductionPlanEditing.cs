using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using UnityEngine;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 計画を編集した新しい値を作る純関数（元の計画は変えない）
    /// Pure functions that return an edited copy of a plan (the original is untouched)
    /// </summary>
    public static class ProductionPlanEditing
    {
        public static ProductionPlanSnapshot CreateEmpty(Guid planGuid, string name)
        {
            return new ProductionPlanSnapshot(planGuid, name, Array.Empty<PlanTarget>(), AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());
        }

        public static bool TryAddTarget(ProductionCatalog catalog, ProductionPlanSnapshot plan, Guid itemGuid, out ProductionPlanSnapshot edited, out UiCommandRejectReason reason)
        {
            edited = plan;
            if (!ProductionPlanEditGuard.TryAcceptTarget(catalog, plan, itemGuid, out reason)) return false;
            edited = ProductionPlanMachineEdit.TransferRecipeModules(catalog, plan, AddTarget(plan, itemGuid, 10d));
            return true;
        }

        public static ProductionPlanSnapshot AddTarget(ProductionPlanSnapshot plan, Guid itemGuid, double perMinute)
        {
            // 既にある目標は足さない（毎分量も変えない）
            // An existing target is not added again (its amount stays)
            if (plan.Targets.Any(t => t.ItemGuid == itemGuid)) return plan;
            return With(plan, plan.Targets.Append(new PlanTarget(itemGuid, perMinute)).ToList());
        }

        public static ProductionPlanSnapshot SetTargetPerMinute(ProductionPlanSnapshot plan, Guid itemGuid, double perMinute)
        {
            return With(plan, plan.Targets.Select(t => t.ItemGuid == itemGuid ? new PlanTarget(itemGuid, perMinute) : t).ToList());
        }

        public static ProductionPlanSnapshot RemoveTarget(ProductionPlanSnapshot plan, Guid itemGuid)
        {
            return With(plan, plan.Targets.Where(t => t.ItemGuid != itemGuid).ToList());
        }

        public static ProductionPlanSnapshot SetProcessSetting(ProductionPlanSnapshot plan, PlanProcessSetting setting)
        {
            // 既定に戻した工程は持たない（自動は保存しない）
            // A process returned to default is dropped (auto is never pinned)
            var processes = plan.Processes.Where(p => !p.Material.Equals(setting.Material)).ToList();
            if (!setting.IsDefault) processes.Add(setting);
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, plan.Belt, processes, plan.RegenerationSettings, plan.NodePositions);
        }

        internal static ProductionPlanSnapshot SetBelt(ProductionPlanSnapshot plan, PlanBeltChoice belt)
        {
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, belt, plan.Processes, plan.RegenerationSettings, plan.NodePositions);
        }

        public static ProductionPlanSnapshot SetRegenerationSetting(ProductionPlanSnapshot plan, PlanRegenerationSetting setting)
        {
            var settings = plan.RegenerationSettings.Where(s => !s.Key.Equals(setting.Key)).ToList();
            if (!setting.IsDefault) settings.Add(setting);
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, plan.Belt, plan.Processes, settings, plan.NodePositions);
        }

        // モジュールは持ち主の工程の型で保存先を分ける（通常は素材の設定、再生は再生の設定）
        // Modules are stored by the owning process type (standard: material settings; regeneration: its own settings)
        public static ProductionPlanSnapshot SetModules(ProductionPlanSnapshot plan, ProcessKey owner, IReadOnlyList<Guid> modules)
        {
            switch (owner)
            {
                case StandardProcessKey standard:
                    var current = plan.GetProcessSetting(standard.Material);
                    return SetProcessSetting(plan, new PlanProcessSetting(standard.Material, current.Machine, modules, current.Endpoint));
                case RegenerationProcessKey regeneration:
                    return SetRegenerationSetting(plan, new PlanRegenerationSetting(regeneration, modules));
                default:
                    throw new ArgumentException($"Unknown process key {owner}", nameof(owner));
            }
        }

        public static ProductionPlanSnapshot SetNodePosition(ProductionPlanSnapshot plan, ProcessKey process, Vector2 position)
        {
            var nodes = plan.NodePositions.Where(n => !n.Process.Equals(process)).Append(new PlanNodePosition(process, position)).ToList();
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, plan.Belt, plan.Processes, plan.RegenerationSettings, nodes);
        }

        internal static ProductionPlanSnapshot RemoveUnusedPosition(ProductionPlanSnapshot plan, Calculation.ProductionPlanResult graph)
        {
            // 新しい箱の位置を保存する分だけ、表示中の工程から消えた位置を除く
            // Free just the position needed by the new node, choosing a process absent from the graph.
            var nodes = plan.NodePositions.ToList();
            var stale = nodes.FindIndex(node => !graph.TryGetProcess(node.Process, out _));
            if (stale < 0) return null; // silent-ok: 全位置が使用中 / 呼出元が件数超過を通知
            nodes.RemoveAt(stale);
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, plan.Belt, plan.Processes, plan.RegenerationSettings, nodes);
        }

        internal static ProductionPlanSnapshot Rename(ProductionPlanSnapshot plan, string name)
        {
            return new ProductionPlanSnapshot(plan.PlanGuid, name, plan.Targets, plan.Belt, plan.Processes, plan.RegenerationSettings, plan.NodePositions);
        }

        private static ProductionPlanSnapshot With(ProductionPlanSnapshot plan, IReadOnlyList<PlanTarget> targets)
        {
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, targets, plan.Belt, plan.Processes, plan.RegenerationSettings, plan.NodePositions);
        }
    }
}
