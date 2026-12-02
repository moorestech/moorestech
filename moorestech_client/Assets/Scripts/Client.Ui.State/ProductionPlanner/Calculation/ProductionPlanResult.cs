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

    public sealed class EdgeBeltSummary
    {
        public bool HasBelt { get; }
        public ProductionBelt Belt { get; }
        public bool IsAuto { get; }

        public EdgeBeltSummary(bool hasBelt, ProductionBelt belt, bool isAuto)
        {
            HasBelt = hasBelt;
            Belt = belt;
            IsAuto = isAuto;
        }
    }

    /// <summary>
    /// 計画1件の計算結果
    /// Calculation result of one plan
    /// </summary>
    public sealed class ProductionPlanResult
    {
        public static readonly ProductionPlanResult Empty = new(DemandSolveStatus.Converged, Array.Empty<ProcessResult>(), Array.Empty<PlanEdge>(), new PowerTotals(0d, Array.Empty<GearRpmTotal>()), new EdgeBeltSummary(false, null, true));

        public DemandSolveStatus Status { get; }
        public IReadOnlyList<ProcessResult> Processes { get; }
        public IReadOnlyList<PlanEdge> Edges { get; }
        public PowerTotals Power { get; }
        public EdgeBeltSummary Belt { get; }

        public ProductionPlanResult(DemandSolveStatus status, IReadOnlyList<ProcessResult> processes, IReadOnlyList<PlanEdge> edges, PowerTotals power, EdgeBeltSummary belt)
        {
            Status = status;
            Processes = processes;
            Edges = edges;
            Power = power;
            Belt = belt;
        }

        public bool TryGetProcess(MaterialKey material, out ProcessResult process)
        {
            process = Processes.FirstOrDefault(p => p.Process.Material.Equals(material));
            return process != null;
        }
    }
}
