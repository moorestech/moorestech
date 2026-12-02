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
                // ネットワーク受信境界で放送の復号失敗を隔離し、直前の一覧を表示用に保持する
                // Isolate decoding failures at the network receive boundary and retain the last displayable list
                ProductionPlanListMessagePack packet;
                try
                {
                    packet = MessagePackSerializer.Deserialize<ProductionPlanListMessagePack>(payload);
                }
                catch (System.Exception error)
                {
                    UnityEngine.Debug.LogError($"[ProductionPlanNetworkEventHandler] cannot decode plan list: {error}");
                    _store.Apply(null);
                    return;
                }
                _store.Apply(packet?.Plans);
            }

            #endregion
        }

    }
}
