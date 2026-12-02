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
            // 計画の無い作成・更新は壊れた要求として拒み、理由を残す
            // A create or update without a plan is a malformed request; refuse it and log why
            if ((request.Operation is ProductionPlanEditOperation.Create or ProductionPlanEditOperation.Update) && request.Plan == null)
            {
                Debug.LogWarning($"[{ProtocolTag}] {request.Operation} without a plan from player {requesterPlayerId}; rejected");
                return new ProductionPlanEditResponseMessagePack(request.SequenceId, ProductionPlanEditResult.Invalid);
            }
            var result = request.Operation switch
            {
                ProductionPlanEditOperation.Create => _mutation.Create(request.Plan.ToJson()),
                ProductionPlanEditOperation.Update => _mutation.Update(request.Plan.ToJson()),
                ProductionPlanEditOperation.Delete => Delete(),
                _ => RejectUnknownOperation(),
            };
            return new ProductionPlanEditResponseMessagePack(request.SequenceId, result);

            #region Internal

            ProductionPlanEditResult Delete()
            {
                if (Guid.TryParse(request.PlanGuidStr, out var guid) && guid != Guid.Empty) return _mutation.Delete(guid);
                Debug.LogWarning($"[{ProtocolTag}] invalid delete id '{request.PlanGuidStr}' from player {requesterPlayerId}; rejected");
                return ProductionPlanEditResult.Invalid;
            }

            ProductionPlanEditResult RejectUnknownOperation()
            {
                Debug.LogWarning($"[{ProtocolTag}] unknown edit operation {request.Operation} from player {requesterPlayerId}; rejected");
                return ProductionPlanEditResult.Invalid;
            }

            #endregion
        }

        public enum ProductionPlanEditOperation
        {
            Create = 1,
            Update = 2,
            Delete = 3,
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

            public static ProductionPlanEditRequestMessagePack CreateNew(ProductionPlanMessagePack plan) => new(ProductionPlanEditOperation.Create, plan, null);
            public static ProductionPlanEditRequestMessagePack CreateUpdate(ProductionPlanMessagePack plan) => new(ProductionPlanEditOperation.Update, plan, null);
            public static ProductionPlanEditRequestMessagePack CreateDelete(Guid planGuid) => new(ProductionPlanEditOperation.Delete, null, planGuid.ToString());
        }

        [MessagePackObject]
        public class ProductionPlanEditResponseMessagePack : ProtocolMessagePackBase
        {
            [Key(2)] public ProductionPlanEditResult? Result { get; set; }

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
