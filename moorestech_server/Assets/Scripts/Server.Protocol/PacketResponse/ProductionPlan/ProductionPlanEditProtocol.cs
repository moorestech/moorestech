using System;
using Game.ProductionPlan;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using Server.Event.EventReceive.ProductionPlan;
using UnityEngine;

namespace Server.Protocol.PacketResponse
{
    /// <summary>
    /// 計画の追加・上書き・削除。応答は結果の種類だけで、一覧は放送イベントで全員へ届く
    /// Adds, overwrites or deletes a plan; the response carries only the result kind, the list arrives to everyone by broadcast
    /// </summary>
    public class ProductionPlanEditProtocol : IPacketResponse
    {
        public const string ProtocolTag = "va:productionPlanEdit";

        private readonly IProductionPlanMutation _mutation;

        public ProductionPlanEditProtocol(ServiceProvider serviceProvider)
        {
            _mutation = serviceProvider.GetService<IProductionPlanMutation>();
        }

        public ProtocolMessagePackBase GetResponse(byte[] payload, int requesterPlayerId)
        {
            var request = MessagePackSerializer.Deserialize<ProductionPlanEditRequestMessagePack>(payload);
            // 計画の無い Upsert は壊れた要求として拒み、理由を残す
            // An Upsert without a plan is a malformed request; refuse it and log why
            if (request.Operation == ProductionPlanEditOperation.Upsert && request.Plan == null)
            {
                Debug.LogWarning($"[{ProtocolTag}] upsert without a plan from player {requesterPlayerId}; rejected");
                return new ProductionPlanEditResponseMessagePack(request.SequenceId, ProductionPlanEditResult.Invalid);
            }
            var result = request.Operation switch
            {
                ProductionPlanEditOperation.Upsert => _mutation.Upsert(request.Plan.ToJson()),
                ProductionPlanEditOperation.Delete => _mutation.Delete(Guid.TryParse(request.PlanGuidStr, out var guid) ? guid : Guid.Empty),
                _ => RejectUnknownOperation(request, requesterPlayerId),
            };
            return new ProductionPlanEditResponseMessagePack(request.SequenceId, result);
        }

        private static ProductionPlanEditResult RejectUnknownOperation(ProductionPlanEditRequestMessagePack request, int playerId)
        {
            Debug.LogWarning($"[{ProtocolTag}] unknown edit operation {request.Operation} from player {playerId}; rejected");
            return ProductionPlanEditResult.Invalid;
        }

        public enum ProductionPlanEditOperation
        {
            Upsert = 0,
            Delete = 1,
        }

        #region MessagePack

        [MessagePackObject]
        public class ProductionPlanEditRequestMessagePack : ProtocolMessagePackBase
        {
            [Key(2)] public ProductionPlanEditOperation Operation { get; set; }
            [Key(3)] public ProductionPlanMessagePack Plan { get; set; }
            [Key(4)] public string PlanGuidStr { get; set; }

            [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
            public ProductionPlanEditRequestMessagePack() { Tag = ProtocolTag; }

            private ProductionPlanEditRequestMessagePack(ProductionPlanEditOperation operation, ProductionPlanMessagePack plan, string planGuidStr)
            {
                Tag = ProtocolTag;
                Operation = operation;
                Plan = plan;
                PlanGuidStr = planGuidStr;
            }

            public static ProductionPlanEditRequestMessagePack CreateUpsert(ProductionPlanMessagePack plan) => new(ProductionPlanEditOperation.Upsert, plan, plan.PlanGuidStr);
            public static ProductionPlanEditRequestMessagePack CreateDelete(Guid planGuid) => new(ProductionPlanEditOperation.Delete, null, planGuid.ToString());
        }

        [MessagePackObject]
        public class ProductionPlanEditResponseMessagePack : ProtocolMessagePackBase
        {
            [Key(2)] public ProductionPlanEditResult Result { get; set; }

            [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
            public ProductionPlanEditResponseMessagePack() { Tag = ProtocolTag; }

            public ProductionPlanEditResponseMessagePack(int sequenceId, ProductionPlanEditResult result)
            {
                Tag = ProtocolTag;
                SequenceId = sequenceId;
                Result = result;
            }
        }

        #endregion
    }
}
