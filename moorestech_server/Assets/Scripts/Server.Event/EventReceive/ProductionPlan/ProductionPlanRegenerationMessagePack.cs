using System;
using System.Collections.Generic;
using Game.ProductionPlan;
using MessagePack;

namespace Server.Event.EventReceive.ProductionPlan
{
#pragma warning disable CS0618
    /// <summary>
    /// 再生工程の設定と箱の位置の転送形。セーブ形と1対1
    /// Wire forms of regeneration settings and box positions; 1:1 with the saved forms
    /// </summary>
    [MessagePackObject]
    public class ProductionPlanRegenerationProcessMessagePack
    {
        [Key(0)] public int MaterialKind { get; set; }
        [Key(1)] public string MaterialGuidStr { get; set; }
        [Key(2)] public string RecipeGuidStr { get; set; }
        [Key(3)] public List<string> ModuleItemGuidStrs { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanRegenerationProcessMessagePack() { }

        internal static ProductionPlanRegenerationProcessMessagePack FromJson(ProductionPlanRegenerationProcessJsonObject p) => new()
        {
            MaterialKind = (int)p.MaterialKind,
            MaterialGuidStr = p.MaterialGuidStr,
            RecipeGuidStr = p.RecipeGuidStr,
            ModuleItemGuidStrs = new List<string>(p.ModuleItemGuidStrs),
        };

        internal ProductionPlanRegenerationProcessJsonObject ToJson() => new()
        {
            MaterialKind = (PlanMaterialKindJson)MaterialKind,
            MaterialGuidStr = MaterialGuidStr,
            RecipeGuidStr = RecipeGuidStr,
            ModuleItemGuidStrs = ModuleItemGuidStrs,
        };
    }

    [MessagePackObject]
    public class ProductionPlanRegenerationNodePositionMessagePack
    {
        [Key(0)] public int MaterialKind { get; set; }
        [Key(1)] public string MaterialGuidStr { get; set; }
        [Key(2)] public string RecipeGuidStr { get; set; }
        [Key(3)] public float X { get; set; }
        [Key(4)] public float Y { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanRegenerationNodePositionMessagePack() { }

        internal static ProductionPlanRegenerationNodePositionMessagePack FromJson(ProductionPlanRegenerationNodePositionJsonObject n) => new()
        {
            MaterialKind = (int)n.MaterialKind,
            MaterialGuidStr = n.MaterialGuidStr,
            RecipeGuidStr = n.RecipeGuidStr,
            X = n.X,
            Y = n.Y,
        };

        internal ProductionPlanRegenerationNodePositionJsonObject ToJson() => new()
        {
            MaterialKind = (PlanMaterialKindJson)MaterialKind,
            MaterialGuidStr = MaterialGuidStr,
            RecipeGuidStr = RecipeGuidStr,
            X = X,
            Y = Y,
        };
    }
#pragma warning restore CS0618
}
