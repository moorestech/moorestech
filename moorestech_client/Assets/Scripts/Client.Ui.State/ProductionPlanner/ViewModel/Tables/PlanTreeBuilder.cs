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

        public static IReadOnlyList<PlanTreeRow> Build(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets) => Build(result, targets, out _);

        public static IReadOnlyList<PlanTreeRow> Build(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets, out bool truncated)
        {
            var rows = new List<PlanTreeRow>();
            var path = new HashSet<MaterialKey>();
            var processes = result.Processes.ToDictionary(p => p.Process.Material);
            var inputsByConsumer = result.Edges.Where(e => e.Kind == PlanEdgeKind.Input).ToLookup(e => e.To);
            var byproductsByRecipient = result.Edges.Where(e => e.Kind == PlanEdgeKind.Byproduct).ToLookup(e => e.To);
            var atLimit = false;
            for (var i = 0; i < targets.Count && !atLimit; i++)
            {
                AddRow(MaterialKey.Item(targets[i].ItemGuid), targets[i].PerMinute, System.Array.Empty<bool>(), i < targets.Count - 1);
            }
            truncated = atLimit;
            return rows;

            #region Internal

            void AddRow(MaterialKey material, double perMinute, IReadOnlyList<bool> ancestorHasNext, bool hasNext)
            {
                // 上限に達した後で次の行があれば、画面で打ち切りを知らせる
                // Report truncation to the view only if there is a row past the limit
                if (rows.Count == MaxRows)
                {
                    atLimit = true;
                    return;
                }

                // 計算結果は目標と入力の工程を必ず含む
                // The calculation contains a process for every target and input
                var process = processes[material];
                var share = 0d < process.ProducedPerMinute ? perMinute / process.ProducedPerMinute : 0d;
                // 自前の生産がなく祖先の副産物で賄う枝も、そこで循環を示す
                // A leaf supplied by an ancestor's by-product also closes a loop
                var isCycle = path.Contains(material)
                    || (process.ProducedPerMinute <= 0d && byproductsByRecipient[material].Any(edge => path.Contains(edge.From)));
                rows.Add(new PlanTreeRow(ancestorHasNext.Count, ancestorHasNext, hasNext, material, process, perMinute, process.MachineCount * share, isCycle));
                // silent-ok: 循環を見つけた枝はここで終える / プレイヤーに該当行の循環表示が出る
                if (isCycle) return;

                // 親の必要量に応じて、この枝が消費する入力の量を求める
                // Scale each input to the share consumed by this branch
                path.Add(material);
                var inputs = inputsByConsumer[material].ToArray();
                var childAncestors = ancestorHasNext.Append(hasNext).ToArray();
                for (var i = 0; i < inputs.Length && !atLimit; i++)
                {
                    AddRow(inputs[i].From, inputs[i].PerMinute * share, childAncestors, i < inputs.Length - 1);
                }
                path.Remove(material);
            }

            #endregion
        }
    }
}
