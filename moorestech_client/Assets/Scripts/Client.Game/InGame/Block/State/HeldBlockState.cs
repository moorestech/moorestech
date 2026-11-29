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

        // 全項目(Kind = Full)を1回でも受け取ったか。状態処理を呼んでよいのはこれが true になってから
        // Whether a full state (Kind = Full) has arrived at least once; state processors may run only once this is true
        public bool HasReceivedFull => _reception == Reception.FullReceived;

        public void SetPosition(Vector3Int position)
        {
            State.Position = new Vector3IntMessagePack(position);
        }

        // 届いた項目を保持へ上書きする
        // Overwrites the held state with the arrived items
        public void Merge(BlockStateMessagePack arrived)
        {
            foreach (var detail in arrived.CurrentStateDetail) State.CurrentStateDetail[detail.Key] = detail.Value;
            if (arrived.Kind == BlockStateMessageKind.Full) _reception = Reception.FullReceived;
            else if (_reception == Reception.NotReceived) _reception = Reception.ChangedItemsOnly;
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
