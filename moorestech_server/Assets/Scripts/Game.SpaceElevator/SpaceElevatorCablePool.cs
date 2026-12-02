using System;
using Core.Master;
using Game.Block.Interface.Component;
using Game.Context;
using Game.Orbit;
using Game.SpaceElevator.Save;
using UniRx;
using UnityEngine;

namespace Game.SpaceElevator
{
    /// <summary>
    ///     ワールドに1つのケーブルプール。ケーブルの軌道到着で増え、接続で減り、接続済み拠点の撤去で戻る（ADR 0092）
    ///     The world's single cable pool: grows on cable orbital arrivals, shrinks on connections, refills when a connected base is removed (ADR 0092)
    /// </summary>
    public class SpaceElevatorCablePool : IBootInitializable
    {
        public int Amount { get; private set; }
        public IObservable<int> OnAmountChanged => _onAmountChanged;

        private readonly Subject<int> _onAmountChanged = new();
        private readonly IOrbitalArrivalService _orbitalArrivalService;

        public SpaceElevatorCablePool(IOrbitalArrivalService orbitalArrivalService)
        {
            _orbitalArrivalService = orbitalArrivalService;
        }

        public void Load()
        {
            // ケーブルの到着だけを数える。どの打ち上げ口から来たかは見ない
            // Count only cable arrivals, regardless of which launch site sent them
            _orbitalArrivalService.OnOrbitalArrival.Subscribe(arrival =>
            {
                // silent-ok: ケーブル以外の到着はプールの対象外 / 他の到着は各打ち上げ口の成果として届く
                if (!SpaceElevatorCableItems.Contains(arrival.PayloadItemId)) return;
                Add(arrival.PayloadCount);
            });
        }

        // 次の1基の本数が残っているか。接続できるかの判定はここだけが持つ
        // Whether the next base's cost remains; this is the only place that judges whether a base can connect
        internal bool HasEnough(long count)
        {
            return count <= Amount;
        }

        // 足りれば引いてtrue。足りなければ何もしない（接続サービスだけが使う）
        // Take the count and return true when enough remains; otherwise change nothing (only the connection service uses this)
        internal bool TryTake(long count)
        {
            if (!HasEnough(count)) return false;
            SetAmount((int)(Amount - count));
            return true;
        }

        internal void Add(long count)
        {
            EnsureCanAdd(count);
            SetAmount((int)(Amount + count));
        }

        internal bool CanAdd(long count)
        {
            return 0 <= count && count <= int.MaxValue - Amount;
        }

        // 到着と撤去返却の確定前に検査し、失敗時は残量も通知も変えない
        // Validate before committing an arrival or removal refund, leaving amount and notifications unchanged on failure
        internal void EnsureCanAdd(long count)
        {
            if (CanAdd(count)) return;
            var reason = $"ケーブルプールの加算が整数範囲を超えます amount:{Amount} count:{count} max:{int.MaxValue}";
            Debug.LogError(reason);
            throw new InvalidOperationException(reason);
        }

        public bool CanAcceptArrival(ItemId itemId, int count)
        {
            return !SpaceElevatorCableItems.Contains(itemId) || (0 <= count && count <= int.MaxValue - Amount);
        }

        public SpaceElevatorCablePoolSaveData GetSaveData()
        {
            return new SpaceElevatorCablePoolSaveData { CableCount = Amount };
        }

        public void Restore(SpaceElevatorCablePoolSaveData saveData)
        {
            // 負の残量は手編集による破損。黙って0にせず止める
            // A negative amount means a hand-edited save; stop instead of silently clamping to zero
            if (saveData.CableCount < 0)
            {
                var reason = $"セーブの spaceElevatorCablePool.cableCount が負です value:{saveData.CableCount}";
                Debug.LogError(reason);
                throw new InvalidOperationException(reason);
            }
            SetAmount(saveData.CableCount);
        }

        private void SetAmount(int amount)
        {
            Amount = amount;
            _onAmountChanged.OnNext(amount);
        }
    }
}
