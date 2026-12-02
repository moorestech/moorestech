using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using JetBrains.Annotations;
using MessagePack;
using Server.Event;
using Server.Protocol;
using UniRx;
using UnityEngine;

namespace Client.Network.API
{
    /// <summary>
    ///     送信されたパケットの応答パケットを<see cref="ServerCommunicator" />から受け取り、呼び出し元に返すクラス
    /// </summary>
    public class PacketExchangeManager
    {
        public static readonly TimeSpan ResponseTimeout = TimeSpan.FromSeconds(10);
        private readonly PacketSender _packetSender;

        private readonly Dictionary<int, ResponseWaiter> _responseWaiters = new();
        private readonly ConcurrentQueue<byte[]> _receivedPackets = new();
        private readonly Subject<EventMessagePack> _eventPacketSubject = new();

        private int _sequenceId;

        // pushイベントの購読口
        // Subscription point for pushed events
        public IObservable<EventMessagePack> OnEventPacket => _eventPacketSubject;

        public PacketExchangeManager(PacketSender packetSender)
        {
            _packetSender = packetSender;
            TimeOutUpdate().Forget();
            DispatchReceivedPacketsLoop().Forget();

            #region Internal

            async UniTask DispatchReceivedPacketsLoop()
            {
                while (true)
                {
                    // 到着順を保ったままメインスレッドで直列ディスパッチする（順序契約）
                    // Dispatch serially on the main thread preserving arrival order (ordering contract)
                    await UniTask.Yield(PlayerLoopTiming.Update);
                    using var dispatchScope = EventDispatchProfilerMarkers.DispatchReceivedPackets.Auto();
                    while (_receivedPackets.TryDequeue(out var data))
                    {
                        // 外部入力デシリアライズ＋購読者呼び出しの境界隔離。1packetの失敗で受信ループを殺さない
                        // External-input boundary: isolate deserialize/subscriber failures so one packet never kills the loop
                        try
                        {
                            DispatchPacket(data);
                        }
                        catch (Exception e)
                        {
                            Debug.LogError($"[PacketExchangeManager] Packet dispatch failed. Continuing.\n{e.Message}\n{e.StackTrace}");
                        }
                    }
                }
            }

            #endregion
        }

        private void DispatchPacket(byte[] data)
        {
            ProtocolPacketHeader header;
            using (EventDispatchProfilerMarkers.ReadPacketHeader.Auto()) header = ProtocolPacketHeader.Read(data);

            // イベントpushはSequenceId照合ではなくイベントストリームへ流す
            // Route pushed events to the event stream instead of sequence matching
            if (header.IsEventStream)
            {
                EventStreamMessagePack eventPacket;
                using (EventDispatchProfilerMarkers.DeserializeEventStream.Auto()) eventPacket = MessagePackSerializer.Deserialize<EventStreamMessagePack>(data);
                using (EventDispatchProfilerMarkers.RouteEvent.Auto()) _eventPacketSubject.OnNext(eventPacket.Event);
                return;
            }

            using var routeResponseScope = EventDispatchProfilerMarkers.RouteResponse.Auto();
            var sequence = header.SequenceId;
            if (!_responseWaiters.ContainsKey(sequence)) return;
            // サーバーの失敗応答は理由を分けて待ちへ渡す
            // Hand server failure responses to the waiter with a distinct reason
            var reason = header.IsRequestFailure ? PacketWaitCompletionReason.RequestFailed : PacketWaitCompletionReason.Received;
            _responseWaiters[sequence].WaitSubject.OnNext((data, reason));
            _responseWaiters.Remove(sequence);
        }

