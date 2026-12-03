using System;
using System.Collections.Generic;
using Client.Game.InGame.Train.Unit;
using Client.Game.InGame.Train.Network.Diagnostics;
using System.Linq;
using Unity.Profiling;
using UnityEngine;

namespace Client.Game.InGame.Train.Network
{
    // 未来tickのTrain/Railイベントを種類別に保持して、シミュレーションtick到達時に適用する。
    // Buffer future train/rail events by phase and apply them when simulation reaches their tick.
    public sealed class TrainUnitFutureMessageBuffer
    {
        public const uint DummyHash = uint.MaxValue;
        private bool isGetFirstHash = false;

        private readonly TrainUnitTickState _tickState;
        private readonly TrainSynchronizationDiagnostics _diagnostics;
        private readonly SortedDictionary<ulong, ITrainTickBufferedEvent> _futureEvents = new();
        private readonly SortedDictionary<ulong, TrainTickHashState> _futureHashStates = new();
        // イベント種類ごとの適用コストをProfilerで見分ける
        // Tells each event kind's apply cost apart in the Profiler
        private static readonly Dictionary<Type, ProfilerMarker> ApplyMarkers = new();

        public TrainUnitFutureMessageBuffer(TrainUnitTickState tickState, TrainSynchronizationDiagnostics diagnostics)
        {
            _tickState = tickState;
            _diagnostics = diagnostics;
        }

        // イベントを未来tickキューへ積む。
        // Queue a pre-simulation event only when its tick is still in the future.
        public void EnqueueEvent(uint serverTick, uint tickSequenceId, ITrainTickBufferedEvent bufferedEvent)
        {
            _diagnostics.RecordReceived(bufferedEvent?.GetType().Name ?? "NullEvent", serverTick, tickSequenceId);
            _tickState.SetMaxBufferedTickUnifiedId(TrainTickUnifiedIdUtility.CreateTickUnifiedId(serverTick, tickSequenceId));
            if (_tickState.IsPermanentlyWaiting) return;
            if (bufferedEvent == null)
            {
                Debug.LogWarning($"[TrainUnitFutureMessageBuffer] Ignored null event: {serverTick}_{tickSequenceId}");
                return;
            }
            var eventTickUnifiedId = TrainTickUnifiedIdUtility.CreateTickUnifiedId(serverTick, tickSequenceId);
            if (eventTickUnifiedId <= _tickState.GetAppliedTickUnifiedId())
            {
                // 適用済みの統合順序以下は捨てる。
                // Drop events already covered.
                return;
            }
            _futureEvents[eventTickUnifiedId] = bufferedEvent;
        }

        // ハッシュイベントをtick基準でキューへ積む。
        // Queue hash states by tick for tick-aligned verification.
        public void EnqueueHash(uint unitsHash, uint railGraphHash, uint beltTransportHash, uint fluidNetworkHash, uint serverTick, uint tickSequenceId)
        {
            _diagnostics.RecordReceived("Hash", serverTick, tickSequenceId);
            _tickState.SetMaxBufferedTickUnifiedId(TrainTickUnifiedIdUtility.CreateTickUnifiedId(serverTick, tickSequenceId));
            if (_tickState.IsPermanentlyWaiting) return;
            if (isGetFirstHash == false)
            {
                Debug.Log($"1stHash: serverTick={serverTick}, tickSequenceId={tickSequenceId}, ");
                isGetFirstHash = true;
            }
            
            var messageTickUnifiedId = TrainTickUnifiedIdUtility.CreateTickUnifiedId(serverTick, tickSequenceId);
            if (messageTickUnifiedId <= _tickState.GetAppliedTickUnifiedId())
            {
                // 適用済みの統合順序以下は捨てる。
                // Drop hash states already covered.
                return;
            }
            _futureHashStates[messageTickUnifiedId] = new TrainTickHashState(unitsHash, railGraphHash, beltTransportHash, fluidNetworkHash, serverTick, tickSequenceId);
        }

