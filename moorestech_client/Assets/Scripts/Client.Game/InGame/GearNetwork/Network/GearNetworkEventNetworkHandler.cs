using System;
using Client.Game.Common;
using Client.Game.InGame.Train.Network;
using Client.Game.InGame.Train.Network.Diagnostics;
using Client.Game.InGame.Train.Unit;
using Client.Network.API;
using Cysharp.Threading.Tasks;
using Game.Gear.Sync.Message;
using Game.Gear.Sync.State;
using MessagePack;
using Server.Event.EventReceive.GearNetworkSync;
using VContainer.Unity;
using Debug = UnityEngine.Debug;

namespace Client.Game.InGame.GearNetwork.Network
{
    // 歯車網の3イベントを受ける。途中参加の全量は即時に複製を組み、毎tickの差分と作り直しの全量は列車の順序待ちキューへ載せて連番どおりに流す
    // Receives the three gear network events: the join-time full state assembles the replica at once, the per-tick diff and the rebuilt full state ride the train's ordered buffer and flush in sequence order
    // 連番の水位と列車tickの初期化は列車の全量ハンドラが持つ。歯車の全量は同じ登録pushで同じ水位を載せて届くので、ここでは初回同期の完了だけを告げる
    // The train's full snapshot handler owns the watermark and tick initialization; the gear full state arrives in the same registration push with the same watermark, so this only reports initial sync completion
    public sealed class GearNetworkEventNetworkHandler : IInitializable, IDisposable, IInitialEventApplyWaitTarget
    {
        private readonly IVanillaApiEvent _vanillaApiEvent;
        private readonly GearNetworkClientCache _cache;
        private readonly TrainUnitFutureMessageBuffer _futureMessageBuffer;
        private readonly TrainUnitTickState _tickState;
        private readonly TrainSynchronizationDiagnostics _diagnostics;
        private IDisposable _fullSnapshotSubscription;
        private IDisposable _tickDiffSubscription;
        private IDisposable _rebuiltFullStateSubscription;

        // 適用完了の通知口。列車・ベルト・流体と同じく、途中参加の全量の適用で満了・失敗で失格になる
        // Completion source for the apply; as with the train, belt and fluid, fulfilled by the join-time full state apply and failed on error
        private readonly UniTaskCompletionSource _initialApplyCompletion = new();

        public GearNetworkEventNetworkHandler(
            IVanillaApiEvent vanillaApiEvent,
            GearNetworkClientCache cache,
            TrainUnitFutureMessageBuffer futureMessageBuffer,
            TrainUnitTickState tickState,
            TrainSynchronizationDiagnostics diagnostics)
        {
            _vanillaApiEvent = vanillaApiEvent;
            _cache = cache;
            _futureMessageBuffer = futureMessageBuffer;
            _tickState = tickState;
            _diagnostics = diagnostics;
        }

        public void Initialize()
        {
            _fullSnapshotSubscription = _vanillaApiEvent.SubscribeEventResponse(GearNetworkFullSnapshotEventPacket.EventTag, HandleFullSnapshot);
            _tickDiffSubscription = _vanillaApiEvent.SubscribeEventResponse(GearNetworkTickEventPacket.TickDiffEventTag, HandleTickDiff);
            _rebuiltFullStateSubscription = _vanillaApiEvent.SubscribeEventResponse(GearNetworkTickEventPacket.RebuiltFullStateEventTag, HandleRebuiltFullState);
        }

        public UniTask WaitForInitialApplyAsync()
        {
            return _initialApplyCompletion.Task;
        }

