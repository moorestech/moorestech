using System;
using System.Text;
using MessagePack;
using Server.Protocol;
using Server.Protocol.RequestFailure;

namespace Client.Network.API
{
    // 受信パケット先頭のTag・SequenceIdだけを読み、本体の走査を省く
    // Reads only the leading Tag and SequenceId so the packet body is never walked
    public readonly struct ProtocolPacketHeader
    {
        private static readonly byte[] EventStreamTagUtf8 = Encoding.UTF8.GetBytes(EventStreamMessagePack.ProtocolTag);
        private static readonly byte[] RequestFailureTagUtf8 = Encoding.UTF8.GetBytes(RequestFailureResponseMessagePack.ProtocolTag);

        public readonly bool IsEventStream;
        public readonly bool IsRequestFailure;
        public readonly int SequenceId;

        private ProtocolPacketHeader(bool isEventStream, bool isRequestFailure, int sequenceId)
        {
            IsEventStream = isEventStream;
            IsRequestFailure = isRequestFailure;
            SequenceId = sequenceId;
        }

        public static ProtocolPacketHeader Read(byte[] data)
        {
            // ProtocolMessagePackBaseは配列形式で[0]=Tag, [1]=SequenceId
            // ProtocolMessagePackBase is array-encoded as [0]=Tag, [1]=SequenceId
            var reader = new MessagePackReader(new ReadOnlyMemory<byte>(data));
            if (!reader.TryReadArrayHeader(out var fieldCount) || fieldCount < 2)
                throw new MessagePackSerializationException("Response header is missing Tag or SequenceId.");
            var (isEventStream, isRequestFailure) = ReadTagKind(ref reader);
            var sequenceId = reader.ReadInt32();
            return new ProtocolPacketHeader(isEventStream, isRequestFailure, sequenceId);

            #region Internal

            static (bool isEventStream, bool isRequestFailure) ReadTagKind(ref MessagePackReader tagReader)
            {
                // Tag文字列を確保せずUTF8のまま比較する
                // Compare the tag as raw UTF8 without allocating a string
                if (tagReader.TryReadNil()) return (false, false);
                if (tagReader.TryReadStringSpan(out var tagSpan)) return (tagSpan.SequenceEqual(EventStreamTagUtf8), tagSpan.SequenceEqual(RequestFailureTagUtf8));

                // 分割バッファ時のみ文字列化して比較する
                // Fall back to a string only when the buffer is not contiguous
                var tag = tagReader.ReadString();
                return (tag == EventStreamMessagePack.ProtocolTag, tag == RequestFailureResponseMessagePack.ProtocolTag);
            }

            #endregion
        }
    }
}
