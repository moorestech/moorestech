using Game.Context;
using Game.PlayerConnection;
using Game.PlayerInventory.Interface.Subscription;
using UniRx;

namespace Server.Boot.Loop.PlayerSubscriptionCleanup
{
    // 切断したプレイヤーのインベントリ購読を消す。消さないと、開いたまま切断したブロックの画面用の状態が、送り先の居ないまま毎tick作られ続ける
    // Removes a disconnected player's inventory subscriptions; otherwise the open-screen state of a block left open at disconnect keeps being built every tick for nobody
    public sealed class DisconnectedPlayerSubscriptionCleaner : IBootInitializable
    {
        private readonly PlayerConnectionRegistry _playerConnectionRegistry;
        private readonly IInventorySubscriptionStore _inventorySubscriptionStore;

        public DisconnectedPlayerSubscriptionCleaner(PlayerConnectionRegistry playerConnectionRegistry, IInventorySubscriptionStore inventorySubscriptionStore)
        {
            _playerConnectionRegistry = playerConnectionRegistry;
            _inventorySubscriptionStore = inventorySubscriptionStore;
        }

        public void Load()
        {
            _playerConnectionRegistry.OnPlayerDisconnected.Subscribe(_inventorySubscriptionStore.UnsubscribeAll);
        }
    }
}
