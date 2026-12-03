using System;
using System.Collections.Generic;
using Game.ProductionPlan;
using MessagePack;

namespace Server.Event.EventReceive.ProductionPlan
{
#pragma warning disable CS0618
    [MessagePackObject]
    public class ProductionPlanTargetMessagePack
    {
        [Key(0)] public string ItemGuidStr { get; set; }
        [Key(1)] public double PerMinute { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanTargetMessagePack() { }

        public static ProductionPlanTargetMessagePack FromJson(ProductionPlanTargetJsonObject t) => new() { ItemGuidStr = t.ItemGuidStr, PerMinute = t.PerMinute };
        public ProductionPlanTargetJsonObject ToJson() => new() { ItemGuidStr = ItemGuidStr, PerMinute = PerMinute };
    }

    [MessagePackObject]
    public class ProductionPlanBeltMessagePack
    {
        [Key(0)] public int Mode { get; set; }
        [Key(1)] public string BlockGuidStr { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanBeltMessagePack() { }

        public static ProductionPlanBeltMessagePack FromJson(ProductionPlanBeltJsonObject b) => new() { Mode = (int)b.Mode, BlockGuidStr = b.BlockGuidStr };
        public ProductionPlanBeltJsonObject ToJson() => new() { Mode = (PlanBeltModeJson)Mode, BlockGuidStr = BlockGuidStr };
    }

    [MessagePackObject]
    public class ProductionPlanStandardProcessMessagePack
    {
        [Key(0)] public int MaterialKind { get; set; }
        [Key(1)] public string MaterialGuidStr { get; set; }
        [Key(2)] public int MachineMode { get; set; }
        [Key(3)] public string ChoiceGuidStr { get; set; }
        [Key(4)] public List<string> ModuleItemGuidStrs { get; set; }
        [Key(5)] public int Endpoint { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanStandardProcessMessagePack() { }

        public static ProductionPlanStandardProcessMessagePack FromJson(ProductionPlanStandardProcessJsonObject p) => new()
        {
            MaterialKind = (int)p.MaterialKind, MaterialGuidStr = p.MaterialGuidStr, MachineMode = (int)p.MachineMode,
            ChoiceGuidStr = p.ChoiceGuidStr, ModuleItemGuidStrs = new List<string>(p.ModuleItemGuidStrs), Endpoint = (int)p.Endpoint,
        };

        public ProductionPlanStandardProcessJsonObject ToJson() => new()
        {
            MaterialKind = (PlanMaterialKindJson)MaterialKind, MaterialGuidStr = MaterialGuidStr, MachineMode = (PlanMachineModeJson)MachineMode,
            ChoiceGuidStr = ChoiceGuidStr, ModuleItemGuidStrs = ModuleItemGuidStrs, Endpoint = (PlanEndpointJson)Endpoint,
        };
    }

    [MessagePackObject]
    public class ProductionPlanStandardNodePositionMessagePack
    {
        [Key(0)] public int MaterialKind { get; set; }
        [Key(1)] public string MaterialGuidStr { get; set; }
        [Key(2)] public float X { get; set; }
        [Key(3)] public float Y { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanStandardNodePositionMessagePack() { }

        public static ProductionPlanStandardNodePositionMessagePack FromJson(ProductionPlanStandardNodePositionJsonObject n) => new() { MaterialKind = (int)n.MaterialKind, MaterialGuidStr = n.MaterialGuidStr, X = n.X, Y = n.Y };
        public ProductionPlanStandardNodePositionJsonObject ToJson() => new() { MaterialKind = (PlanMaterialKindJson)MaterialKind, MaterialGuidStr = MaterialGuidStr, X = X, Y = Y };
    }
#pragma warning restore CS0618
}
