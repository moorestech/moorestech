using System;
using Server.Protocol;
using Server.Protocol.RequestFailure;

namespace Client.Network.API
{
    // 応答待ちの結果。受信・非受信・サーバー失敗の3通りを生成メソッドで作り分ける
    // The outcome of a response wait; factories build the received, not-received and server-failed cases
    public readonly struct PacketExchangeResult<TResponse> where TResponse : ProtocolMessagePackBase
    {
        public readonly TResponse Response;
        public readonly PacketWaitCompletionReason Reason;
        private readonly RequestFailureKind _serverFailureKind;

        private PacketExchangeResult(TResponse response, PacketWaitCompletionReason reason, RequestFailureKind serverFailureKind)
        {
            Response = response;
            Reason = reason;
            _serverFailureKind = serverFailureKind;
        }

        public static PacketExchangeResult<TResponse> Received(TResponse response)
        {
            if (response == null) throw new ArgumentNullException(nameof(response));
            return new PacketExchangeResult<TResponse>(response, PacketWaitCompletionReason.Received, default);
        }

        public static PacketExchangeResult<TResponse> NotReceived(PacketWaitCompletionReason reason)
        {
            // 受信とサーバー失敗は専用の生成メソッドでだけ作る
            // Received and server-failed results are built only through their own factories
            if (reason == PacketWaitCompletionReason.Received || reason == PacketWaitCompletionReason.RequestFailed) throw new ArgumentOutOfRangeException(nameof(reason), reason, "受信・サーバー失敗は専用の生成メソッドを使う");
            return new PacketExchangeResult<TResponse>(null, reason, default);
        }

        internal static PacketExchangeResult<TResponse> ServerFailed(RequestFailureKind kind)
        {
            return new PacketExchangeResult<TResponse>(null, PacketWaitCompletionReason.RequestFailed, kind);
        }

        // サーバーが処理に失敗した結果のときだけ種類を渡す
        // Hand out the kind only when the server failed the request
        public bool TryGetServerFailure(out RequestFailureKind kind)
        {
            kind = _serverFailureKind;
            return Reason == PacketWaitCompletionReason.RequestFailed;
        }
    }
}
