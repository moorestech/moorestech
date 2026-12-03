using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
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
            var allocated = result.Processes.Where(process => process.IsRegeneration)
                .SelectMany(process => process.Regeneration.Inputs().Select(input => (input.Material,
                    external: input.PerMinute - process.Regeneration.ReusedInputOf(input.Material), regen: process.Regeneration.RegeneratedInputOf(input.Material))))
                .ToLookup(input => input.Material);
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
                var primaryRecycled = RecycledFlow(key, material, process.ExactProducedPerMinute);
                var netOutput = Positive(process.ExactProducedPerMinute - primaryRecycled);
                var supplies = byproducts.SuppliesTo(key).Select(edge =>
                {
                    var produced = edge.ExactPerMinute;
                    var recycled = RecycledFlow(edge.FromProcess, material, produced);
                    return (from: edge.FromProcess, edge.Kind, recycled, available: Positive(produced - recycled));
                }).ToArray();
                var externalDemand = Positive(process.ExactDemandPerMinute - primaryRecycled
                    - supplies.Aggregate(default(Ratio), (total, supply) => total + supply.recycled));
                var regenSupply = supplies.Where(edge => edge.from is RegenerationProcessKey).Aggregate(default(Ratio), (sum, edge) => sum + edge.available);
                var ordinarySupply = supplies.Where(edge => edge.from is StandardProcessKey).Aggregate(default(Ratio), (sum, edge) => sum + edge.available);
                var branchDemand = Minimum(perMinute, externalDemand);
                var regenAmount = Portion(branchDemand, Minimum(externalDemand, regenSupply + ordinarySupply), externalDemand);
                regenAmount = Portion(regenAmount, regenSupply, regenSupply + ordinarySupply);
                var ordinaryAmount = Portion(branchDemand, Minimum(externalDemand, regenSupply + ordinarySupply), externalDemand) - regenAmount;
                if (allocated.Contains(material) && !suppliedMaterial.HasValue)
                {
                    // 回収・補助原料は確定した由来を使い、残りの需要に未割当の供給を配る
                    // Honor assigned input origins and distribute only the remaining supply across other consumers.
                    var reserved = allocated[material].Aggregate(default(Ratio), (sum, input) => sum + input.regen);
                    var totalInputs = allocated[material].Aggregate(default(Ratio), (sum, input) => sum + input.external);
                    regenAmount = consumer == null
                        ? Portion(branchDemand, Minimum(Positive(externalDemand - totalInputs), Positive(regenSupply - reserved)), externalDemand - totalInputs)
                        : Portion(branchDemand, consumer.RegeneratedInputOf(material), consumer.Runs * RegenerationRun.InputPerRun(consumer.Process, material) - consumer.ReusedInputOf(material));
                    var ordinaryDemand = Positive(externalDemand - reserved - Minimum(Positive(externalDemand - totalInputs), Positive(regenSupply - reserved)));
                    ordinaryAmount = Portion(branchDemand - regenAmount, Minimum(ordinaryDemand, ordinarySupply), ordinaryDemand);
                }
                var branchDirect = suppliedMaterial.HasValue ? perMinute : Minimum(netOutput, Positive(branchDemand - regenAmount - ordinaryAmount));
                var suppliers = supplies.Select(edge => (edge.from, edge.Kind, amount: suppliedMaterial.HasValue ? default : edge.from is RegenerationProcessKey
                    ? Portion(regenAmount, edge.available, regenSupply) : Portion(ordinaryAmount, edge.available, ordinarySupply))).Where(edge => 0 < edge.amount.Sign).ToArray();

                // 画面用に丸めるのは行を作る時だけ。子には換算前の比を保って渡す
                // Round for display at the row boundary only; keep the exact conversion in each child branch.
                var output = suppliedMaterial ?? material;
                var recipe = process.Process as RecipeProcess;
                var units = recipe == null ? Ratio.FromDouble(1d) : OutputUnits(process, recipe, output) - (process.IsRegeneration ? process.Regeneration.ReusedInputOf(output) / process.Regeneration.Runs : Ratio.FromDouble(recipe.Recipe.InputPerCraft(output)));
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

            Ratio RecycledFlow(ProcessKey producer, MaterialKey material, Ratio output)
            {
                if (processes[producer].IsRegeneration) return processes[producer].Regeneration.ReusedInputOf(material);
                var input = inputsByConsumer[producer].Where(edge => edge.FromProcess.Material.Equals(material))
                    .Aggregate(default(Ratio), (total, edge) => total + edge.ExactPerMinute);
                return Minimum(input, output);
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
                    var reused = process.IsRegeneration
                        ? Portion(input, process.Regeneration.ReusedInputOf(inputMaterial), edge.ExactPerMinute)
                        : Minimum(input, OutputUnits(process, recipe, inputMaterial));
                    if (0 < reused.Sign) branches.Add((inputMaterial, reused, true));
                    if (reused.Sign == 0 || 0 < input.CompareTo(reused)) branches.Add((inputMaterial, input - reused, false));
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

        private static Ratio Minimum(Ratio first, Ratio second) => first.CompareTo(second) <= 0 ? first : second;

        private static Ratio Positive(Ratio amount) => amount.Sign > 0 ? amount : default;

        private static Ratio Portion(Ratio amount, Ratio part, Ratio total) => total.Sign <= 0 ? default : amount * part / total;
    }
}
