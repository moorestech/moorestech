using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using static Client.Ui.State.ProductionPlanner.ViewModel.Tables.PlanTreeInputSupply;
using Ratio = Client.Ui.State.ProductionPlanner.Calculation.MaterialRunRatio;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    /// <summary>
    /// 目標から原料までの L 字ツリーの行（同じ素材も使い先ごとに別の行）
    /// Rows of the L-shaped tree from targets to raw materials (one row per consumer even for the same material)
    /// </summary>
    public static class PlanTreeBuilder
    {
        public const int MaxRows = 400;

        public static IReadOnlyList<PlanTreeRow> Build(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets, out bool truncated)
        {
            var rows = new List<PlanTreeRow>();
            var path = new HashSet<ProcessKey>();
            var processes = result.Processes.ToDictionary(p => p.Key);
            var inputsByConsumer = result.Edges.Where(edge => edge.Kind == PlanEdgeKind.Input).ToLookup(edge => edge.ToProcess);
            var inputSupply = new PlanTreeInputSupply(result);
            var byproducts = new ProductionByproductFlow(result);
            var atLimit = false;
            for (var i = 0; i < targets.Count && !atLimit; i++)
            {
                AddRow(ProcessKey.Standard(MaterialKey.Item(targets[i].ItemGuid)), Ratio.FromDouble(targets[i].PerMinute), null, false, false, null, Array.Empty<bool>(), i < targets.Count - 1);
            }
            truncated = atLimit;
            return rows;

            #region Internal

            void AddRow(ProcessKey key, Ratio perMinute, MaterialKey? suppliedMaterial, bool isByproductSource, bool isRecycled, RegenerationRun consumer, IReadOnlyList<bool> ancestorHasNext, bool hasNext)
            {
                // 上限に達した後で次の行があれば、末尾の案内を表示する
                // Report truncation to the view only if there is a row past the limit.
                if (rows.Count == MaxRows)
                {
                    atLimit = true;
                    return;
                }

                var process = processes[key];
                var material = key.Material;
                // 自工程の出力から再投入する分は、別の供給設備を使わない
                // Internally recycled output doesn't require additional supply equipment.
                if (isRecycled)
                {
                    rows.Add(new PlanTreeRow(ancestorHasNext, hasNext, process, perMinute.Runs, 0d, true, false, true, false));
                    return;
                }

                // 計算結果の丸め前の流量で、副産物・再生と直接生産の取り分を求める
                // Allocate by-products, regeneration and direct production using the solver's unrounded flows.
                var (primaryRecycled, netOutput) = OutputFlow(key, material, process.ExactProducedPerMinute);
                var supplies = byproducts.SuppliesTo(key).Select(edge =>
                {
                    var (recycled, available) = OutputFlow(edge.FromProcess, material, edge.ExactPerMinute);
                    return (from: edge.FromProcess, edge.Kind, recycled, available);
                }).ToArray();
                var externalDemand = Positive(process.ExactDemandPerMinute - primaryRecycled
                    - supplies.Aggregate(default(Ratio), (total, supply) => total + supply.recycled));
                var regenSupply = supplies.Where(edge => edge.from is RegenerationProcessKey).Aggregate(default(Ratio), (sum, edge) => sum + edge.available);
                var ordinarySupply = supplies.Where(edge => edge.from is StandardProcessKey).Aggregate(default(Ratio), (sum, edge) => sum + edge.available);
                var (direct, ordinaryAmount, regenAmount) = inputSupply.Split(material, perMinute, externalDemand, ordinarySupply, regenSupply, netOutput, consumer);
                var branchDirect = suppliedMaterial.HasValue ? perMinute : direct;
                var suppliers = supplies.Select(edge => (edge.from, edge.Kind, amount: suppliedMaterial.HasValue ? default : edge.from is RegenerationProcessKey
                    ? Portion(regenAmount, edge.available, regenSupply) : Portion(ordinaryAmount, edge.available, ordinarySupply))).Where(edge => 0 < edge.amount.Sign).ToArray();

                // 画面用に丸めるのは行を作る時だけ。子には換算前の比を保って渡す
                // Round for display at the row boundary only; keep the exact conversion in each child branch.
                var output = suppliedMaterial ?? material;
                var recipe = process.Process as RecipeProcess;
                var units = recipe == null ? Ratio.FromDouble(1d) : process.IsRegeneration ? process.Regeneration.ExternalOutputOf(output) / process.Regeneration.Runs
                    : OutputUnits(process, recipe, output) - Ratio.FromDouble(recipe.Recipe.InputPerCraft(output));
                var hasDirectShare = 0 < branchDirect.Sign && 0 < units.Sign;
                var isAncestorReference = path.Contains(key);
                var isCycle = isAncestorReference || (!hasDirectShare && 0 < suppliers.Length && suppliers.All(supply => path.Contains(supply.from)));
                var count = hasDirectShare && !isAncestorReference ? MachineCount(process, branchDirect, units) : 0d;
                var displayed = suppliedMaterial.HasValue ? Portion(branchDirect, OutputUnits(process, recipe, material), units) : perMinute;
                // 供給の札は入ってきた辺で決め、再生の札とは独立させる
                // The incoming edge determines the supplier badge independently of the regeneration badge.
                rows.Add(new PlanTreeRow(ancestorHasNext, hasNext, process, displayed.Runs, count, isCycle, isByproductSource, false, isAncestorReference));
                // silent-ok: 循環を見つけた枝はここで終える / プレイヤーに該当行の循環表示が出る
                if (isCycle) return;

                path.Add(key);
                var inputs = hasDirectShare && recipe != null ? InputBranches(process, recipe) : new List<(MaterialKey material, Ratio units, bool recycled)>();
                var childAncestors = ancestorHasNext.Append(hasNext).ToArray();
                for (var i = 0; i < suppliers.Length && !atLimit; i++)
                {
                    var amount = suppliers[i].amount;
                    AddRow(suppliers[i].from, amount, material, suppliers[i].Kind == PlanEdgeKind.Byproduct, false, null, childAncestors, i < suppliers.Length - 1 || 0 < inputs.Count);
                }
                for (var i = 0; i < inputs.Count && !atLimit; i++)
                {
                    var input = inputs[i];
                    AddRow(ProcessKey.Standard(input.material), Portion(branchDirect, input.units, units), null, false, input.recycled, process.Regeneration, childAncestors, i < inputs.Count - 1);
                }
                path.Remove(key);
            }

            (Ratio Recycled, Ratio External) OutputFlow(ProcessKey producer, MaterialKey material, Ratio output)
            {
                if (processes[producer].Regeneration is {} run) return (run.ReusedInputOf(material), run.ExternalOutputOf(material));
                var input = inputsByConsumer[producer].Where(edge => edge.FromProcess.Material.Equals(material))
                    .Aggregate(default(Ratio), (total, edge) => total + edge.ExactPerMinute);
                var recycled = Minimum(input, output);
                return (recycled, Positive(output - recycled));
            }

            List<(MaterialKey material, Ratio units, bool recycled)> InputBranches(ProcessResult process, RecipeProcess recipe)
            {
                var branches = new List<(MaterialKey, Ratio, bool)>();
                foreach (var edge in inputsByConsumer[process.Key])
                {
                    // 部分的に再投入できる場合は、外部に要求する不足分の枝を残す
                    // Preserve a separate external branch for any shortfall after internal recycling.
                    var inputMaterial = edge.FromProcess.Material;
                    var input = Ratio.FromDouble(recipe.Recipe.InputPerCraft(inputMaterial));
                    var run = process.Regeneration;
                    var reused = run == null ? Minimum(input, OutputUnits(process, recipe, inputMaterial)) : run.ReusedInputOf(inputMaterial) / run.Runs;
                    var external = run == null ? input - reused : run.ExternalInputOf(inputMaterial) / run.Runs;
                    if (0 < reused.Sign) branches.Add((inputMaterial, reused, true));
                    if (reused.Sign == 0 || 0 < external.Sign) branches.Add((inputMaterial, external, false));
                }
                return branches;
            }

            double MachineCount(ProcessResult process, Ratio amount, Ratio units)
            {
                var runs = amount / units;
                return process.Process switch
                {
                    RecipeProcess recipe => runs.MachineCount(recipe.Recipe.CycleTicks(process.Modifiers.TimeMultiplier), amount, units),
                    SourceProcess source => runs.EquipmentCountForCapacity(source.Source.CapacityNumerator, source.Source.CapacityDivisor),
                    _ => 0d,
                };
            }

            #endregion
        }

        private static Ratio OutputUnits(ProcessResult process, RecipeProcess recipe, MaterialKey material)
            => process.IsRegeneration ? RegenerationRun.OutputPerRun(recipe, process.Modifiers, material) : Ratio.FromDouble(recipe.Recipe.OutputPerCraft(material) * process.Modifiers.YieldOf(material));

    }
}
