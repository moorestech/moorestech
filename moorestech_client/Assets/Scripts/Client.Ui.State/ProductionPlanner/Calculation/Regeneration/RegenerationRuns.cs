using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 計画の再生工程の一覧と、それが足す流量
    /// The plan's regeneration processes and the flows they add
    /// </summary>
    internal sealed class RegenerationRuns
    {
        public static readonly RegenerationRuns None = new(Array.Empty<RegenerationRun>());

        public IReadOnlyList<RegenerationRun> Runs { get; }
        public RegenerationFlows Flows { get; }

        public RegenerationRuns(IReadOnlyList<RegenerationRun> runs)
        {
            // 再生工程の導出流量を追加出力ごと合算
            // Sum the flows derived by each regeneration run, including extra output from modules.
            Runs = runs;
            var demand = new Dictionary<MaterialKey, MaterialRunRatio>();
            var supply = new Dictionary<MaterialKey, MaterialRunRatio>();
            foreach (var run in runs)
            {
                foreach (var (material, perMinute) in run.Inputs()) Add(demand, material, perMinute);
                foreach (var (material, perMinute) in run.Outputs()) Add(supply, material, perMinute);
            }
            Flows = new RegenerationFlows(demand, supply);

            #region Internal

            static void Add(Dictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material, MaterialRunRatio addition)
                => amounts[material] = (amounts.TryGetValue(material, out var current) ? current : default) + addition;

            #endregion
        }

        internal void AllocateInputs(ProcessTable table)
        {
            var supply = new Dictionary<MaterialKey, MaterialRunRatio>();
            foreach (var run in Runs)
            foreach (var material in run.CreditedOutputMaterials(table))
            {
                supply.TryGetValue(material, out var total);
                supply[material] = total + run.ExternalOutputOf(material);
            }
            foreach (var run in Runs) run.AllocateInputs(supply);
        }

        internal RegenerationRuns Midpoint(RegenerationRuns other)
        {
            var midpoint = new List<RegenerationRun>();
            foreach (var group in Runs.Concat(other.Runs).GroupBy(run => run.Key))
            {
                var model = group.First();
                // silent-ok: 異なるレベルの加工回数は平均できない / 割当を続け、上限で警告する
                if (group.Any(run => run.Process.Recipe != model.Process.Recipe)) return null;
                var total = group.Aggregate(default(MaterialRunRatio), (sum, run) => sum + run.Runs);
                midpoint.Add(model.WithRuns(total / MaterialRunRatio.FromDouble(2d)));
            }
            return new RegenerationRuns(midpoint);
        }

        public bool SameAs(RegenerationRuns other)
        {
            if (!SameRecipesAs(other)) return false;
            for (var i = 0; i < Runs.Count; i++)
            {
                if (Runs[i].Runs.CompareTo(other.Runs[i].Runs) != 0) return false;
            }
            return true;
        }

        internal bool SameRecipesAs(RegenerationRuns other)
        {
            if (Runs.Count != other.Runs.Count) return false;
            for (var i = 0; i < Runs.Count; i++)
            {
                if (!Runs[i].Key.Equals(other.Runs[i].Key) || Runs[i].Process.Recipe != other.Runs[i].Process.Recipe) return false;
            }
            return true;
        }

        internal RegenerationRuns SupportableSubsetOf(RegenerationRuns requested)
        {
            var available = Runs.ToDictionary(run => run.Key);
            var supported = new List<RegenerationRun>();
            // 直近の照合で支えられた工程に、照合時の回収・補助原料の区分を使う
            // Keep supported rates and take their spent and auxiliary input classifications from the latest check.
            foreach (var run in requested.Runs)
            {
                if (available.TryGetValue(run.Key, out var allocation) && allocation.Process.Recipe == run.Process.Recipe &&
                    run.Runs.CompareTo(allocation.Runs) <= 0)
                    supported.Add(allocation.WithRuns(run.Runs));
            }
            return new RegenerationRuns(supported);
        }
    }
}
