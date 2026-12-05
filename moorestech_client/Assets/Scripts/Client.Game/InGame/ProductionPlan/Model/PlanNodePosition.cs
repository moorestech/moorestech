using UnityEngine;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// グラフで手で動かした箱の位置（ツリー座標・Y 上向き）
    /// Position of a box moved by hand in the graph (tree coordinates, Y up)
    /// </summary>
    public sealed class PlanNodePosition
    {
        public ProcessKey Process { get; }
        public Vector2 Position { get; }

        public PlanNodePosition(ProcessKey process, Vector2 position)
        {
            Process = process;
            Position = position;
        }
    }
}
