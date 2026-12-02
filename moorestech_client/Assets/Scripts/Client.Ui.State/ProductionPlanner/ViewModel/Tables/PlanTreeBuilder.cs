using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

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
            var inputsByConsumer = result.Edges.Where(e => e.Kind == PlanEdgeKind.Input).ToLookup(e => e.To);
            var byproducts = new ProductionByproductFlow(result);
            var atLimit = false;
            for (var i = 0; i < targets.Count && !atLimit; i++)
            {
                AddRow(MaterialKey.Item(targets[i].ItemGuid), targets[i].PerMinute, null, Array.Empty<bool>(), i < targets.Count - 1);
            }
            truncated = atLimit;
            return rows;

            #region Internal

            void AddRow(MaterialKey material, double perMinute, MaterialKey? suppliedMaterial, IReadOnlyList<bool> ancestorHasNext, bool hasNext)
            {
                // 上限に達した後で次の行があれば、画面で打ち切りを知らせる
                // Report truncation to the view only if there is a row past the limit
                if (rows.Count == MaxRows)
                {
                    atLimit = true;
                    return;
                }

                // 需要の枝には副産物を優先配分し、残りだけを直接生産とする
                // Demand branches consume by-products first, then use direct production for the balance
                var process = processes[material];
                var primaryRecycled = inputsByConsumer[material].Where(edge => edge.From.Equals(material)).Sum(edge => edge.PerMinute);
                var netOutput = Math.Max(0d, process.ProducedPerMinute - primaryRecycled);
                var supplies = byproducts.EdgesTo(material).Select(edge =>
                {
                    var recycled = inputsByConsumer[edge.From].Where(input => input.From.Equals(material)).Sum(input => input.PerMinute);
                    return (edge.From, recycled: Math.Min(edge.PerMinute, recycled), available: Math.Max(0d, edge.PerMinute - recycled));
                }).ToArray();
                var externalDemand = Math.Max(0d, process.DemandPerMinute - primaryRecycled - supplies.Sum(s => s.recycled));
                var available = supplies.Sum(s => s.available);
                var direct = Math.Min(netOutput, Math.Max(0d, externalDemand - available));
                var branchDemand = Math.Min(perMinute, externalDemand);
                var branchDirect = suppliedMaterial.HasValue ? perMinute : Portion(branchDemand, direct, externalDemand);
                var byproductAmount = suppliedMaterial.HasValue ? 0d : Portion(branchDemand, Math.Min(externalDemand, available), externalDemand);
                var suppliers = supplies.Where(s => 0d < byproductAmount && 0d < s.available).ToArray();

                // 枝が実際に請求した出力と、その出力の正味定格から台数を求める
                // Compare the allocated output directly with the net capacity for that output.
                var output = suppliedMaterial ?? material;
                var recipe = process.Process as RecipeProcess;
                var units = recipe == null ? 1d : recipe.Recipe.OutputPerCraft(output) * process.Modifiers.YieldOf(output) - recipe.Recipe.InputPerCraft(output);
                var hasDirectShare = 0d < branchDirect && 0d < units;
                var isCycle = path.Contains(material) || (!hasDirectShare && 0 < suppliers.Length && suppliers.All(s => path.Contains(s.From)));
                var count = !hasDirectShare ? 0d : !suppliedMaterial.HasValue && branchDirect == netOutput ? process.MachineCount
                    : recipe == null ? ProcessMachineMath.MachineCount(process.Process, branchDirect, process.Modifiers)
                    : ProcessMachineMath.CountForCraftUnits(recipe, branchDirect, units, process.Modifiers);
                var displayed = suppliedMaterial.HasValue ? ConvertUnits(branchDirect, recipe.Recipe.OutputPerCraft(material) * process.Modifiers.YieldOf(material), units) : perMinute;
                rows.Add(new PlanTreeRow(ancestorHasNext, hasNext, process, displayed, count, isCycle, suppliedMaterial.HasValue));
                // silent-ok: 循環を見つけた枝はここで終える / プレイヤーに該当行の循環表示が出る
                if (isCycle) return;

                // 供給元の枝では、その副産物を作ったレシピの稼働分を直接たどる
                // A supplier branch follows the share of the recipe run that created its by-product
                path.Add(material);
                var inputs = hasDirectShare ? inputsByConsumer[material].ToArray() : Array.Empty<PlanEdge>();
                var childAncestors = ancestorHasNext.Append(hasNext).ToArray();
                for (var i = 0; i < suppliers.Length && !atLimit; i++)
                {
                    var amount = Portion(byproductAmount, suppliers[i].available, available);
                    AddRow(suppliers[i].From, amount, material, childAncestors, i < suppliers.Length - 1 || 0 < inputs.Length);
                }
                for (var i = 0; i < inputs.Length && !atLimit; i++)
                {
                    var input = inputs[i].From;
                    var amount = ConvertUnits(branchDirect, recipe.Recipe.InputPerCraft(input), units);
                    AddRow(input, amount, null, childAncestors, i < inputs.Length - 1);
                }
                path.Remove(material);
            }

            // 全量を割り当てる枝では元の数値を保つ
            // Preserve the original quantity when the branch receives the entire share.
            double Portion(double amount, double part, double total) => total <= 0d ? 0d : ConvertUnits(amount, part, total);

            double ConvertUnits(double amount, double numerator, double denominator)
            {
                if (numerator == denominator) return amount;
                if (amount == denominator) return numerator;
                var product = amount * numerator;
                return double.IsInfinity(product) || product == 0d ? amount * (numerator / denominator) : product / denominator;
            }

            #endregion
        }
    }
}
