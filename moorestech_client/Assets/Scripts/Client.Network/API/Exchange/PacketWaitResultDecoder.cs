using System;
using MessagePack;
using Server.Protocol;
using Server.Protocol.RequestFailure;
using UnityEngine;

namespace Client.Network.API
{
    // 待ちの完了理由と受信バイト列から、呼び出し元へ返す結果を作る
    // Build the caller-facing result from the wait's completion reason and received bytes
    public static class PacketWaitResultDecoder
    {
        public static PacketExchangeResult<TResponse> Decode<TResponse>(string requestTag, byte[] data, PacketWaitCompletionReason reason) where TResponse : ProtocolMessagePackBase
        {
            if (reason == PacketWaitCompletionReason.Timeout)
            {
                // サーバーが指定秒数以内に応答しなかった
                // The server did not respond within the requested timeout window
                Debug.Log($"Packet timed out. Tag:{requestTag}");
                return PacketExchangeResult<TResponse>.NotReceived(reason);
            }

            // サーバーが処理に失敗した要求は失敗の種類だけを返す
            // For a request the server failed to handle, return only the failure kind
            if (reason == PacketWaitCompletionReason.RequestFailed) return DecodeFailure();

            // 非受信理由を復号せず呼出元へ返す
            // Preserve non-receipt reasons for callers without decoding the payload
            if (reason != PacketWaitCompletionReason.Received) return PacketExchangeResult<TResponse>.NotReceived(reason);

            return DecodeResponse();

            #region Internal

            PacketExchangeResult<TResponse> DecodeFailure()
            {
                // 失敗応答自体が読めなくても、サーバーが失敗したことは見出しで確定しているので原因不明として返す
                // Even if the failure body is unreadable, the header already proves the server failed, so report an unknown cause
                var failure = Deserialize<RequestFailureResponseMessagePack>();
                var kind = failure == null ? RequestFailureKind.Unknown : failure.Kind;
                Debug.LogWarning($"[PacketExchange] server failed the request. Tag:{requestTag} Kind:{kind}");
                return PacketExchangeResult<TResponse>.ServerFailed(kind);
            }

            PacketExchangeResult<TResponse> DecodeResponse()
            {
                var deserialized = Deserialize<TResponse>();
                if (deserialized != null) return PacketExchangeResult<TResponse>.Received(deserialized);
                Debug.LogWarning($"[PacketExchange] no usable response. Tag:{requestTag}");
                return PacketExchangeResult<TResponse>.NotReceived(PacketWaitCompletionReason.DeserializeFailed);
            }

            T Deserialize<T>() where T : class
            {
                // 外部通信でサーバーから受信したバイト列の復号境界。MessagePackは復号失敗を例外で通知する
                // Decode boundary for bytes received over the network from the server; MessagePack reports decoding failures as exceptions
                try
                {
                    return MessagePackSerializer.Deserialize<T>(data);
                }
                catch (Exception e)
                {
                    Debug.LogError($"デシリアライズに失敗しました。Tag:{requestTag}\n{e.Message}\n{e.StackTrace}");
                    return null;
                }
            }

            #endregion
        }
    }
}
