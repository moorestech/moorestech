using System;
using MessagePack;

namespace Server.Protocol.RequestFailure
{
    // 要求の処理中に例外が出たとき、その要求へ返す失敗の応答
    // The failure response returned to a request whose handling threw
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
