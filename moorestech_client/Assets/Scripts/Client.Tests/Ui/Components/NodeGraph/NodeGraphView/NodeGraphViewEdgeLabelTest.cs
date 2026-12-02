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
        public void 両端の無いラベルは置かずにログに出す()
        {
            var view = MountView(MountHost(400f, 300f));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("NodeGraphView"));
            view.SetGraph(new NodeGraphContent(new[] { Node("a", 0f, 0f, Card("card-a")) }, new[] { new NodeGraphEdgeLabel("a", "missing", new Label("x")) }, NodeGraphFocus.None));
        }
    }
}
