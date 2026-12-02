using Client.Network.API;
using Core.Item.Interface;
using MessagePack;
using Game.Block.Interface.MachineUpgrade;
using Game.UnlockState;
using Server.Event.EventReceive;
using UniRx;
using VContainer.Unity;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// コマンドが目標の可否を調べる参照先
    /// Catalog used by commands to check target eligibility.
    /// </summary>
    public interface IProductionCatalogLookup
    {
        ProductionCatalog GetCurrent();
    }

    /// <summary>
    /// 解放状態の変化を購読して生産カタログを組み直す
    /// Rebuilds the production catalog by following unlock-state changes
    /// </summary>
    public sealed class ProductionCatalogSource : IInitializable, IProductionCatalogLookup
    {
        private readonly IGameUnlockStateData _unlockState;
        private readonly IModuleSlotStackLimitLookup _stackLimit;
        private readonly ILevelInheritanceCraftCapLookup _craftCap;
        private readonly IItemStackLevelLookup _itemStacks;
        private readonly IVanillaApiEvent _vanillaApiEvent;
        private readonly ReactiveProperty<ProductionCatalog> _current = new(ProductionCatalog.Empty);

        public IReadOnlyReactiveProperty<ProductionCatalog> Current => _current;

        // 解放状態を ctor で受けると、その購読（ClientGameUnlockStateData）が先に登録され、組み直しは反映後の値を読む
        // Taking the unlock state in the ctor registers its subscription first, so rebuilds read the applied values
        public ProductionCatalogSource(IGameUnlockStateData unlockState, IModuleSlotStackLimitLookup stackLimit, ILevelInheritanceCraftCapLookup craftCap, IItemStackLevelLookup itemStacks, IVanillaApiEvent vanillaApiEvent)
        {
            _unlockState = unlockState;
            _stackLimit = stackLimit;
            _craftCap = craftCap;
            _itemStacks = itemStacks;
            _vanillaApiEvent = vanillaApiEvent;
        }

        public void Initialize()
        {
            Rebuild();
            _vanillaApiEvent.SubscribeEventResponse(UnlockedEventPacket.EventTag, payload =>
            {
                var kind = MessagePackSerializer.Deserialize<UnlockEventMessagePack>(payload).UnlockEventType;
                if (kind is UnlockEventType.Block or UnlockEventType.MachineRecipe or UnlockEventType.Item) Rebuild();
            });
            _craftCap.OnCraftCapUnlocked.Subscribe(_ => Rebuild());
            // ホストのスタック通知はゲームスレッドから来るため、確認・再構築・公開をメインスレッドに渡す
            // Host stack notifications arrive on the game thread; inspect, rebuild, and publish on the main thread.
            _itemStacks.OnStackLevelUnlocked.ObserveOnMainThread().Subscribe(change =>
            {
                if (_current.Value.TryGetModule(change.itemGuid, out _)) Rebuild();
            });
            _stackLimit.OnStackLimitChanged.Subscribe(_ => Rebuild());

            #region Internal

            void Rebuild()
            {
                _current.Value = ProductionCatalogFromMaster.Build(_unlockState, _stackLimit.CurrentStackLimit, _craftCap, _itemStacks);
            }

            #endregion
        }

        public ProductionCatalog GetCurrent() => _current.Value;
    }
}
