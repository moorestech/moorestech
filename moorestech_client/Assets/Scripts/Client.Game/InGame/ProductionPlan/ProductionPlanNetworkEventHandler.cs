using Client.Network.API;
using MessagePack;
using Server.Event.EventReceive.ProductionPlan;
using VContainer.Unity;

namespace Client.Game.InGame.ProductionPlan
{
    /// <summary>
    /// 計画一覧の放送を購読して ClientProductionPlanStore へ適用する（前例 HotbarNetworkEventHandler）
    /// Subscribes to plan list broadcasts and applies them to ClientProductionPlanStore (precedent HotbarNetworkEventHandler)
    /// </summary>
    public sealed class ProductionPlanNetworkEventHandler : IInitializable
    {
        private readonly IVanillaApiEvent _vanillaApiEvent;
        private readonly ClientProductionPlanStore _store;

        public ProductionPlanNetworkEventHandler(IVanillaApiEvent vanillaApiEvent, ClientProductionPlanStore store)
        {
            _vanillaApiEvent = vanillaApiEvent;
            _store = store;
        }

        public void Initialize()
        {
            _vanillaApiEvent.SubscribeEventResponse(ProductionPlanEventPacket.EventTag, OnPlansReceived);

            #region Internal

            void OnPlansReceived(byte[] payload)
            {
                var packet = MessagePackSerializer.Deserialize<ProductionPlanListMessagePack>(payload);
                _store.Apply(packet?.Plans);
            }

            #endregion
        }

    }
}
