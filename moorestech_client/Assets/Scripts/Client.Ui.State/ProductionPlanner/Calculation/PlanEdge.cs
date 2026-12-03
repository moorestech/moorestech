using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    public enum PlanEdgeKind
    {
        Input,
        Byproduct,
        Regeneration,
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
    /// 工程の箱から箱への流れ（入力は供給側→使う側、副産物は作る側→副産物、再生は再生工程→素材の通常工程）
    /// Flow between process boxes (inputs supplier→consumer, by-products producer→by-product, regeneration→standard process)
    /// </summary>
    public sealed class PlanEdge
    {
        public ProcessKey FromProcess { get; }
        public ProcessKey ToProcess { get; }
        public double PerMinute { get; }
        internal MaterialRunRatio ExactPerMinute { get; }
        public PlanEdgeKind Kind { get; }
        public EdgeBeltLoad Belt { get; }
        internal bool CreditsDemand { get; }

        public PlanEdge(ProcessKey from, ProcessKey to, double perMinute, PlanEdgeKind kind, EdgeBeltLoad belt)
            : this(from, to, perMinute, kind, belt, true)
        {
        }

        private PlanEdge(ProcessKey from, ProcessKey to, double perMinute, PlanEdgeKind kind, EdgeBeltLoad belt, bool creditsDemand)
        {
            FromProcess = from;
            ToProcess = to;
            PerMinute = perMinute;
            ExactPerMinute = double.IsFinite(perMinute) ? MaterialRunRatio.FromDouble(perMinute) : default;
            Kind = kind;
            Belt = belt;
            CreditsDemand = creditsDemand;
        }
        internal PlanEdge(ProcessKey from, ProcessKey to, MaterialRunRatio perMinute, PlanEdgeKind kind, EdgeBeltLoad belt, bool creditsDemand)
            : this(from, to, perMinute.Runs, kind, belt, creditsDemand)
        {
            ExactPerMinute = perMinute;
        }
    }
}
