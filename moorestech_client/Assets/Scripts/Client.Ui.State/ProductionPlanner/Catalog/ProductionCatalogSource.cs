using Client.Network.API;
using Game.Block.Interface.MachineUpgrade;
using Game.UnlockState;
using Server.Event.EventReceive;
using UniRx;
using VContainer.Unity;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 今の生産カタログを引く口（目標にできるかの判定でコマンドが使う）
    /// Port to read the current production catalog (commands use it to judge targets)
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
        private readonly IVanillaApiEvent _vanillaApiEvent;
        private readonly ReactiveProperty<ProductionCatalog> _current = new(ProductionCatalog.Empty);

        public IReadOnlyReactiveProperty<ProductionCatalog> Current => _current;

        public ProductionCatalog GetCurrent() => _current.Value;

        // 解放状態を ctor で受けると、その購読（ClientGameUnlockStateData）が先に登録され、組み直しは反映後の値を読む
        // Taking the unlock state in the ctor registers its subscription first, so rebuilds read the applied values
        public ProductionCatalogSource(IGameUnlockStateData unlockState, IModuleSlotStackLimitLookup stackLimit, IVanillaApiEvent vanillaApiEvent)
        {
            _unlockState = unlockState;
            _stackLimit = stackLimit;
            _vanillaApiEvent = vanillaApiEvent;
        }

        public void Initialize()
        {
            Rebuild();
            _vanillaApiEvent.SubscribeEventResponse(UnlockedEventPacket.EventTag, _ => Rebuild());
            _stackLimit.OnStackLimitChanged.Subscribe(_ => Rebuild());

            #region Internal

            void Rebuild()
            {
                _current.Value = ProductionCatalogFromMaster.Build(_unlockState, _stackLimit.CurrentStackLimit);
            }

            #endregion
        }
    }
}
