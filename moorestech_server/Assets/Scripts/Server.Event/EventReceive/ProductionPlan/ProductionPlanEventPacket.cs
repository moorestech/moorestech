using Game.Context;
using Game.ProductionPlan;
using MessagePack;
using UniRx;

namespace Server.Event.EventReceive.ProductionPlan
{
    /// <summary>
    /// 計画一覧が変わるたびに、一覧全体を全プレイヤーへ放送する
    /// Broadcasts the whole plan list to every player whenever it changes
    /// </summary>
    public class ProductionPlanEventPacket : IBootInitializable
    {
        public const string EventTag = "va:event:productionPlans";

        private readonly EventProtocolProvider _eventProtocolProvider;
        private readonly IProductionPlanLookup _lookup;

        public ProductionPlanEventPacket(EventProtocolProvider eventProtocolProvider, IProductionPlanLookup lookup)
        {
            _eventProtocolProvider = eventProtocolProvider;
            _lookup = lookup;
        }

        public void Load()
        {
            _lookup.OnPlansChanged.Subscribe(_ =>
            {
                var payload = MessagePackSerializer.Serialize(new ProductionPlanListMessagePack(_lookup.Plans));
                _eventProtocolProvider.AddBroadcastEvent(EventTag, payload);
            });
        }
    }
}
