using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    public sealed class GearRpmTotal
    {
        public double Rpm { get; }
        public double Torque { get; }

        public GearRpmTotal(double rpm, double torque)
        {
            Rpm = rpm;
            Torque = torque;
        }
    }

    public sealed class PowerTotals
    {
        public double ElectricWatts { get; }
        public IReadOnlyList<GearRpmTotal> GearByRpm { get; }
        public double GearPower => GearByRpm.Sum(g => g.Rpm * g.Torque);

        public PowerTotals(double electricWatts, IReadOnlyList<GearRpmTotal> gearByRpm)
        {
            ElectricWatts = electricWatts;
            GearByRpm = gearByRpm;
        }
    }

    public sealed class ProductionPlanResult
    {
        public DemandSolveStatus Status { get; }
        public IReadOnlyList<ProcessResult> Processes { get; }
        public IReadOnlyList<PlanEdge> Edges { get; }
        public PowerTotals Power { get; }

        public ProductionPlanResult(DemandSolveStatus status, IReadOnlyList<ProcessResult> processes, IReadOnlyList<PlanEdge> edges, PowerTotals power)
        {
            Status = status;
            Processes = processes;
            Edges = edges;
            Power = power;
        }

        // 工程キーが一致する工程（通常・再生とも）
        // The process whose key matches (standard or regeneration)
        public bool TryGetProcess(ProcessKey key, out ProcessResult process)
        {
            process = Processes.FirstOrDefault(p => p.Key.Equals(key));
            return process != null;
        }

        // 素材の通常工程だけを返す（作り方の候補と「計算しない」は通常工程のもの）
        // Returns only the material's standard process (route candidates and supply belong to it)
        public bool TryGetProcess(MaterialKey material, out ProcessResult process) => TryGetProcess(ProcessKey.Standard(material), out process);
    }
}
