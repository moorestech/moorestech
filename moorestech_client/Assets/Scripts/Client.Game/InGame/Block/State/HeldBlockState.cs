using System.Collections.Generic;
using Server.Event.EventReceive;
using Server.Util.MessagePack;
using UnityEngine;

namespace Client.Game.InGame.Block
{
    // ブロック1つがクライアントで保持している状態。届いた項目を項目単位で上書きし、受信がどこまで進んだかを持つ
    // The state one block holds on the client: arrived items overwrite it item by item, and it tracks how far reception has got
    public sealed class HeldBlockState
    {
        // 上書き後の全体。項目が1つも届いていない間は空の辞書
        // The merged whole; an empty dictionary while no item has arrived
        public readonly BlockStateMessagePack State = new(new Dictionary<string, byte[]>(), Vector3Int.zero, BlockStateMessageKind.Full);

        private Reception _reception = Reception.NotReceived;

        // 画面を開いている間だけ届く項目(Kind = OpenScreen)を受け取ってよいか、と、受け取った項目の名前。閉じたらこの名前の項目を保持から消す
        // Whether items that arrive only while the screen is open (Kind = OpenScreen) may be kept, and the names of those kept; they are dropped from the held state on close
        private bool _isOpenScreenStateAccepted;
        private readonly HashSet<string> _openScreenStateKeys = new();

        // 全項目(Kind = Full)を1回でも受け取ったか。状態処理を呼んでよいのはこれが true になってから
        // Whether a full state (Kind = Full) has arrived at least once; state processors may run only once this is true
        public bool HasReceivedFull => _reception == Reception.FullReceived;

        public void SetPosition(Vector3Int position)
        {
            State.Position = new Vector3IntMessagePack(position);
        }

        // 届いた項目を保持へ上書きする。画面を開いていないブロック宛ての画面用の項目は保持せず false を返す
        // Overwrites the held state with the arrived items; open-screen items addressed to a block whose screen is not open are not kept and false is returned
        public bool TryMerge(BlockStateMessagePack arrived)
        {
            if (arrived.Kind == BlockStateMessageKind.OpenScreen)
            {
                // 画面を開いていない(購読を送っていない)ブロック宛ては保持しない。閉じた後に遅れて届いた分で、次に開いた瞬間に古い値を見せないため(ユーザー裁定 2026-11-29)
                // Items addressed to a block whose screen is not open (no subscription sent) are not kept; they are late arrivals after a close, and keeping them would show a stale value on the next open
                if (!_isOpenScreenStateAccepted)
                {
                    Debug.Log($"[BlockState] 画面を開いていないブロック（{(Vector3Int)State.Position}）宛ての画面用の状態 {arrived.CurrentStateDetail.Count} 項目を捨てました（閉じた後に遅れて届いた分）");
                    return false;
                }
                foreach (var key in arrived.CurrentStateDetail.Keys) _openScreenStateKeys.Add(key);
            }

            foreach (var detail in arrived.CurrentStateDetail) State.CurrentStateDetail[detail.Key] = detail.Value;
            if (arrived.Kind == BlockStateMessageKind.Full) _reception = Reception.FullReceived;
            else if (_reception == Reception.NotReceived) _reception = Reception.ChangedItemsOnly;
            return true;
        }

        // このブロックの画面が開いた。前に残った画面用の項目が無い状態にしてから、受け取り始める
        // This block's screen opened; start accepting open-screen items from a state without any leftover
        public void BeginOpenScreen()
        {
            DropOpenScreenItems();
            _isOpenScreenStateAccepted = true;
        }

        // このブロックの画面が閉じた。受け取りをやめ、画面用の項目を保持から消す(閉じている間に古くなった値を、次に開いた瞬間に現在値として見せない)
        // This block's screen closed; stop accepting and drop the open-screen items, so a value gone stale while closed is never shown as current on the next open
        public void EndOpenScreen()
        {
            _isOpenScreenStateAccepted = false;
            DropOpenScreenItems();
        }

        private void DropOpenScreenItems()
        {
            foreach (var key in _openScreenStateKeys) State.CurrentStateDetail.Remove(key);
            _openScreenStateKeys.Clear();
        }

        // 受信の段階。未受信・変わった項目だけ受信・全項目を受信済み、を1本で表す
        // The reception stage in one value: nothing received, only changed items received, a full state received
        private enum Reception
        {
            NotReceived,
            ChangedItemsOnly,
            FullReceived,
        }
    }
}
