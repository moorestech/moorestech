using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Game.ProductionPlan;
using Server.Event.EventReceive.ProductionPlan;

namespace Client.Game.InGame.ProductionPlan
{
    /// <summary>
    /// 計画モデルをサーバーへ送る形へ直す。既定のままの工程は送らない（自動は保存しない）
    /// Converts a plan model to the wire form; default processes are omitted (auto is never pinned)
    /// </summary>
    public static class ProductionPlanWireWriter
    {
        public static ProductionPlanMessagePack ToWire(ProductionPlanSnapshot plan)
        {
            var targets = plan.Targets.Select(t => new ProductionPlanTargetJsonObject(t.ItemGuid, t.PerMinute)).ToList();
            var belt = plan.Belt is FixedBeltChoice fixedBelt ? ProductionPlanBeltJsonObject.Fixed(fixedBelt.BlockGuid) : ProductionPlanBeltJsonObject.Auto();
            var processes = plan.StandardProcesses.Where(p => !p.IsDefault).Select(ToJson).ToList();
            // 通常と再生の位置をそれぞれの保存欄へ戻す
            // Write standard and regeneration positions to their own save sections.
            var nodes = plan.NodePositions.Where(n => n.Process is StandardProcessKey)
                .Select(n => new ProductionPlanStandardNodePositionJsonObject(Kind(n.Process.Material), n.Process.Material.Guid, n.Position.x, n.Position.y)).ToList();
            var regenerationNodes = new List<ProductionPlanRegenerationNodePositionJsonObject>();
            foreach (var node in plan.NodePositions)
            {
                if (node.Process is RegenerationProcessKey key) regenerationNodes.Add(new ProductionPlanRegenerationNodePositionJsonObject(Kind(key.Material), key.Material.Guid, key.RecipeGuid, node.Position.x, node.Position.y));
            }
            var regenerations = plan.RegenerationSettings.Where(r => !r.IsDefault)
                .Select(r => new ProductionPlanRegenerationProcessJsonObject(Kind(r.Key.Material), r.Key.Material.Guid, r.Key.RecipeGuid, r.ModuleItemGuids.Select(g => g.ToString()).ToList())).ToList();
            return ProductionPlanMessagePack.FromJson(new ProductionPlanJsonObject(plan.PlanGuid, plan.Name, targets, belt, processes, nodes, regenerations, regenerationNodes));

            #region Internal

            ProductionPlanStandardProcessJsonObject ToJson(PlanStandardProcessSetting process)
            {
                var (mode, choice) = process.Machine switch
                {
                    ManualRecipeChoice recipe => (PlanMachineModeJson.Recipe, recipe.RecipeGuid.ToString()),
                    ManualSourceChoice source => (PlanMachineModeJson.Source, source.BlockGuid.ToString()),
                    _ => (PlanMachineModeJson.Auto, (string)null),
                };
                var endpoint = process.Endpoint == ProcessEndpoint.Supply ? PlanEndpointJson.Supply : PlanEndpointJson.Produce;
                return new ProductionPlanStandardProcessJsonObject(Kind(process.Material), process.Material.Guid, mode, choice, process.ModuleItemGuids.Select(g => g.ToString()).ToList(), endpoint);
            }

            #endregion
        }

        private static PlanMaterialKindJson Kind(MaterialKey material) => material.Kind == MaterialKind.Fluid ? PlanMaterialKindJson.Fluid : PlanMaterialKindJson.Item;
    }
}
