using System.Collections.Generic;
using Game.Context;
using Game.World;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using Server.Event;
using Server.Event.EventReceive;
using UnityEngine;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    // push型イベントを捕捉するsink登録ヘルパー
    // Registers a capturing sink to observe pushed events
    public class EventTestUtil
    {
        // tickを進めず配信を確定し通知元を検証
        // Commit delivery without advancing simulation to isolate each notification source
        public static void CommitBlockStates()
        {
            ((WorldBlockUpdateEvent)ServerContext.WorldBlockUpdateEvent).OnTickEndStatesCommittedInvoke();
        }

        public static CapturedEventSink RegisterCaptureSink(ServiceProvider serviceProvider, int playerId)
        {
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(playerId, sink);
            // 登録時に自動pushされる初期full snapshotを破棄して空キューから開始する
            // Discard initial full snapshots pushed on registration so tests start empty
            sink.TakeAll();
            return sink;
        }

        // ブロック状態の束イベントから、中身の状態を到着順に取り出す
        // Extracts the block states from bundle events in arrival order
        public static List<BlockStateMessagePack> ExtractBlockStates(List<EventMessagePack> events)
        {
            var states = new List<BlockStateMessagePack>();
            foreach (var eventMessage in events)
            {
                if (eventMessage.Tag != ChangeBlockStateEventPacket.EventTag) continue;
                states.AddRange(MessagePackSerializer.Deserialize<BlockStatesTickBundleMessagePack>(eventMessage.Payload).States);
            }
            return states;
        }

        // その座標に届いた項目を、届いた順に上書きした結果を返す(クライアントが保持する状態と同じ)
        // Returns the items delivered for the position overwritten in arrival order (the same as the state a client holds)
        public static Dictionary<string, byte[]> MergeBlockStates(List<BlockStateMessagePack> states, Vector3Int pos)
        {
            var merged = new Dictionary<string, byte[]>();
            foreach (var state in states)
            {
                if ((Vector3Int)state.Position != pos) continue;
                foreach (var detail in state.CurrentStateDetail) merged[detail.Key] = detail.Value;
            }
            return merged;
        }
    }

    // 送信されたイベントをListに溜めるテスト用sink
    // Test sink that captures dispatched events into a list
    public class CapturedEventSink : IPlayerEventSink
    {
        public List<EventMessagePack> Events { get; } = new();

        public void EnqueueEvent(EventMessagePack eventMessagePack)
        {
            Events.Add(eventMessagePack);
        }

        // 現在までのイベントを取り出してクリアする（旧ポーリングの「全返し＆Clear」相当）
        // Take all captured events and clear, mirroring the old poll-and-clear semantics
        public List<EventMessagePack> TakeAll()
        {
            var taken = new List<EventMessagePack>(Events);
            Events.Clear();
            return taken;
        }
    }
}
