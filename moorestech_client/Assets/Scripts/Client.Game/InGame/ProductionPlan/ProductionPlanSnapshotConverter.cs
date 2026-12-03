using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Game.ProductionPlan;
using Server.Event.EventReceive.ProductionPlan;
using UnityEngine;

namespace Client.Game.InGame.ProductionPlan
{
    /// <summary>
    /// 不正な受信計画は報告して除外
    /// Reports and drops malformed incoming plans.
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
                var processes = new List<PlanStandardProcessSetting>();
                foreach (var process in json.StandardProcesses) processes.Add(ToStandardProcess(process));
                var regenerations = new List<PlanRegenerationSetting>();
                foreach (var process in json.RegenerationProcesses)
                {
                    var key = ToRegeneration(process.MaterialKind, process.MaterialGuidStr, process.RecipeGuidStr);
                    regenerations.Add(new PlanRegenerationSetting(key, ToModules(process.ModuleItemGuidStrs)));
                }

                // 通常と再生の箱の位置は1つの一覧にまとめる（画面は工程キーで引く）
                // Merge standard and regeneration box positions into one list (the screen looks them up by process key)
                var nodes = new List<PlanNodePosition>();
                foreach (var node in json.StandardNodePositions)
                {
                    var key = ProcessKey.Standard(ToMaterial(node.MaterialKind, node.MaterialGuidStr));
                    nodes.Add(new PlanNodePosition(key, new Vector2(node.X, node.Y)));
                }
                foreach (var node in json.RegenerationNodePositions)
                {
                    var key = ToRegeneration(node.MaterialKind, node.MaterialGuidStr, node.RecipeGuidStr);
                    nodes.Add(new PlanNodePosition(key, new Vector2(node.X, node.Y)));
                }
                PlanBeltChoice belt = json.Belt.Mode == PlanBeltModeJson.Fixed ? new FixedBeltChoice(Guid.Parse(json.Belt.BlockGuidStr)) : AutoBeltChoice.Instance;

                snapshot = new ProductionPlanSnapshot(json.PlanGuid, json.Name, targets, belt, processes, regenerations, nodes);
                return true;
            }

            PlanStandardProcessSetting ToStandardProcess(ProductionPlanStandardProcessJsonObject process)
            {
                PlanMachineChoice machine = process.MachineMode switch
                {
                    PlanMachineModeJson.Recipe => new ManualRecipeChoice(Guid.Parse(process.ChoiceGuidStr)),
                    PlanMachineModeJson.Source => new ManualSourceChoice(Guid.Parse(process.ChoiceGuidStr)),
                    _ => AutoMachineChoice.Instance,
                };
                var modules = ToModules(process.ModuleItemGuidStrs);
                var endpoint = process.Endpoint == PlanEndpointJson.Supply ? ProcessEndpoint.Supply : ProcessEndpoint.Produce;
                return new PlanStandardProcessSetting(ToMaterial(process.MaterialKind, process.MaterialGuidStr), machine, modules, endpoint);
            }

            RegenerationProcessKey ToRegeneration(PlanMaterialKindJson kind, string materialGuid, string recipeGuid)
            {
                return ProcessKey.Regeneration(ToMaterial(kind, materialGuid), Guid.Parse(recipeGuid));
            }

            #endregion
        }

        private static MaterialKey ToMaterial(PlanMaterialKindJson kind, string guid)
        {
            return kind == PlanMaterialKindJson.Fluid ? MaterialKey.Fluid(Guid.Parse(guid)) : MaterialKey.Item(Guid.Parse(guid));
        }

        private static List<Guid> ToModules(List<string> moduleItemGuids)
        {
            var modules = new List<Guid>();
            foreach (var module in moduleItemGuids) modules.Add(Guid.Parse(module));
            return modules;
        }
    }
}
