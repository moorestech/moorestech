using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 工程別の台数と動力／矢印別のベルト本数
    /// Machine counts and power by process / Belt counts by edge
    /// </summary>
    public static class ProductionPlanCalculator
    {
        public static ProductionPlanResult Calculate(ProductionCatalog catalog, ProductionPlanSnapshot plan)
        {
            var table = new ProcessTable(catalog, plan);
            var (solution, regeneration) = RegenerationBalance.Solve(catalog, plan.Targets, table);
            regeneration.AllocateInputs(table);
            var hasBelt = table.TryGetBelt(out var belt);
            var targets = new HashSet<MaterialKey>(plan.Targets.Select(t => MaterialKey.Item(t.ItemGuid)));

            var owners = solution.RecipeOwners(table);
            // 素材の通常工程の直後に再生工程を並べる
            // Place regeneration directly after the material's standard process.
            var processes = new List<ProcessResult>();
            foreach (var material in solution.Materials)
            {
                processes.Add(BuildProcess(material));
                foreach (var run in regeneration.Runs.Where(run => run.Key.Material.Equals(material))) processes.Add(BuildRegeneration(run));
            }
            return new ProductionPlanResult(solution.Status, processes, BuildEdges(), SumPower());

            #region Internal

            ProcessResult BuildProcess(MaterialKey material)
            {
                // 作った量は 稼働量×1 回の出力（取り方などは稼働量そのもの）。余剰は 作った量＋副産物と再生の充当−需要
                // Produced is run rate × output per craft (or the run rate itself); surplus is produced + by-product and regeneration credit − demand
                var process = table.Get(material);
                var runRate = Value(solution.RunRate, material);
                var demand = solution.ExactDemand.TryGetValue(material, out var exactDemand)
                    ? exactDemand : MaterialRunRatio.FromDouble(Value(solution.GrossDemand, material));
                var modifiers = table.ModifiersOf(material);
                var produced = process is RecipeProcess r ? Flow(material, runRate, r.Recipe.OutputPerCraft(material), modifiers.YieldOf(material)) : Flow(material, runRate, 1d, 1d);
                var uncredited = regeneration.Flows.UncreditedSupplyOf(material, table).Runs;
                var surplus = Math.Max(0d, produced.Runs + Value(solution.ByproductCredit, material) - demand.Runs) + uncredited;
                var count = Value(solution.MachineCounts, material);
                var owner = process is RecipeProcess active && owners.TryGetValue(active.Recipe, out var source) ? source : material;
                return new ProcessResult(process, ProcessKey.Standard(owner), produced, demand, surplus, count, modifiers, Power(process, count, modifiers), targets.Contains(material));
            }

            ProcessResult BuildRegeneration(RegenerationRun run)
            {
                // 台数と動力は再生の設定のモジュールで数える（量は RegenerationRun の導出）
                // Count machines and drive with the regeneration settings' modules (amounts come from RegenerationRun)
                var count = run.Runs.MachineCount(run.Process.Recipe.CycleTicks(run.Modifiers.TimeMultiplier), run.Returned, RegenerationRun.OutputPerRun(run.Process, run.Modifiers, run.Key.Material));
                return new ProcessResult(run, count, Power(run.Process, count, run.Modifiers));
            }

            List<PlanEdge> BuildEdges()
            {
                var flows = new List<(ProcessKey from, ProcessKey to, MaterialRunRatio amount, PlanEdgeKind kind)>();
                foreach (var material in solution.Materials)
                {
                    if (table.Get(material) is not RecipeProcess recipe) continue;
                    var runRate = Value(solution.RunRate, material);
                    if (runRate <= 0d) continue;
                    var modifiers = table.ModifiersOf(material);
                    var self = ProcessKey.Standard(material);
                    foreach (var input in recipe.Recipe.Inputs) flows.Add((ProcessKey.Standard(input.Material), self, Flow(material, runRate, input.Amount, 1d), PlanEdgeKind.Input));
                    foreach (var output in recipe.Recipe.Outputs)
                    {
                        if (!output.Material.Equals(material)) flows.Add((self, ProcessKey.Standard(output.Material), Flow(material, runRate, output.Amount, modifiers.YieldOf(output.Material)), PlanEdgeKind.Byproduct));
                    }
                }
                // 再生は 入力→再生工程→素材の通常工程。素材以外の出力は副産物として流す
                // Regeneration flows inputs -> regeneration -> the material's standard process; other outputs flow as by-products
                foreach (var run in regeneration.Runs)
                {
                    foreach (var (input, perMinute) in run.Inputs()) flows.Add((ProcessKey.Standard(input), run.Key, perMinute, PlanEdgeKind.Input));
                    foreach (var (output, perMinute) in run.Outputs())
                    {
                        var kind = output.Equals(run.Key.Material) ? PlanEdgeKind.Regeneration : PlanEdgeKind.Byproduct;
                        flows.Add((run.Key, ProcessKey.Standard(output), perMinute, kind));
                    }
                }
                return flows.GroupBy(flow => (flow.from, flow.to, flow.kind))
                    .Select(group => Edge(group.Key.from, group.Key.to, group.Aggregate(default(MaterialRunRatio), (total, flow) => total + flow.amount), group.Key.kind)).ToList();
            }

            MaterialRunRatio Flow(MaterialKey owner, double runs, double units, double yieldMultiplier)
            {
                if (!solution.ExactRates.TryGetValue(owner, out var exact)) return MaterialRunRatio.FromDouble(ProcessMachineMath.MultiplyFlow(runs, units * yieldMultiplier));
                return exact * MaterialRunRatio.FromDouble(units) * MaterialRunRatio.FromDouble(yieldMultiplier);
            }

            PlanEdge Edge(ProcessKey from, ProcessKey to, MaterialRunRatio perMinute, PlanEdgeKind kind)
            {
                // アイテムの矢印だけ本数を算出。運ぶ素材は入力なら出どころ、副産物と再生なら行き先
                // Count belts on item edges only; the carried material is the source for inputs and the destination otherwise
                var carried = kind == PlanEdgeKind.Input ? from.Material : to.Material;
                EdgeBeltLoad load = carried.Kind == MaterialKind.Fluid ? FluidLoad.Instance
                    : hasBelt ? new ItemBeltLoad(ProcessMachineMath.Ceiling(perMinute.EquipmentCountForCapacity(belt.ItemsPerMinute, 1d)))
                    : NoBeltLoad.Instance;
                // 手動素材への再生副産物も描き、需要への充当だけ止める
                // Draw regeneration by-products for manual materials while excluding them from demand credit.
                var creditsDemand = from is StandardProcessKey || kind == PlanEdgeKind.Input || table.IsAutoChoice(to.Material);
                return new PlanEdge(from, to, perMinute, kind, load, creditsDemand);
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
