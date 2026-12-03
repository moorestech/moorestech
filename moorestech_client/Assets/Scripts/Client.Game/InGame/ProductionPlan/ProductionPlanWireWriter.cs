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
            var processes = plan.Processes.Where(p => !p.IsDefault).Select(ToJson).ToList();
            var nodes = plan.NodePositions.Select(n => new ProductionPlanNodePositionJsonObject(Kind(n.Material), n.Material.Guid, n.Position.x, n.Position.y)).ToList();
            return ProductionPlanMessagePack.FromJson(new ProductionPlanJsonObject(plan.PlanGuid, plan.Name, targets, belt, processes, nodes));

            #region Internal

            ProductionPlanProcessJsonObject ToJson(PlanProcessSetting process)
            {
                var (mode, choice) = process.Machine switch
                {
                    ManualRecipeChoice recipe => (PlanMachineModeJson.Recipe, recipe.RecipeGuid.ToString()),
                    ManualSourceChoice source => (PlanMachineModeJson.Source, source.BlockGuid.ToString()),
                    _ => (PlanMachineModeJson.Auto, (string)null),
                };
                var endpoint = process.Endpoint == ProcessEndpoint.Supply ? PlanEndpointJson.Supply : PlanEndpointJson.Produce;
                return new ProductionPlanProcessJsonObject(Kind(process.Material), process.Material.Guid, mode, choice, process.ModuleItemGuids.Select(g => g.ToString()).ToList(), endpoint);
            }

            #endregion
        }

        private static PlanMaterialKindJson Kind(MaterialKey material) => material.Kind == MaterialKind.Fluid ? PlanMaterialKindJson.Fluid : PlanMaterialKindJson.Item;
    }
}
