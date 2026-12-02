using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    public enum PlanEdgeKind
    {
        Input,
        Byproduct,
    }

    public abstract class EdgeBeltLoad
    {
    }

    public sealed class ItemBeltLoad : EdgeBeltLoad
    {
        public double Belts { get; }

        internal ItemBeltLoad(double belts)
        {
            Belts = belts;
        }
    }

    public sealed class NoBeltLoad : EdgeBeltLoad
    {
        public static readonly NoBeltLoad Instance = new();

        private NoBeltLoad()
        {
        }
    }

    public sealed class FluidLoad : EdgeBeltLoad
    {
        public static readonly FluidLoad Instance = new();

        private FluidLoad()
        {
        }
    }

    /// <summary>
    /// 素材の箱から箱への流れ（入力は 供給側→使う側、副産物は 作る側→副産物）
    /// Flow between material boxes (inputs supplier→consumer, by-products producer→by-product)
    /// </summary>
    public sealed class PlanEdge
    {
        public MaterialKey From { get; }
        public MaterialKey To { get; }
        public double PerMinute { get; }
        internal MaterialRunRatio ExactPerMinute { get; }
        public PlanEdgeKind Kind { get; }
        public EdgeBeltLoad Belt { get; }

        public PlanEdge(MaterialKey from, MaterialKey to, double perMinute, PlanEdgeKind kind, EdgeBeltLoad belt)
        {
            From = from;
            To = to;
            PerMinute = perMinute;
            ExactPerMinute = double.IsFinite(perMinute) ? MaterialRunRatio.FromDouble(perMinute) : default;
            Kind = kind;
            Belt = belt;
        }
        internal PlanEdge(MaterialKey from, MaterialKey to, MaterialRunRatio perMinute, PlanEdgeKind kind, EdgeBeltLoad belt)
            : this(from, to, perMinute.Runs, kind, belt)
        {
            ExactPerMinute = perMinute;
        }
    }
}
