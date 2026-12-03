using System;
using System.Collections.Generic;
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

        private readonly Dictionary<MaterialKey, MaterialRunRatio> _primaryOutput = new();
        public IReadOnlyList<RegenerationRun> Runs { get; }
        public RegenerationFlows Flows { get; }

        public RegenerationRuns(IReadOnlyList<RegenerationRun> runs)
        {
            // 流量は RegenerationRun の導出をそのまま合算する（モジュールの追加出力も込み）
            // Sum the flows derived by RegenerationRun as they are (including extra output from modules)
            Runs = runs;
            var demand = new Dictionary<MaterialKey, MaterialRunRatio>();
            var supply = new Dictionary<MaterialKey, MaterialRunRatio>();
            foreach (var run in runs)
            {
                Add(_primaryOutput, run.Key.Material, run.Returned);
                foreach (var (material, perMinute) in run.Inputs()) Add(demand, material, perMinute);
                foreach (var (material, perMinute) in run.Outputs()) Add(supply, material, perMinute);
            }
            Flows = new RegenerationFlows(demand, supply);
        }

        public MaterialRunRatio ReturnedTo(MaterialKey material) => _primaryOutput.TryGetValue(material, out var amount) ? amount : default;

        public bool SameAs(RegenerationRuns other)
        {
            if (Runs.Count != other.Runs.Count) return false;
            for (var i = 0; i < Runs.Count; i++)
            {
                if (!Runs[i].Key.Equals(other.Runs[i].Key) || Runs[i].Runs.CompareTo(other.Runs[i].Runs) != 0) return false;
            }
            return true;
        }

        private static void Add(Dictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material, MaterialRunRatio addition)
            => amounts[material] = (amounts.TryGetValue(material, out var current) ? current : default) + addition;
    }
}
