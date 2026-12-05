using System;
using System.Collections.Generic;
using System.Linq;
using Game.ProductionPlan;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using Server.Event.EventReceive.ProductionPlan;

namespace Server.Protocol.PacketResponse
{
    /// <summary>
    /// ログイン時の初期データとして計画一覧を返す
    /// Returns the plan list as initial data at login
    /// </summary>
    public class ProductionPlanListProtocol : IPacketResponse
    {
        public const string ProtocolTag = "va:productionPlanList";

        private readonly IProductionPlanLookup _lookup;

        public ProductionPlanListProtocol(ServiceProvider serviceProvider)
        {
            _lookup = serviceProvider.GetService<IProductionPlanLookup>();
        }

        public ProtocolMessagePackBase GetResponse(byte[] payload, int requesterPlayerId)
        {
            var request = MessagePackSerializer.Deserialize<ProductionPlanListRequestMessagePack>(payload);
            return new ProductionPlanListResponseMessagePack(request.SequenceId, _lookup.Plans.Select(ProductionPlanMessagePack.FromJson).ToList());
        }

        #region MessagePack

        [MessagePackObject]
        public class ProductionPlanListRequestMessagePack : ProtocolMessagePackBase
        {
            public ProductionPlanListRequestMessagePack() { Tag = ProtocolTag; }
        }

        [MessagePackObject]
        public class ProductionPlanListResponseMessagePack : ProtocolMessagePackBase
        {
            [Key(2)] public List<ProductionPlanMessagePack> Plans { get; set; }

            [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
            public ProductionPlanListResponseMessagePack() { Tag = ProtocolTag; }

            public ProductionPlanListResponseMessagePack(int sequenceId, List<ProductionPlanMessagePack> plans)
            {
                Tag = ProtocolTag;
                SequenceId = sequenceId;
                Plans = plans;
            }
        }

        #endregion
    }
}
