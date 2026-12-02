using Client.Ui.Components.NodeGraph;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Tests.Ui.Components.NodeGraph
{
    public class NodeGraphViewEdgeLabelTest : NodeGraphTestStage
    {
        [Test]
        public void ラベルは線の中点に置かれ押下を拾わない()
        {
            var view = MountView(MountHost(400f, 300f));
            var a = Card("card-a");
            var b = Card("card-b");
            var label = new Label("12/min") { name = "edge-label" };
            view.SetGraph(new NodeGraphContent(new[] { Node("a", 0f, 0f, a), Node("b", 200f, 0f, b, "a") }, new[] { new NodeGraphEdgeLabel("a", "b", label) }, NodeGraphFocus.None));
            simulate.FrameUpdate();

            var expected = (a.parent.worldBound.position + b.parent.worldBound.position) * 0.5f;
            Assert.AreEqual(expected.x, label.worldBound.center.x, 1f);
            Assert.AreEqual(expected.y, label.worldBound.center.y, 1f);
            Assert.AreEqual(PickingMode.Ignore, label.parent.pickingMode);
        }

        [Test]
        public void 中点の合流と分離で包みを保ったままラベルの場所を譲る()
        {
            var view = MountView(MountHost(600f, 600f));
            var a = Card("a");
            var b = Card("b");
            var c = Card("c");
            var d = Card("d");
            var first = new Label("1/min");
            var second = new Label("2/min");
            var labels = new[] { new NodeGraphEdgeLabel("a", "b", first), new NodeGraphEdgeLabel("c", "d", second) };
            Draw(220f);
            var cardHolder = d.parent;
            var labelHolder = second.parent;

            // 移動した箱の辺が先に置いた辺へ合流し、次のレーンを使う
            // The moved edge joins an earlier edge at its midpoint and takes the next lane.
            Draw(200f);
            Assert.AreSame(cardHolder, d.parent);
            Assert.AreSame(labelHolder, second.parent);
            Assert.Greater(Vector2.Distance(first.worldBound.center, second.worldBound.center), 50f);
            Draw(220f);
            Assert.AreEqual(10f, Vector2.Distance(first.worldBound.center, second.worldBound.center), 1f);

            #region Internal

            void Draw(float x)
            {
                view.SetGraph(new NodeGraphContent(new[]
                {
                    Node("a", 0f, 0f, a), Node("b", 400f, 0f, b, "a"),
                    Node("c", 200f, -200f, c), Node("d", x, 200f, d, "c"),
                }, labels, NodeGraphFocus.None));
                simulate.FrameUpdate();
            }

            #endregion
        }

        [Test]
        public void 両端の無いラベルは置かずにログに出す()
        {
            var view = MountView(MountHost(400f, 300f));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("NodeGraphView"));
            view.SetGraph(new NodeGraphContent(new[] { Node("a", 0f, 0f, Card("card-a")) }, new[] { new NodeGraphEdgeLabel("a", "missing", new Label("x")) }, NodeGraphFocus.None));
        }
    }
}
