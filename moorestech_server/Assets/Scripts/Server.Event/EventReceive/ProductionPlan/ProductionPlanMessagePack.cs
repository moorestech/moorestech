using System;
using System.Collections.Generic;
using System.Linq;
using Game.ProductionPlan;
using MessagePack;

namespace Server.Event.EventReceive.ProductionPlan
{
    /// <summary>
    /// 計画1件の転送形。セーブ形（ProductionPlanJsonObject）と1対1
    /// Wire form of one plan; maps 1:1 to the saved form (ProductionPlanJsonObject)
    /// </summary>
    [MessagePackObject]
    public class ProductionPlanMessagePack
    {
        [Key(0)] public string PlanGuidStr { get; set; }
        [Key(1)] public string Name { get; set; }
        [Key(2)] public List<ProductionPlanTargetMessagePack> Targets { get; set; }
        [Key(3)] public ProductionPlanBeltMessagePack Belt { get; set; }
        [Key(4)] public List<ProductionPlanStandardProcessMessagePack> StandardProcesses { get; set; }
        [Key(5)] public List<ProductionPlanStandardNodePositionMessagePack> StandardNodePositions { get; set; }
        [Key(6)] public List<ProductionPlanRegenerationProcessMessagePack> RegenerationProcesses { get; set; }
        [Key(7)] public List<ProductionPlanRegenerationNodePositionMessagePack> RegenerationNodePositions { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanMessagePack()
        {
        }

        public static ProductionPlanMessagePack FromJson(ProductionPlanJsonObject plan)
        {
#pragma warning disable CS0618
            return new ProductionPlanMessagePack
            {
                PlanGuidStr = plan.PlanGuidStr,
                Name = plan.Name,
                Targets = plan.Targets.Select(ProductionPlanTargetMessagePack.FromJson).ToList(),
                Belt = ProductionPlanBeltMessagePack.FromJson(plan.Belt),
                StandardProcesses = plan.StandardProcesses.Select(ProductionPlanStandardProcessMessagePack.FromJson).ToList(),
                StandardNodePositions = plan.StandardNodePositions.Select(ProductionPlanStandardNodePositionMessagePack.FromJson).ToList(),
                RegenerationProcesses = plan.RegenerationProcesses.Select(ProductionPlanRegenerationProcessMessagePack.FromJson).ToList(),
                RegenerationNodePositions = plan.RegenerationNodePositions.Select(ProductionPlanRegenerationNodePositionMessagePack.FromJson).ToList(),
            };
#pragma warning restore CS0618
        }

        // 受信側の検証は ProductionPlanDatastore が行う。ここは形を写すだけ
        // ProductionPlanDatastore validates on receipt; this only copies the shape
        public ProductionPlanJsonObject ToJson()
        {
            return new ProductionPlanJsonObject(Guid.TryParse(PlanGuidStr, out var guid) ? guid : Guid.Empty, Name,
                Targets?.Select(t => t?.ToJson()).ToList(),
                Belt?.ToJson(),
                StandardProcesses?.Select(p => p?.ToJson()).ToList(),
                StandardNodePositions?.Select(n => n?.ToJson()).ToList(),
                RegenerationProcesses?.Select(p => p?.ToJson()).ToList(),
                RegenerationNodePositions?.Select(n => n?.ToJson()).ToList());
        }
    }

    [MessagePackObject]
    public class ProductionPlanListMessagePack
    {
        [Key(0)] public List<ProductionPlanMessagePack> Plans { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanListMessagePack()
        {
        }

        public ProductionPlanListMessagePack(IReadOnlyList<ProductionPlanJsonObject> plans)
        {
            Plans = plans.Select(ProductionPlanMessagePack.FromJson).ToList();
        }
    }
}