        private async UniTask TimeOutUpdate()
        {
            while (true)
            {
                // タイムアウト済みの sequenceId を先にスナップショットする
                // Snapshot expired sequenceIds first so we don't mutate while iterating
                var expired = new List<int>();
                foreach (var kv in _responseWaiters)
                {
                    if (kv.Value.HasExpired(DateTime.Now))
                        expired.Add(kv.Key);
                }

                // タイムアウトを明示的に通知して削除する
                // Notify waiters that the packet timed out and remove them
                foreach (var sequenceId in expired)
                {
                    _responseWaiters[sequenceId].WaitSubject.OnNext((null, PacketWaitCompletionReason.Timeout));
                    _responseWaiters.Remove(sequenceId);
                }

                await UniTask.Delay(1000);
            }
        }

        // 受信スレッドから呼ばれる。処理はメインスレッドの直列ループに委譲する
        // Called from the receive thread; processing is deferred to the serial main-thread loop
        public void EnqueueReceivedPacket(byte[] data)
        {
            _receivedPackets.Enqueue(data);
        }

        // 従来互換: 成功時はレスポンス、失敗/タイムアウト時は null を返す
        // Backwards-compatible wrapper: returns the response on success, null otherwise
        [CanBeNull]
        public async UniTask<TResponse> GetPacketResponse<TResponse>(ProtocolMessagePackBase request, CancellationToken ct) where TResponse : ProtocolMessagePackBase
        {
            var result = await GetPacketResult<TResponse>(request, ct);
            return result.Response;
        }

        // UIの期限と独立して、同じsequenceの最終応答を保持する
        // Retain the final response for the same sequence independently of the UI deadline
        internal UniTask<PacketExchangeResult<TResponse>> GetFinalPacketResponse<TResponse>(ProtocolMessagePackBase request, CancellationToken ct) where TResponse : ProtocolMessagePackBase
        {
            return WaitResult<TResponse>(request, ct, 0);
        }

        // 共通期限で待ち、サーバーの失敗の種類まで受け取る
        // Wait with the shared deadline and receive the server failure kind as well
        internal UniTask<PacketExchangeResult<TResponse>> GetPacketResult<TResponse>(ProtocolMessagePackBase request, CancellationToken ct) where TResponse : ProtocolMessagePackBase
        {
            return WaitResult<TResponse>(request, ct, (int)ResponseTimeout.TotalSeconds);
        }

        // 完了理由が必要な呼び出し元向け（タイムアウトを区別したい場合に使う）
        // For callers that need to distinguish between timeout and other failures
        public UniTask<(TResponse response, PacketWaitCompletionReason reason)> GetPacketResponseWithReason<TResponse>(ProtocolMessagePackBase request, CancellationToken ct) where TResponse : ProtocolMessagePackBase
        {
            return GetPacketResponseWithReason<TResponse>(request, ct, (int)ResponseTimeout.TotalSeconds);
        }

        public async UniTask<(TResponse response, PacketWaitCompletionReason reason)> GetPacketResponseWithReason<TResponse>(ProtocolMessagePackBase request, CancellationToken ct, int timeoutSeconds) where TResponse : ProtocolMessagePackBase
        {
            var result = await WaitResult<TResponse>(request, ct, timeoutSeconds);
            return (result.Response, result.Reason);
        }

        private async UniTask<PacketExchangeResult<TResponse>> WaitResult<TResponse>(ProtocolMessagePackBase request, CancellationToken ct, int timeoutSeconds) where TResponse : ProtocolMessagePackBase
        {
            // 送信してから同じsequenceの待ちを登録し、完了理由ごとに復号する
            // Send, register the wait for the same sequence, then decode per completion reason
            _sequenceId++;
            request.SequenceId = _sequenceId;
            _packetSender.Send(request);

            var responseWaiter = new ResponseWaiter(new Subject<(byte[] data, PacketWaitCompletionReason reason)>(), timeoutSeconds);
            _responseWaiters.Add(_sequenceId, responseWaiter);
            var (data, reason) = await responseWaiter.WaitSubject.ToUniTask(true, ct);
            return PacketWaitResultDecoder.Decode<TResponse>(request.Tag, data, reason);
        }
    }
}
