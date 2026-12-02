using Client.Ui.Foundation.Input.Gesture;
using Client.Ui.Foundation.Motion.Playback;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// ビューポートの押下を分類してパン・タップ・滑走・箱の移動にする。web: web@6248097123/src/shared/treeView/useTreePanGesture.ts と viewport/usePanInertia.ts
    /// Classifies viewport presses into pan, tap, glide and node move; web: useTreePanGesture.ts and viewport/usePanInertia.ts
    /// </summary>
    /// <remarks>
    /// UiPressMove は時刻を持たないので、ポインタ事象の時刻を UiPressGesture より先に登録した受け手で記録して速度に使う（A-116）
    /// UiPressMove carries no time, so pointer event timestamps are recorded by callbacks registered before UiPressGesture and used for velocity (A-116)
    /// </remarks>
    internal sealed class NodeGraphPanController : IUiPressGestureHandler
    {
        private readonly NodeGraphView _view;
        private readonly NodeGraphPointerFeedback _pointerFeedback;
        private readonly NodeGraphNodeDragger _dragger;
        private readonly NodeGraphPanInertiaTracker _tracker = new();
        private UiMotionHandle _glide;
        private long _lastPointerTimestamp;
        private VisualElement _lastPointerDownTarget;
        private string _pressedNodeKey;
        private bool _draggingNode;
        private Vector2 _lastNodeDragPosition;

        public NodeGraphPanController(NodeGraphView view, NodeGraphPointerFeedback pointerFeedback, NodeGraphNodeDragger dragger)
        {
            _view = view;
            _pointerFeedback = pointerFeedback;
            _dragger = dragger;

            // 同じ要素の同じ相の受け手は登録順に走るので、記録と滑走の停止を先に登録する
            // Callbacks on the same element and phase run in registration order, so recording and glide stop go first
            view.RegisterCallback<PointerDownEvent>(OnAnyPointerDown);
            view.RegisterCallback<PointerMoveEvent>(evt => _lastPointerTimestamp = evt.timestamp);
            view.RegisterCallback<PointerUpEvent>(evt => _lastPointerTimestamp = evt.timestamp);
            new UiPressGesture(view, this);
        }

        public void CancelGlide()
        {
            // silent-ok: 滑走していなければ止めるものが無い / 正常系で知らせる相手はいない
            if (_glide == null) return;
            _glide.Cancel();
            _glide = null;
        }

        public void OnPressStarted(Vector2 panelPosition)
        {
            // 押した時点でノードのキーを覚える。箱を動かせる View で箱を押したら、この押下は箱の移動になる
            // Remember the node key at press time; on node-draggable views a press on a node becomes a node move
            _tracker.Reset();
            _pressedNodeKey = _view.FindNodeKey(_lastPointerDownTarget);
            _draggingNode = _dragger.TryBegin(_pressedNodeKey);
            _lastNodeDragPosition = panelPosition;
        }

        public void OnDragMoved(UiPressMove move)
        {
            if (_draggingNode)
            {
                _lastNodeDragPosition += move.SinceLast;
                _dragger.DragBy(move.SinceLast, _view.ViewportScale);
                return;
            }

            // パン中は握った手のカーソルとクラスにする（Web の :active の grabbing）
            // Show the grabbing cursor and class while panning (the Web :active grabbing)
            _pointerFeedback.StartPanning();

            // 座標はパネル px（＝ビューポートの局所の px）なので、そのまま速度とパンに使う
            // Coordinates are panel px (= viewport-local px), so they feed velocity and pan as-is
            _tracker.TrackMove(move.SinceLast, _lastPointerTimestamp);
            _view.PanBy(move.SinceLast);
        }

        public void OnDragEnded(Vector2 panelPosition)
        {
            if (_draggingNode)
            {
                _draggingNode = false;
                // 解放イベントで初めて届いた変位も箱の最終位置に含める
                // Include any movement delivered only by the release event in the final node position
                var releaseDelta = panelPosition - _lastNodeDragPosition;
                if (releaseDelta != Vector2.zero) _dragger.DragBy(releaseDelta, _view.ViewportScale);
                _dragger.End();
                return;
            }
            _pointerFeedback.EndPanning(panelPosition);
            // silent-ok: 止まってから離した・遅い回は Web と同じく滑走しない / 正常系で知らせる相手はいない
            if (!_tracker.TryStartFling(_lastPointerTimestamp, out var velocity)) return;
            _glide = UiMotionPlayer.Play(_view, NodeGraphPanVelocity.CreateGlide(velocity.magnitude, new NodeGraphGlideStep(_view, velocity.normalized)));
        }

        public void OnTapped(VisualElement pressTarget)
        {
            if (_draggingNode) _dragger.Cancel();
            _draggingNode = false;
            _view.TapNode(_pressedNodeKey);
        }

        public void OnAborted(bool dragged)
        {
            // 取消・捕捉の喪失はドラッグ済みでも滑走させず、握った手を戻す。箱の移動中なら元の位置へ戻す
            // A cancel or lost capture never glides, drops the grabbing cursor, and puts a dragged node back
            if (_draggingNode)
            {
                _draggingNode = false;
                _dragger.Cancel();
            }
            _pointerFeedback.AbortPanning();
            _tracker.Reset();
            CancelGlide();
        }

        private void OnAnyPointerDown(PointerDownEvent evt)
        {
            // 押下は受理の可否（右ボタン・第 2 ポインタ）によらず滑走を止める（Web の onPointerDown の包み）
            // Any press stops the glide whether or not it is accepted (right button, second pointer), like the Web onPointerDown wrapper
            _lastPointerTimestamp = evt.timestamp;
            _lastPointerDownTarget = evt.target as VisualElement;
            CancelGlide();
        }
    }
}