        private void HandleFullSnapshot(byte[] payload)
        {
            // 外部境界: 受信payloadのデシリアライズと通信形からの変換(列の長さが食い違うと例外)を隔離する。失敗は完了ソースへ畳み(畳まないと起動待ちが終わらない)、列車ごと同期を止める
            // External boundary isolating the deserialization and the wire-form conversion (throws on mismatched columns); a failure is folded into the completion source (or the startup wait never ends) and stops the sync together with the train
            GearNetworkFullStateMessagePack message;
            GearNetworkFullState fullState;
            try
            {
                message = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(payload);
                fullState = message.ToFullState();
            }
            catch (Exception deserializeException)
            {
                _initialApplyCompletion.TrySetException(deserializeException);
                Debug.LogError($"[GearNetworkSync] 途中参加の全量のデシリアライズに失敗しました: {deserializeException}");
                _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkInitialSnapshotFailed");
                return;
            }
            _diagnostics.RecordReceived("GearNetworkFullSnapshot", message.ServerTick, message.TickSequenceId);
            _tickState.SetMaxBufferedTickUnifiedId(TrainTickUnifiedIdUtility.CreateTickUnifiedId(message.ServerTick, message.TickSequenceId));
            if (!CanApplyInitialSnapshot()) return;

            // 自己矛盾した全量は組めない。複製が無いまま順序適用とハッシュ照合が進むと落ち続けるので、列車ごと同期を止める
            // A self-contradicting full state cannot be assembled; ordered applies and hash checks would keep failing without a replica, so stop the sync together with the train
            if (!_cache.ApplyFullState(fullState))
            {
                _initialApplyCompletion.TrySetException(new InvalidOperationException("The join-time gear full state is inconsistent."));
                Debug.LogError("[GearNetworkSync] 途中参加の全量から複製を組み立てられませんでした（全量が自己矛盾。理由は直前のログ）");
                _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkInitialApplyFailed");
                return;
            }
            _initialApplyCompletion.TrySetResult();

            #region Internal

            bool CanApplyInitialSnapshot()
            {
                if (_initialApplyCompletion.Task.Status == UniTaskStatus.Pending) return true;
                // 失敗・恒久停止の理由は通知済み。完了済みの全量の再適用だけを説明する
                // Failure and permanent-stop reasons were already logged; explain only completed full-state rejection
                if (_initialApplyCompletion.Task.Status == UniTaskStatus.Succeeded && !_tickState.IsPermanentlyWaiting)
                    Debug.LogWarning("[GearNetworkSync] Ignored join-time full state after initial synchronization completed.");
                return false;
            }

            #endregion
        }

        private void HandleTickDiff(byte[] payload)
        {
            // 外部境界: 受信payloadのデシリアライズだけを隔離する。壊れた差分は黙って落とさず、列車ごと同期を止めて理由を残す
            // External boundary isolating only the deserialization of the received payload; a corrupt diff is not dropped silently but stops the sync together with the train, leaving the reason
            GearNetworkTickDiffMessagePack message;
            try
            {
                message = MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(payload);
            }
            catch (Exception deserializeException)
            {
                Debug.LogError($"[GearNetworkSync] 歯車差分のデシリアライズに失敗しました: {deserializeException}");
                _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkTickDiffDeserializeFailed");
                return;
            }
            var tickUnifiedId = TrainTickUnifiedIdUtility.CreateTickUnifiedId(message.ServerTick, message.TickSequenceId);
            _futureMessageBuffer.EnqueueEvent(message.ServerTick, message.TickSequenceId, new GearNetworkTickDiffBufferedEvent(_cache, _futureMessageBuffer, _diagnostics, tickUnifiedId, message.ToDiff()));
        }

        private void HandleRebuiltFullState(byte[] payload)
        {
            // 外部境界: 受信payloadのデシリアライズだけを隔離する(HandleTickDiff と同じ扱い)
            // External boundary isolating only the deserialization of the received payload (handled like HandleTickDiff)
            GearNetworkFullStateMessagePack message;
            try
            {
                message = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(payload);
            }
            catch (Exception deserializeException)
            {
                Debug.LogError($"[GearNetworkSync] 作り直し後の全量のデシリアライズに失敗しました: {deserializeException}");
                _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkRebuiltFullStateDeserializeFailed");
                return;
            }
            var tickUnifiedId = TrainTickUnifiedIdUtility.CreateTickUnifiedId(message.ServerTick, message.TickSequenceId);
            _futureMessageBuffer.EnqueueEvent(message.ServerTick, message.TickSequenceId, new GearNetworkRebuiltFullStateBufferedEvent(_cache, _futureMessageBuffer, _diagnostics, tickUnifiedId, message.ToFullState()));
        }

        public void Dispose()
        {
            _fullSnapshotSubscription?.Dispose();
            _tickDiffSubscription?.Dispose();
            _rebuiltFullStateSubscription?.Dispose();
        }
    }
}
