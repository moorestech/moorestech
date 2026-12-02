using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 計画1件を解き、工程ごとの台数・動力と矢印ごとのベルト本数を出す
    /// Solves one plan into per-process machine counts and drive, and per-arrow belt counts
    /// </summary>
    public static class ProductionPlanCalculator
    {
        public static ProductionPlanResult Calculate(ProductionCatalog catalog, ProductionPlanSnapshot plan)
        {
            var table = new ProcessTable(catalog, plan);
            var solution = DemandSolver.Solve(plan.Targets, table);
            var hasBelt = table.TryGetBelt(out var belt);
            var targets = new HashSet<MaterialKey>(plan.Targets.Select(t => MaterialKey.Item(t.ItemGuid)));

            var owners = solution.RunRate.Keys.Where(key => table.Get(key) is RecipeProcess)
                .ToDictionary(key => ((RecipeProcess)table.Get(key)).Recipe, key => key);
            var processes = solution.Materials.Select(BuildProcess).ToList();
            return new ProductionPlanResult(solution.Status, processes, BuildEdges(), SumPower());

            #region Internal

            ProcessResult BuildProcess(MaterialKey material)
            {
                // 作った量は 稼働量×1 回の出力（取り方などは稼働量そのもの）。余剰は 作った量＋副産物−需要
                // Produced is run rate × output per craft (or the run rate itself); surplus is produced + by-products − demand
                var process = table.Get(material);
                var runRate = Value(solution.RunRate, material);
                var demand = Value(solution.GrossDemand, material);
                var modifiers = table.ModifiersOf(material);
                var produced = process is RecipeProcess r ? runRate * r.Recipe.OutputPerCraft(material) * modifiers.YieldOf(material) : runRate;
                var surplus = Math.Max(0d, produced + Value(solution.ByproductCredit, material) - demand);
                var count = ProcessMachineMath.MachineCount(process, runRate, modifiers);
                var owner = process is RecipeProcess active && owners.TryGetValue(active.Recipe, out var source) ? source : material;
                return new ProcessResult(process, owner, produced, demand, surplus, count, Power(process, count, modifiers), targets.Contains(material));
            }

            List<PlanEdge> BuildEdges()
            {
                var flows = new List<(MaterialKey from, MaterialKey to, double amount, PlanEdgeKind kind)>();
                foreach (var material in solution.Materials)
                {
                    if (table.Get(material) is not RecipeProcess recipe) continue;
                    var runRate = Value(solution.RunRate, material);
                    if (runRate <= 0d) continue;
                    var modifiers = table.ModifiersOf(material);
                    foreach (var input in recipe.Recipe.Inputs) flows.Add((input.Material, material, input.Amount * runRate, PlanEdgeKind.Input));
                    foreach (var output in recipe.Recipe.Outputs)
                    {
                        if (!output.Material.Equals(material)) flows.Add((material, output.Material, ProcessMachineMath.OutputPerMinute(output, modifiers, runRate), PlanEdgeKind.Byproduct));
                    }
                }
                return flows.GroupBy(flow => (flow.from, flow.to, flow.kind))
                    .Select(group => Edge(group.Key.from, group.Key.to, group.Sum(flow => flow.amount), group.Key.kind)).ToList();
            }

            PlanEdge Edge(MaterialKey from, MaterialKey to, double perMinute, PlanEdgeKind kind)
            {
                // ベルトは運ぶ素材がアイテムの矢印にだけ数える
                // Belts are counted only on arrows that carry items
                var carried = kind == PlanEdgeKind.Input ? from : to;
                EdgeBeltLoad load = carried.Kind == MaterialKind.Fluid ? FluidLoad.Instance
                    : hasBelt ? new ItemBeltLoad(ProcessMachineMath.Ceiling(perMinute / belt.ItemsPerMinute))
                    : NoBeltLoad.Instance;
                return new PlanEdge(from, to, perMinute, kind, load);
            }

            PowerTotals SumPower()
            {
                var gear = processes.Where(p => 0d < p.Power.GearTorque)
                    .GroupBy(p => p.Power.GearRpm)
                    .OrderBy(g => g.Key)
                    .Select(g => new GearRpmTotal(g.Key, g.Sum(p => p.Power.GearTorque)))
                    .ToList();
                return new PowerTotals(processes.Sum(p => p.Power.ElectricWatts), gear);
            }

            double Value(IReadOnlyDictionary<MaterialKey, double> map, MaterialKey material) => map.TryGetValue(material, out var value) ? value : 0d;

            ProcessPower Power(ResolvedProcess process, double count, ProcessModifiers modifiers)
            {
                // 電力は切り上げた台数で数える（稼働率で割り引かない。裁定「切り上げた台数で数える」）
                // Drive is counted on the rounded-up machine count (not discounted by utilisation; ruling "count rounded-up machines")
                if (!ProcessMachineMath.TryGetMachine(process, out var machine)) return ProcessPower.None;
                var ceiling = ProcessMachineMath.Ceiling(count);
                return machine.Power.ForMachines(ceiling, modifiers.PowerMultiplier);
            }

            #endregion
        }

    }
}
