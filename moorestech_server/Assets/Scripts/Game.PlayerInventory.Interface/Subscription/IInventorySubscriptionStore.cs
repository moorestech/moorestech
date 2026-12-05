using System.Collections.Generic;
using UnityEngine;

namespace Game.PlayerInventory.Interface.Subscription
{
    /// <summary>
    /// プレイヤーIDとサブスクライブ中のインベントリの紐付けを管理するインターフェース
    /// Interface for managing player ID and subscribed inventory association
    /// </summary>
    public interface IInventorySubscriptionStore
    {
        List<int> GetSubscribers(ISubInventoryIdentifier identifier);
        
        void Subscribe(int playerId, ISubInventoryIdentifier identifier);
        
        void Unsubscribe(int playerId, ISubInventoryIdentifier identifier);

        // その座標のブロックインベントリを購読しているプレイヤーが1人でも居るか。確保しない(毎tick・ブロックごとに呼ばれるため)
        // Whether anyone subscribes to the block inventory at the position; allocation-free, as it is asked per block every tick
        bool HasBlockSubscribers(Vector3Int position);

        // そのプレイヤーの購読を全部消す(切断時)
        // Removes every subscription of the player (on disconnect)
        void UnsubscribeAll(int playerId);
    }
}
