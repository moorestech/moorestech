using System;
using System.Collections.Generic;
using UniRx;

namespace Game.PlayerConnection
{
    // 接続中の playerId を管理し、乗車システムの IPlayerConnectionChecker として使う。
    // Tracks connected playerIds and serves as the riding system's IPlayerConnectionChecker.
    public class PlayerConnectionRegistry : IPlayerConnectionChecker
    {
        private readonly HashSet<int> _connectedPlayerIds = new();
        private readonly object _lock = new();
        private readonly Subject<int> _disconnectedSubject = new();

        public IObservable<int> OnPlayerDisconnected => _disconnectedSubject;

        public void Register(int playerId)
        {
            lock (_lock)
            {
                _connectedPlayerIds.Add(playerId);
            }
        }

        public void Unregister(int playerId)
        {
            lock (_lock)
            {
                // 集合の更新と切断通知を1ロックで行う。Unregister は tick 末尾の入力適用(ITickEndPacketEntry.Process)からだけ呼ばれ、切断の購読者(購読の掃除など)は tick スレッドで動く
                // Update the set and fire the disconnect notification under one lock; Unregister is called only from tick-end input application (ITickEndPacketEntry.Process), so disconnect subscribers (e.g. subscription cleanup) run on the tick thread
                // 登録済み playerId の切断だけを通知する。
                // Notify only when a registered player actually disconnects.
                if (_connectedPlayerIds.Remove(playerId))
                {
                    _disconnectedSubject.OnNext(playerId);
                }
            }
        }

        public bool IsConnected(int playerId)
        {
            lock (_lock)
            {
                return _connectedPlayerIds.Contains(playerId);
            }
        }

        // 呼び出し側が走査する間に集合が変わらないよう複製を返す
        // Returns a copy so the set cannot change while the caller iterates it
        public IReadOnlyCollection<int> ConnectedPlayerIds()
        {
            lock (_lock)
            {
                return new List<int>(_connectedPlayerIds);
            }
        }
    }
}