        // 指定tickのハッシュを取り出す。
        // Dequeue hash state at the specified tick.
        public bool TryDequeueHashAtTickSequenceId(ulong tickUnifiedId, out TrainTickHashState message)
        {
            return _futureHashStates.TryGetValue(tickUnifiedId, out message);
        }

        internal void StopRetainingFutureMessages(string reason)
        {
            // 確定停止後は後着を再適用せず、保持済みpayloadも解放する。
            // Never apply late arrivals after a terminal stop and release already retained payloads.
            _tickState.StopPermanently();
            _futureEvents.Clear();
            _futureHashStates.Clear();
            Debug.Log($"[TrainSynchronization] Permanently waiting: {reason}. Released buffered payloads; later payloads are discarded while bounded receive history continues.");
        }
        
        // 対象tickより古いhashは検証対象外として破棄する。
        // Discard hashes older than the requested tick.
        public void DiscardHashesOlderThan(ulong tickUnifiedId)
        {
            while (true)
            {
                if (TryGetFirstHashTickUnifiedId(out var firstTickUnifiedId))
                {
                    if (firstTickUnifiedId < tickUnifiedId)
                    {
                        _futureHashStates.Remove(firstTickUnifiedId);
                        continue;
                    }
                }
                break;
            }
        }

        // full snapshot適用時に呼ぶ
        // Called when a full snapshot is applied
        public void DiscardEventsAtOrBelow(ulong tickUnifiedId)
        {
            while (0 < _futureEvents.Count)
            {
                var firstTickUnifiedId = _futureEvents.First().Key;
                if (tickUnifiedId < firstTickUnifiedId) break;
                _futureEvents.Remove(firstTickUnifiedId);
            }
        }

        // 最初のkeyを取得
        // Get the first key
        public bool TryGetFirstHashTickUnifiedId(out ulong tickUnifiedId)
        {
            tickUnifiedId = UInt64.MaxValue;
            if (_futureHashStates.Count > 0)
            {
                tickUnifiedId = _futureHashStates.First().Key;
                return true;
            }
            return false;
        }
        
        public bool TryFlushEvent(uint currentTick, uint tickSequenceId)
        {
            var eventTickUnifiedId = TrainTickUnifiedIdUtility.CreateTickUnifiedId(currentTick, tickSequenceId);
            return TryFlushEvent(eventTickUnifiedId);
        }
        public bool TryFlushEvent(ulong eventTickUnifiedId)
        {
            if (!_futureEvents.ContainsKey(eventTickUnifiedId))
                return false;
            var bufferedEvent = _futureEvents[eventTickUnifiedId];
            var eventType = bufferedEvent.GetType();
            if (!ApplyMarkers.TryGetValue(eventType, out var applyMarker)) ApplyMarkers[eventType] = applyMarker = new ProfilerMarker($"TickEvent.{eventType.Name}");
            using (applyMarker.Auto()) bufferedEvent.Apply();
            
            // 実行済みイベント以下は再適用不要なので一括破棄する。
            // Drop all events at or below executed unified id to prevent re-apply.
            RemoveEventsAtOrBelow(eventTickUnifiedId);
            _tickState.RecordAppliedTickUnifiedId(eventTickUnifiedId);
            _diagnostics.RecordApplied(eventTickUnifiedId);
            return true;
            
            #region Internal
            void RemoveEventsAtOrBelow(ulong maxTickUnifiedId)
            {
                while (TryGetFirstTickUnifiedId(_futureEvents, out var firstTickUnifiedId) &&
                    firstTickUnifiedId <= maxTickUnifiedId)
                {
                    _futureEvents.Remove(firstTickUnifiedId);
                }
            }
            
            static bool TryGetFirstTickUnifiedId<TValue>(SortedDictionary<ulong, TValue> source, out ulong firstTickUnifiedId)
            {
                using var enumerator = source.GetEnumerator();
                if (enumerator.MoveNext())
                {
                    firstTickUnifiedId = enumerator.Current.Key;
                    return true;
                }
                
                firstTickUnifiedId = 0;
                return false;
            }
            #endregion
        }
    }
}
