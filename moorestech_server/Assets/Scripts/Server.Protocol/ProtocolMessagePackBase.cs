using System;
using MessagePack;

namespace Server.Protocol
{
    [MessagePackObject]
    public class ProtocolMessagePackBase
    {
        public static uint ReadFieldCount(byte[] packet, out MessagePackReader reader)
        {
            // 本文が欠けていても応答先の識別を先に行う
            // Keep the prefix readable even when the declared body is incomplete
            var result = MessagePackPrimitives.TryReadArrayHeader(packet, out var count, out var headerSize);
            if (result != MessagePackPrimitives.DecodeResult.Success || count < 2)
                throw new MessagePackSerializationException("Packet header is missing Tag or SequenceId.");
            reader = new MessagePackReader(new ReadOnlyMemory<byte>(packet, headerSize, packet.Length - headerSize));
            return count;
        }

        [Key(0)] public string Tag { get; set; }
        
        [Key(1)] public int SequenceId { get; set; }
    }
}