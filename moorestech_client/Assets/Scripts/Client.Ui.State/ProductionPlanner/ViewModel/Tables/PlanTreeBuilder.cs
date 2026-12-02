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
            var path = new HashSet<MaterialKey>();
            var processes = result.Processes.ToDictionary(p => p.Process.Material);
            var inputsByConsumer = result.Edges.Where(edge => edge.Kind == PlanEdgeKind.Input).ToLookup(edge => edge.To);
            var byproducts = new ProductionByproductFlow(result);
            var atLimit = false;
            for (var i = 0; i < targets.Count && !atLimit; i++)
            {
                AddRow(MaterialKey.Item(targets[i].ItemGuid), Ratio.FromDouble(targets[i].PerMinute), null, false, Array.Empty<bool>(), i < targets.Count - 1);
            }
            truncated = atLimit;
            return rows;

            #region Internal

            void AddRow(MaterialKey material, Ratio perMinute, MaterialKey? suppliedMaterial, bool isRecycled, IReadOnlyList<bool> ancestorHasNext, bool hasNext)
            {
                // 上限に達した後で次の行があれば、末尾の案内を表示する
                // Report truncation to the view only if there is a row past the limit.
                if (rows.Count == MaxRows)
                {
                    atLimit = true;
                    return;
                }

                var process = processes[material];
                // 自工程の出力から再投入する分は、別の供給設備を使わない
                // Internally recycled output doesn't require additional supply equipment.
                if (isRecycled)
                {
                    rows.Add(new PlanTreeRow(ancestorHasNext, hasNext, process, perMinute.Runs, 0d, true, false, true));
                    return;
                }

                // 需要の枝には外部へ回せる副産物を優先し、残りだけを直接生産とする
                // Allocate external by-products before assigning the balance to direct production.
                var primaryRecycled = RecycledFlow(material, material, Ratio.FromDouble(process.ProducedPerMinute));
                var netOutput = Positive(Ratio.FromDouble(process.ProducedPerMinute) - primaryRecycled);
                var supplies = byproducts.EdgesTo(material).Select(edge =>
                {
                    var produced = Ratio.FromDouble(edge.PerMinute);
                    var recycled = RecycledFlow(edge.From, material, produced);
                    return (edge.From, recycled, available: Positive(produced - recycled));
                }).ToArray();
                var externalDemand = Positive(Ratio.FromDouble(process.DemandPerMinute) - primaryRecycled
                    - supplies.Aggregate(default(Ratio), (total, supply) => total + supply.recycled));
                var available = supplies.Aggregate(default(Ratio), (total, supply) => total + supply.available);
                var direct = Minimum(netOutput, Positive(externalDemand - available));
                var branchDemand = Minimum(perMinute, externalDemand);
                var branchDirect = suppliedMaterial.HasValue ? perMinute : Portion(branchDemand, direct, externalDemand);
                var byproductAmount = suppliedMaterial.HasValue ? default : Portion(branchDemand, Minimum(externalDemand, available), externalDemand);
                var suppliers = supplies.Where(supply => byproductAmount.Sign > 0 && supply.available.Sign > 0).ToArray();

                // 画面用に丸めるのは行を作る時だけ。子には換算前の比を保って渡す
                // Round for display at the row boundary only; keep the exact conversion in each child branch.
                var output = suppliedMaterial ?? material;
                var recipe = process.Process as RecipeProcess;
                var units = recipe == null ? Ratio.FromDouble(1d) : OutputUnits(process, recipe, output) - Ratio.FromDouble(recipe.Recipe.InputPerCraft(output));
                var hasDirectShare = branchDirect.Sign > 0 && units.Sign > 0;
                var isCycle = path.Contains(material) || (!hasDirectShare && suppliers.Length > 0 && suppliers.All(supply => path.Contains(supply.From)));
                var count = hasDirectShare ? MachineCount(process, branchDirect, units) : 0d;
                var displayed = suppliedMaterial.HasValue ? Portion(branchDirect, OutputUnits(process, recipe, material), units) : perMinute;
                rows.Add(new PlanTreeRow(ancestorHasNext, hasNext, process, displayed.Runs, count, isCycle, suppliedMaterial.HasValue, false));
                // silent-ok: 循環を見つけた枝はここで終える / プレイヤーに該当行の循環表示が出る
                if (isCycle) return;

                path.Add(material);
                var inputs = hasDirectShare && recipe != null ? InputBranches(process, recipe) : new List<(MaterialKey material, Ratio units, bool recycled)>();
                var childAncestors = ancestorHasNext.Append(hasNext).ToArray();
                for (var i = 0; i < suppliers.Length && !atLimit; i++)
                {
                    var amount = Portion(byproductAmount, suppliers[i].available, available);
                    AddRow(suppliers[i].From, amount, material, false, childAncestors, i < suppliers.Length - 1 || inputs.Count > 0);
                }
                for (var i = 0; i < inputs.Count && !atLimit; i++)
                {
                    var input = inputs[i];
                    AddRow(input.material, Portion(branchDirect, input.units, units), null, input.recycled, childAncestors, i < inputs.Count - 1);
                }
                path.Remove(material);
            }

            Ratio RecycledFlow(MaterialKey producer, MaterialKey material, Ratio output)
            {
                var input = inputsByConsumer[producer].Where(edge => edge.From.Equals(material))
                    .Aggregate(default(Ratio), (total, edge) => total + Ratio.FromDouble(edge.PerMinute));
                return Minimum(input, output);
            }

            List<(MaterialKey material, Ratio units, bool recycled)> InputBranches(ProcessResult process, RecipeProcess recipe)
            {
                var branches = new List<(MaterialKey, Ratio, bool)>();
                foreach (var edge in inputsByConsumer[process.Process.Material])
                {
                    // 部分的に再投入できる場合は、外部に要求する不足分の枝を残す
                    // Preserve a separate external branch for any shortfall after internal recycling.
                    var input = Ratio.FromDouble(recipe.Recipe.InputPerCraft(edge.From));
                    var reused = Minimum(input, OutputUnits(process, recipe, edge.From));
                    if (reused.Sign > 0) branches.Add((edge.From, reused, true));
                    if (reused.Sign == 0 || input.CompareTo(reused) > 0) branches.Add((edge.From, input - reused, false));
                }
                return branches;
            }

            #endregion
        }

        private static Ratio OutputUnits(ProcessResult process, RecipeProcess recipe, MaterialKey material)
            => Ratio.FromDouble(recipe.Recipe.OutputPerCraft(material) * process.Modifiers.YieldOf(material));

        private static Ratio Minimum(Ratio first, Ratio second) => first.CompareTo(second) <= 0 ? first : second;

        private static Ratio Positive(Ratio amount) => amount.Sign > 0 ? amount : default;

        private static Ratio Portion(Ratio amount, Ratio part, Ratio total) => total.Sign <= 0 ? default : amount * part / total;

        private static double MachineCount(ProcessResult process, Ratio amount, Ratio units)
        {
            var runs = amount / units;
            return process.Process switch
            {
                RecipeProcess recipe => runs.MachineCount(recipe.Recipe.CycleTicks(process.Modifiers.TimeMultiplier), amount, units),
                SourceProcess source => (runs * Ratio.FromDouble(source.Source.CapacityDivisor) / Ratio.FromDouble(source.Source.CapacityNumerator)).EquipmentCount(),
                _ => 0d,
            };
        }
    }
}
