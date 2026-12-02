using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Game.ProductionPlan;
using Server.Event.EventReceive.ProductionPlan;
using UnityEngine;

namespace Client.Game.InGame.ProductionPlan
{
    /// <summary>
    /// サーバーから届いた計画を計画モデルへ直す。形の悪い計画は捨てて知らせる
    /// Converts plans from the server into plan models; malformed plans are dropped and reported
    /// </summary>
    public static class ProductionPlanSnapshotConverter
    {
        public static IReadOnlyList<ProductionPlanSnapshot> FromWire(IReadOnlyList<ProductionPlanMessagePack> plans)
        {
            var result = new List<ProductionPlanSnapshot>();
            foreach (var wire in plans)
            {
                if (TryConvert(wire, out var snapshot, out var reason))
                {
                    result.Add(snapshot);
                    continue;
                }
                Debug.LogWarning($"[ProductionPlanSnapshotConverter] plan '{wire?.PlanGuidStr}' skipped: {reason}");
            }
            return result.AsReadOnly();

            #region Internal

            bool TryConvert(ProductionPlanMessagePack wire, out ProductionPlanSnapshot snapshot, out string reason)
            {
                // サーバーが検証済みでも、通信の境界なので形だけは確かめる
                // The server validated it, but this is the wire boundary, so check the shape
                snapshot = null;
                var json = wire?.ToJson();
                if (!ProductionPlanValidator.TryValidate(json, out reason)) return false;

                // 検証済みの識別子と値だけを計画モデルへ写す
                // Copy only validated identifiers and values into the plan model
                var targets = new List<PlanTarget>();
                foreach (var target in json.Targets) targets.Add(new PlanTarget(Guid.Parse(target.ItemGuidStr), target.PerMinute));
                var processes = new List<PlanProcessSetting>();
                foreach (var process in json.Processes) processes.Add(ToProcess(process));
                var nodes = new List<PlanNodePosition>();
                foreach (var node in json.NodePositions) nodes.Add(new PlanNodePosition(ToMaterial(node.MaterialKind, node.MaterialGuidStr), new Vector2(node.X, node.Y)));
                PlanBeltChoice belt = json.Belt.Mode == PlanBeltModeJson.Fixed ? new FixedBeltChoice(Guid.Parse(json.Belt.BlockGuidStr)) : AutoBeltChoice.Instance;

                snapshot = new ProductionPlanSnapshot(json.PlanGuid, json.Name, targets, belt, processes, nodes);
                return true;
            }

            PlanProcessSetting ToProcess(ProductionPlanProcessJsonObject process)
            {
                PlanMachineChoice machine = process.MachineMode switch
                {
                    PlanMachineModeJson.Recipe => new ManualRecipeChoice(Guid.Parse(process.ChoiceGuidStr)),
                    PlanMachineModeJson.Source => new ManualSourceChoice(Guid.Parse(process.ChoiceGuidStr)),
                    _ => AutoMachineChoice.Instance,
                };
                var modules = new List<Guid>();
                foreach (var module in process.ModuleItemGuidStrs) modules.Add(Guid.Parse(module));
                var endpoint = process.Endpoint == PlanEndpointJson.Supply ? ProcessEndpoint.Supply : ProcessEndpoint.Produce;
                return new PlanProcessSetting(ToMaterial(process.MaterialKind, process.MaterialGuidStr), machine, modules, endpoint);
            }

            #endregion
        }

        private static MaterialKey ToMaterial(PlanMaterialKindJson kind, string guid)
        {
            return kind == PlanMaterialKindJson.Fluid ? MaterialKey.Fluid(Guid.Parse(guid)) : MaterialKey.Item(Guid.Parse(guid));
        }
    }
}
