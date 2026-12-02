using System;
using Client.Ui.Foundation.Anchor;
using Client.Ui.Foundation.Input;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Theme;
using UniRx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// パン・ズーム・慣性つきのノードグラフ（研究ツリー・チャレンジ一覧）。web: web@6248097123/src/shared/treeView/TreeView.tsx
    /// Node graph with pan, zoom and inertia (research tree, challenge list); web: web@6248097123/src/shared/treeView/TreeView.tsx
    /// </summary>
    /// <remarks>
    /// ビューポートは View の寿命で保たれる（Web の viewportStore がセッション内で保つのと同じ寿命）。一度でも視点が動いた後に非表示から戻すと、Web の復元と同じく初回の中央寄せと寸法の追従をしない。カードは押下を捕まえない・止めない（Button・Clickable を使わない）ので、既定ではカード上の押下もパンになり、タップは OnNodeTapped で受ける（Web TreeView.tsx と同じ）
    /// The viewport lives as long as the View (the same lifetime as the Web viewportStore within a session). Once the view has moved, coming back from hidden skips initial centering and resize-follow like the Web restore. Cards never capture or stop presses (do not use Button or Clickable), so a press on a card pans by default and taps arrive on OnNodeTapped (same as the Web TreeView.tsx)
    /// </remarks>
    public sealed class NodeGraphView : VisualElement
    {
        private const string ClipInsetProperty = "--node-graph-clip-inset";

        private readonly VisualElement _canvas;
        private readonly NodeGraphScene _scene;
        private readonly NodeGraphPanController _pan;
        private readonly NodeGraphNodeDragger _dragger;
        private readonly NodeGraphPointerFeedback _pointerFeedback;
        private readonly Subject<string> _onNodeTapped = new();
        private bool _viewportHeld;
        // 視点が一度でも動いた（初回の自動の中央寄せも含む）。隠れた後に保持へ移す判定の元
        // Whether the view has moved at least once (the initial auto-centering included); the basis for holding it after being hidden
        private bool _hasMovedViewport;
        private NodeGraphViewport _viewport;
        private NodeGraphFocus _initialFocus = NodeGraphFocus.None;
        private bool _hasCentered;
        private bool _hasClipInset;
        private float _clipInset;
        private Vector2 _lastContentSize;
        private NodeGraphContent _shownContent;

        public IObservable<string> OnNodeTapped => _onNodeTapped;
        public IObservable<NodeGraphNodeMove> OnNodeMoved => _dragger.OnNodeMoved;

        public NodeGraphView(string testIdPrefix, IUiOsCursor osCursor)
        {
            // 根とキャンバスと線・ノードの場面を作る
            // Build the root, the canvas and the edge/node scene
            name = $"{testIdPrefix}-viewport";
            AddToClassList("node-graph");
            // USS の overflow:hidden で子を切るので、チュートリアルの枠を切る容器として印を付ける
            // The USS overflow:hidden clips children, so mark this as a clip container for tutorial anchors
            TutorialAnchor.MarkClipContainer(this);
            _canvas = new VisualElement { name = $"{testIdPrefix}-canvas" };
            _canvas.AddToClassList("node-graph__canvas");
            Add(_canvas);
            _scene = new NodeGraphScene(_canvas);
            _viewport = NodeGraphViewport.Identity;
            ApplyViewport();

            // 押下とパンは Foundation の UiPressGesture、手のカーソルは Foundation の OS カーソル、ホイール・寸法・つまみは自分で受ける
            // Press and pan use Foundation UiPressGesture, the hand cursor the Foundation OS cursor; wheel, size and knobs are handled here
            _pointerFeedback = new NodeGraphPointerFeedback(this, osCursor);
            _dragger = new NodeGraphNodeDragger(_scene);
            _pan = new NodeGraphPanController(this, _pointerFeedback, _dragger);
            RegisterCallback<WheelEvent>(OnWheel);
            RegisterCallback<GeometryChangedEvent>(OnGeometryChanged);
            RegisterCallback<CustomStyleResolvedEvent>(OnCustomStyleResolved);
        }

        public void SetGraph(NodeGraphContent content)
        {
            // silent-ok: 前回と同じ形なら組み直さない（カードの中身は画面側が描き直し済み） / NodeGraphContentShapeTest が形の比較を、各画面の L1 が視点の保持を見る
            if (_shownContent != null && content.HasSameShapeAs(_shownContent)) return;
            _shownContent = content;
            // 箱を動かせる View では、境界の広がりで画面上の絵が動かないよう視点で打ち消す
            // On node-draggable views, offset the viewport so growing bounds do not shift the picture on screen
            var originBefore = _scene.ToCanvasPoint(Vector2.zero);
            _scene.Rebuild(content.Nodes, content.EdgeLabels);
            var shift = originBefore - _scene.ToCanvasPoint(Vector2.zero);
            if (_dragger.IsEnabled && shift != Vector2.zero) PanBy(shift * _viewport.Scale);
            // ドラッグ中の作り直し（他者の編集の放送）でも箱を指に付けたままにする
            // Keep a box under the pointer when a rebuild (someone else's edit broadcast) arrives mid-drag
            _dragger.ReapplyAfterRebuild();
            _initialFocus = content.InitialFocus;
            CenterOnInitialFocusOnce();
        }

        // 箱のドラッグを有効にする（研究・チャレンジは呼ばない）
        // Enable node dragging (research and challenges never call this)
        public void EnableNodeDrag() => _dragger.Enable();

        public void ResetInitialFocus()
        {
            _pan.CancelGlide();
            _hasCentered = _viewportHeld = _hasMovedViewport = false;
        }

        internal float ViewportScale => _viewport.Scale;
        internal void PanBy(Vector2 delta)
        {
            SetViewport(new NodeGraphViewport(_viewport.X + delta.x, _viewport.Y + delta.y, _viewport.Scale));
        }

        internal string FindNodeKey(VisualElement pressTarget)
        {
            // silent-ok: ノードの外の押下は Web と同じく何も選ばない / 押下の対象にノードが無いだけで異常ではない
            return _scene.TryFindNodeKey(pressTarget, out var key) ? key : null;
        }

        internal void TapNode(string pressedKey)
        {
            // silent-ok: ノードの外の押下は何も選ばない / FindNodeKey が null を返す正常系
            if (pressedKey == null) return;
            if (!_scene.ContainsKey(pressedKey))
            {
                // 押している間に SetGraph でそのキーが無くなった。無いノードへは流さず知らせる
                // The key vanished through SetGraph during the press; do not tap a missing node and report it
                Debug.LogWarning($"[NodeGraphView] tap dropped: node '{pressedKey}' is no longer in the graph");
                return;
            }
            _onNodeTapped.OnNext(pressedKey);
        }

        private void OnWheel(WheelEvent evt)
        {
            // 祖先のスクロールへ渡さず、滑走を止める（Web の preventDefault と inertia.cancel）
            // Keep it from ancestor scrolling and stop the glide (the Web preventDefault and inertia.cancel)
            evt.StopPropagation();
            _pan.CancelGlide();

            // カーソルを内容 box の座標へ直し、1 ノッチをホイールの px（WheelNotchPixels。A-71・A-118）へ換算してズームする（横成分は無視）
            // Convert the cursor to content-box coordinates, scale one notch to wheel pixels (WheelNotchPixels; A-71, A-118), and zoom (horizontal ignored)
            var cursor = this.WorldToLocal(evt.mousePosition) - contentRect.position;
            var wheelPixelsY = evt.delta.y * WheelNotchPixels.PixelsPerNotch / WheelEvent.scrollDeltaPerTick;
            SetViewport(NodeGraphViewportMath.ZoomAt(_viewport, cursor, wheelPixelsY));
        }

        private void OnGeometryChanged(GeometryChangedEvent evt)
        {
            // 隠す前に視点が動いていなければ、寸法の変化で中央に見えていた点を保つ（0 からの初回は動かさない。Web useKeepViewCenterOnResize）
            // Unless the view moved before hiding (_viewportHeld), keep the centered point across size changes (not from zero; the Web useKeepViewCenterOnResize)
            var size = contentRect.size;
            // 0 へ縮む回（display: none の祖先）は PointerLeave が来ないので手のカーソルを放し、追従も記録もしない。視点が動いていれば保持し、開き直しても寸法に追従しない（Web の復元は寸法に追従しない）
            // A shrink to 0 (display: none ancestor) sends no PointerLeave, so release the hand cursor and neither follow nor record; a moved view is held and does not follow the size on reopen (the Web restore never follows)
            if (size.x <= 0f || size.y <= 0f)
            {
                _pointerFeedback.ReleaseAll();
                _viewportHeld |= _hasMovedViewport;
                return;
            }
            var keepsCenter = !_viewportHeld && _hasClipInset && 0f < _lastContentSize.x && 0f < _lastContentSize.y && size != _lastContentSize;
            if (keepsCenter) SetViewport(NodeGraphViewportMath.ShiftForResize(_viewport, _lastContentSize, size));
            if (_hasClipInset) _lastContentSize = size;
            CenterOnInitialFocusOnce();
        }

        private void OnCustomStyleResolved(CustomStyleResolvedEvent evt)
        {
            // silent-ok: 読めなければ前回の逃げのまま / UssCustomStyleReader が LogError を出す
            if (!UssCustomStyleReader.TryReadPixels(customStyle, ClipInsetProperty, out var inset)) return;
            // silent-ok: 同じ値なら書き直さず、style の再解決の繰り返しを起こさない / 正常系
            if (_hasClipInset && Mathf.Approximately(inset, _clipInset)) return;

            // クリップの逃げを padding と同量の負の margin で当てる（Web の calc(-1 * inset)。A-47）
            // Apply the clip clearance as padding plus an equal negative margin (the Web calc(-1 * inset); A-47)
            _clipInset = inset;
            _hasClipInset = true;
            UiScrollClipInset.Apply(this, this, inset);
        }

        private void CenterOnInitialFocusOnce()
        {
            // silent-ok: 寄せた後・保持した後・ノードか注目点か逃げか寸法が未着の間は寄せない / 揃った次の SetGraph か寸法の変化で 1 回だけ寄る（Web と同じ）
            if (_hasCentered || _viewportHeld || !_scene.HasNodes || !_initialFocus.TryGetPoint(out var focus) || !_hasClipInset || contentRect.width <= 0f) return;

            // 事前のズームの倍率を保ったまま、注目点を内容 box の中央に据える
            // Center the focus point in the content box while keeping any earlier zoom scale
            _hasCentered = true;
            SetViewport(NodeGraphViewportMath.CenterOn(_scene.ToCanvasPoint(focus), contentRect.size, _viewport.Scale));
        }

        private void SetViewport(NodeGraphViewport viewport)
        {
            _viewport = viewport;
            _hasMovedViewport = true;
            ApplyViewport();
        }

        private void ApplyViewport()
        {
            // CSS の translate(x, y) scale(s)（transform-origin: 0 0）と同じ変換をキャンバスへ当てる
            // Apply the same transform as CSS translate(x, y) scale(s) with transform-origin 0 0
            _canvas.style.translate = new Translate(_viewport.X, _viewport.Y);
            _canvas.style.scale = new Scale(new Vector2(_viewport.Scale, _viewport.Scale));
        }
    }
}
