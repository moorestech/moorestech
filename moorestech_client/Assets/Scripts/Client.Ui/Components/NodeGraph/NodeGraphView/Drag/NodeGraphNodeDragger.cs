using System;
using UniRx;
using UnityEngine;

namespace Client.Ui.Components.NodeGraph
{
    internal sealed class NodeGraphNodeDragger
    {
        private readonly NodeGraphScene _scene;
        private readonly Subject<NodeGraphNodeMove> _onNodeMoved = new();
        private string _draggingKey;
        private Vector2 _startPosition;
        private Vector2 _savedPosition;
        private Vector2 _treeDelta;

        public bool IsEnabled { get; private set; }
        public IObservable<NodeGraphNodeMove> OnNodeMoved => _onNodeMoved;

        public NodeGraphNodeDragger(NodeGraphScene scene)
        {
            _scene = scene;
        }

        public void Enable()
        {
            IsEnabled = true;
        }

        public bool TryBegin(string key)
        {
            // silent-ok: この押下は従来どおりパンになる / ジェスチャの通常の振り分け
            if (!IsEnabled || key == null || !_scene.TryGetTreePosition(key, out _savedPosition)) return false;
            _draggingKey = key;
            _startPosition = _savedPosition;
            _treeDelta = Vector2.zero;
            return true;
        }

        public void ReapplyAfterRebuild()
        {
            // 最新の保存位置は取消のために覚え、プレビューは押下起点のまま指に追従させる
            // Remember the latest saved position for cancel, but keep the preview tracking the original press
            // silent-ok: 箱が無い間も移動量は記録する / 解放時に End が警告する
            if (_draggingKey == null || !_scene.TryGetTreePosition(_draggingKey, out _savedPosition)) return;
            Preview();
        }

        public void DragBy(Vector2 panelDelta, float viewportScale)
        {
            // パネルの移動量を倍率で割り、Y 上向きのツリー座標にする
            // Divide panel movement by scale and convert it to Y-up tree coordinates
            _treeDelta += new Vector2(panelDelta.x, -panelDelta.y) / viewportScale;
            Preview();
        }

        public void End()
        {
            // 購読先の描画が同期で走れるため、発火する前に現在のドラッグを閉じる
            // Close the live drag before publishing because a subscriber can render synchronously
            var key = _draggingKey;
            _draggingKey = null;
            var released = _startPosition + _treeDelta;
            if (!_scene.TryMoveNode(key, _savedPosition))
            {
                Debug.LogWarning($"[NodeGraphView] node move dropped: node '{key}' is no longer in the graph");
                return;
            }

            // silent-ok: 保存位置に戻ったドラッグは編集不要 / 座標はすでに反映済み
            if (released == _savedPosition) return;
            _onNodeMoved.OnNext(new NodeGraphNodeMove(key, released));
        }

        private void Preview()
        {
            // silent-ok: 消えた箱はプレビューできない / Endで失われたキーを通知する
            _scene.TryMoveNode(_draggingKey, _startPosition + _treeDelta);
        }

        public void Cancel()
        {
            if (!_scene.TryMoveNode(_draggingKey, _savedPosition)) Debug.LogWarning($"[NodeGraphView] cancelled drag on removed node {_draggingKey}");
            _draggingKey = null;
        }
    }
}
