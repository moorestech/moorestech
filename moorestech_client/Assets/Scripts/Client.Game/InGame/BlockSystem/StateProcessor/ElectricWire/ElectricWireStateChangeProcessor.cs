using System;
using System.Collections.Generic;
using Client.Game.InGame.Block;
using Client.Game.InGame.BlockSystem.StateProcessor.ConnectionLine;
using Game.Block.Blocks.ElectricWire;
using Game.Block.Interface;
using Server.Event.EventReceive;
using UnityEngine;

namespace Client.Game.InGame.BlockSystem.StateProcessor.ElectricWire
{
    /// <summary>
    /// 電力ワイヤーの状態変更を処理するプロセッサ
    /// Processor for handling electric wire state changes
    /// </summary>
    [RequireComponent(typeof(ElectricWireLineView))]
    public class ElectricWireStateChangeProcessor : MonoBehaviour, IBlockStateChangeProcessor
    {
        // 現在の接続先ID集合。電線ツールのプレビュー既接続判定が参照する
        // Current partner ID set, referenced by the wire tool preview's already-connected judgement
        public IReadOnlyCollection<BlockInstanceId> CurrentPartnerIds => _currentPartnerIds;
        private readonly HashSet<BlockInstanceId> _currentPartnerIds = new();

        private ElectricWireLineView _wireLineView;
        private byte[] _lastWireBytes;

        public void Initialize(BlockGameObject blockGameObject)
        {
            // ライン表示コンポーネントを取得
            // Get the line view component guaranteed by RequireComponent
            _wireLineView = GetComponent<ElectricWireLineView>();
            _wireLineView.Initialize(blockGameObject);
        }

        public void OnChangeState(BlockStateMessagePack blockState)
        {
            // 機械は毎tick別キーの状態で全体を再送するため、電線部分のバイト列が前回と同じなら復号も表示更新もしない
            // Machines resend their whole state every tick for other keys, so skip decoding and redraw when the wire bytes are unchanged
            if (!blockState.CurrentStateDetail.TryGetValue(ElectricWireStateDetail.BlockStateDetailKey, out var wireBytes)) return;
            // silent-ok: 接続先が前回と同一で反映済み / 接続が変わればバイト列が変わり次のイベントで反映される
            if (_lastWireBytes != null && wireBytes.AsSpan().SequenceEqual(_lastWireBytes)) return;
            _lastWireBytes = wireBytes;

            // 電力ワイヤーのステートを取得する
            // Get the electric wire state
            var state = MessagePack.MessagePackSerializer.Deserialize<ElectricWireStateDetail>(wireBytes);
            if (state == null) return;

            // 接続先と引いた種類を受け取る
            // Receive partner IDs and their connect tool kinds
            var partners = ConnectionLinePartner.FromMessagePacks(state.Partners);

            // 接続先ID集合を最新状態へ置き換える
            // Replace the partner ID set with the latest state
            _currentPartnerIds.Clear();
            foreach (var partner in partners) _currentPartnerIds.Add(partner.PartnerId);

            // ワイヤー表示を更新する
            // Update the wire display
            _wireLineView.UpdateConnectionLines(partners);
        }
    }
}
