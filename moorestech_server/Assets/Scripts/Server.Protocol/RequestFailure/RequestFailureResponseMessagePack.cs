using System;
using MessagePack;

namespace Server.Protocol.RequestFailure
{
    // 要求処理の例外を発行元へ通知
    // Notify the requester of a handling exception.
    [MessagePackObject]
    public class RequestFailureResponseMessagePack : ProtocolMessagePackBase
    {
        public const string ProtocolTag = "va:requestFailure";

        [Key(2)] public RequestFailureKind Kind { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public RequestFailureResponseMessagePack() { }

        public RequestFailureResponseMessagePack(RequestFailureKind kind, int sequenceId)
        {
            Tag = ProtocolTag;
            SequenceId = sequenceId;
            Kind = kind;
        }
    }
}
