using System.Collections.Generic;
using Client.Ui.Components.NodeGraph;
using NUnit.Framework;
using UniRx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Tests.Ui.Components.NodeGraph
{
    public class NodeGraphViewNodeDragTest : NodeGraphTestStage
    {
        private NodeGraphView _view;
        private VisualElement _card;
        private List<NodeGraphNodeMove> _moves;
        private List<string> _taps;

        [SetUp]
        public void MountGraph()
        {
            _view = MountView(MountHost(400f, 300f));
            _card = Card("card-a");
            _view.SetGraph(new NodeGraphContent(new[] { Node("a", 0f, 0f, _card), Node("b", 100f, 0f, Card("card-b")) }, NodeGraphFocus.None));
            _moves = new List<NodeGraphNodeMove>();
            _taps = new List<string>();
            _view.OnNodeMoved.Subscribe(_moves.Add);
            _view.OnNodeTapped.Subscribe(_taps.Add);
            simulate.FrameUpdate();
        }

        [Test]
        public void 有効にしていなければ箱の押下はパンになる()
        {
            PressAndDrag(_card.worldBound.center, new Vector2(20f, 10f));
            AssertViewport(20f, 10f, 1f, ReadViewport(_view));
            CollectionAssert.IsEmpty(_moves);
        }

        [Test]
        public void 保存が拒否された箱は確定位置に戻り次の要求も確定位置から測る()
        {
            _view.EnableNodeDrag();
            var before = _card.worldBound.center;
            PressAndDrag(before, new Vector2(20f, 10f));

            AssertViewport(0f, 0f, 1f, ReadViewport(_view));
            Assert.AreEqual(before.x, _card.worldBound.center.x, Tolerance);
            Assert.AreEqual(before.y, _card.worldBound.center.y, Tolerance);
            Assert.AreEqual(1, _moves.Count);
            Assert.AreEqual("a", _moves[0].Key);
            // ツリー座標は Y が上向きなので画面で下へ 10 は -10
            // Tree coordinates are Y-up, so 10 down on screen is -10
            Assert.AreEqual(new Vector2(20f, -10f), _moves[0].TreePosition);
            PressAndDrag(before, new Vector2(15f, 5f));
            Assert.AreEqual(2, _moves.Count);
            Assert.AreEqual(new Vector2(15f, -5f), _moves[1].TreePosition);
            CollectionAssert.IsEmpty(_taps);
        }

        [TestCase(0f)]
        [TestCase(1f)]
        public void 最後の移動と異なる解放位置を倍率に換算して一度だけ保存する(float wheelNotches)
        {
            _view.EnableNodeDrag();
            WheelNotches(_view, _card.worldBound.center - ContentOrigin(_view), wheelNotches);
            // 保存成功の通知が購読内で同期的に届く場合も、確定座標を上書きしない
            // A synchronous successful save echo must survive the end of the gesture.
            _view.OnNodeMoved.Subscribe(move =>
            {
                var position = move.TreePosition;
                _view.SetGraph(new NodeGraphContent(new[] { Node("a", position.x, position.y, _card), Node("b", 100f, 0f, Card("card-b")) }, NodeGraphFocus.None));
            });
            var start = _card.worldBound.center;
            var scale = ReadViewport(_view).Scale;
            simulate.MouseDown(start, MouseButton.LeftMouse);
            simulate.MouseMove(start + new Vector2(20f, 10f));
            simulate.MouseUp(start + new Vector2(30f, 16f), MouseButton.LeftMouse);
            simulate.FrameUpdate();

            Assert.AreEqual(1, _moves.Count);
            Assert.AreEqual(30f / scale, _moves[0].TreePosition.x, Tolerance);
            Assert.AreEqual(-16f / scale, _moves[0].TreePosition.y, Tolerance);
            // 縮小時のレイアウト丸めを許容し、見た目も解放位置から 1 px 内にあることを見る
            // Allow layout rounding under zoom and check the rendered card is within one pixel of release
            Assert.AreEqual(start.x + 30f, _card.worldBound.center.x, 1f);
            Assert.AreEqual(start.y + 16f, _card.worldBound.center.y, 1f);
            CollectionAssert.IsEmpty(_taps);
        }

        [Test]
        public void 箱の外の押下は有効でもパンになる()
        {
            _view.EnableNodeDrag();
            PressAndDrag(_view.worldBound.min + new Vector2(5f, 5f), new Vector2(20f, 10f));
            AssertViewport(20f, 10f, 1f, ReadViewport(_view));
            CollectionAssert.IsEmpty(_moves);
        }

        [Test]
        public void 動かした後の再描画で箱の位置が変わってもキャンバスは画面上で動かない()
        {
            _view.EnableNodeDrag();
            var otherBefore = _view.Q("card-b").worldBound.center;
            _view.SetGraph(new NodeGraphContent(new[] { Node("a", -300f, 0f, Card("card-a2")), Node("b", 100f, 0f, Card("card-b2")) }, NodeGraphFocus.None));
            simulate.FrameUpdate();
            Assert.AreEqual(otherBefore.x, _view.Q("card-b2").worldBound.center.x, Tolerance, "左へ広がった境界の分を視点で打ち消す");
        }

        [Test]
        public void ドラッグ中に作り直しが来ても箱は指に付いたままで離すと動かした分だけ流れる()
        {
            // 他者の編集の放送で、保存位置が動かす前のままの箱が作り直される（裁定「5件とも直す」の④）
            // A broadcast from someone else's edit rebuilds the box at its pre-drag saved position (ruling item 4)
            _view.EnableNodeDrag();
            var start = _card.worldBound.center;
            simulate.MouseDown(start, MouseButton.LeftMouse);
            simulate.MouseMove(start + new Vector2(10f, 5f));
            _view.SetGraph(new NodeGraphContent(new[] { Node("a", 0f, 0f, Card("card-a3")), Node("b", 100f, 0f, Card("card-b3")) }, NodeGraphFocus.None));
            simulate.MouseMove(start + new Vector2(20f, 10f));
            simulate.FrameUpdate();
            Assert.AreEqual(start.x + 20f, _view.Q("card-a3").worldBound.center.x, Tolerance, "押下中は作り直した箱も指の位置にある");
            simulate.MouseUp(start + new Vector2(20f, 10f), MouseButton.LeftMouse);
            simulate.FrameUpdate();
            Assert.AreEqual(start.x, _view.Q("card-a3").worldBound.center.x, Tolerance, "保存通知がない間は確定位置にある");
            Assert.AreEqual(1, _moves.Count);
            Assert.AreEqual(new Vector2(20f, -10f), _moves[0].TreePosition);
        }

        [Test]
        public void 作り直し後の捕捉喪失は最新の保存位置に戻し送信しない()
        {
            _view.EnableNodeDrag();
            var start = _card.worldBound.center;
            simulate.MouseDown(start, MouseButton.LeftMouse);
            simulate.MouseMove(start + new Vector2(20f, 10f));
            var replacement = Card("replacement");
            _view.SetGraph(new NodeGraphContent(new[] { Node("a", -30f, 10f, replacement) }, NodeGraphFocus.None));
            simulate.FrameUpdate();
            Assert.AreEqual(start.x + 20f, replacement.worldBound.center.x, Tolerance);

            _view.ReleasePointer(PointerId.mousePointerId);
            simulate.MouseMove(start);
            simulate.MouseUp(start, MouseButton.LeftMouse);
            simulate.FrameUpdate();

            Assert.AreEqual(start.x - 30f, replacement.worldBound.center.x, Tolerance);
            Assert.AreEqual(start.y - 10f, replacement.worldBound.center.y, Tolerance);
            CollectionAssert.IsEmpty(_moves);
            CollectionAssert.IsEmpty(_taps);
        }

        [Test]
        public void 作り直しで消えた箱はドラッグを続けても送信しない()
        {
            _view.EnableNodeDrag();
            var start = _card.worldBound.center;
            simulate.MouseDown(start, MouseButton.LeftMouse);
            simulate.MouseMove(start + new Vector2(10f, 5f));
            _view.SetGraph(new NodeGraphContent(new[] { Node("b", 100f, 0f, Card("replacement")) }, NodeGraphFocus.None));
            simulate.MouseMove(start + new Vector2(20f, 10f));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, "[NodeGraphView] node move dropped: node 'a' is no longer in the graph");
            simulate.MouseUp(start + new Vector2(20f, 10f), MouseButton.LeftMouse);
            CollectionAssert.IsEmpty(_moves);
            CollectionAssert.IsEmpty(_taps);
        }

        // 基底 NodeGraphTestStage.Drag と同じ署名にしない（隠すと CS0108 になる）
        // Not named like the base NodeGraphTestStage.Drag (hiding it raises CS0108)
        private void PressAndDrag(Vector2 start, Vector2 delta)
        {
            simulate.MouseDown(start, MouseButton.LeftMouse);
            simulate.MouseMove(start + delta * 0.5f);
            simulate.MouseMove(start + delta);
            simulate.MouseUp(start + delta, MouseButton.LeftMouse);
            simulate.FrameUpdate();
        }
    }
}
