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
        public void 中点が1pxずれてもドラッグ中と確定後にラベルは重ならない()
        {
            var view = MountView(MountHost(700f, 700f));
            view.EnableNodeDrag();
            var a = Card("a");
            var b = Card("b");
            var c = Card("c");
            var d = Card("d");
            var first = new Label("1/min");
            var second = new Label("2/min");
            var labels = new[] { new NodeGraphEdgeLabel("a", "b", first, true), new NodeGraphEdgeLabel("c", "d", second, true) };
            Draw(320f);
            var dHolder = d.parent;
            var labelHolder = second.parent;
            var start = d.worldBound.center;
            var near = start + new Vector2(-118f, 0f);

            simulate.MouseDown(start, MouseButton.LeftMouse);
            simulate.MouseMove(near);
            simulate.FrameUpdate();
            Assert.IsFalse(first.worldBound.Overlaps(second.worldBound), "ドラッグ中");
            simulate.MouseUp(near, MouseButton.LeftMouse);
            Draw(202f);
            Assert.AreSame(dHolder, d.parent);
            Assert.AreSame(labelHolder, second.parent);
            Assert.IsFalse(first.worldBound.Overlaps(second.worldBound), "確定後");
            Assert.AreEqual(1f, second.worldBound.center.x - first.worldBound.center.x, 1f);

            Draw(320f);
            Assert.AreEqual(60f, Vector2.Distance(first.worldBound.center, second.worldBound.center), 1f);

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
        public void 中点の設備が搬送ラベルを覆わない()
        {
            var view = MountView(MountHost(700f, 400f));
            var center = Card("center");
            var label = new Label("12/min");
            view.SetGraph(new NodeGraphContent(
                new[] { Node("a", 0f, 0f, Card("a")), Node("center", 200f, 0f, center), Node("b", 400f, 0f, Card("b"), "a") },
                new[] { new NodeGraphEdgeLabel("a", "b", label, true) }, NodeGraphFocus.None));
            simulate.FrameUpdate();
            simulate.FrameUpdate();
            Assert.IsFalse(center.worldBound.Overlaps(label.worldBound));
        }

        [Test]
        public void 自己辺と複数の搬送は矢じり無しで各流量を表示する()
        {
            var view = MountView(MountHost(700f, 400f));
            var first = new Label("1/min");
            var second = new Label("2/min");
            var loop = new Label("3/min");
            view.SetGraph(new NodeGraphContent(
                new[] { Node("a", 0f, 0f, Card("a"), "a"), Node("b", 400f, 0f, Card("b"), "a") },
                new[] { new NodeGraphEdgeLabel("a", "b", first, true), new NodeGraphEdgeLabel("a", "b", second, true), new NodeGraphEdgeLabel("a", "a", loop, true) },
                NodeGraphFocus.None));
            simulate.FrameUpdate();

            var segments = ((NodeGraphEdgeLayer)CanvasOf(view)[0]).Lines;
            Assert.AreEqual(8, segments.Count);
            foreach (var segment in segments) Assert.Greater(segment.Length, 0f);
            Assert.IsFalse(first.worldBound.Overlaps(second.worldBound));
            Assert.IsFalse(loop.worldBound.Overlaps(second.worldBound));
            CollectionAssert.AreEqual(new[] { "1/min", "2/min", "3/min" }, new[] { first.text, second.text, loop.text });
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
