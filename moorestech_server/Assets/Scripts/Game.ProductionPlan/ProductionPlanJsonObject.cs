using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Game.ProductionPlan
{
    /// <summary>
    /// セーブに書く計画1件。計算結果は持たず、目標と工程ごとの手動設定・箱の位置・ベルトだけを持つ
    /// One plan as saved; holds only targets, per-process manual settings, box positions and the belt, never results
    /// </summary>
    public class ProductionPlanJsonObject
    {
        [JsonProperty("planGuid", Required = Required.Always)] public string PlanGuidStr;
        [JsonProperty("name", Required = Required.Always)] public string Name;
        [JsonProperty("targets", Required = Required.Always)] public List<ProductionPlanTargetJsonObject> Targets;
        [JsonProperty("belt", Required = Required.Always)] public ProductionPlanBeltJsonObject Belt;
        [JsonProperty("processes", Required = Required.Always)] public List<ProductionPlanProcessJsonObject> Processes;
        [JsonProperty("nodePositions", Required = Required.Always)] public List<ProductionPlanNodePositionJsonObject> NodePositions;

        // 検証済みの計画でだけ読む（検証は Guid の形を確かめる）
        // Read only on validated plans (validation checks the Guid shape)
        [JsonIgnore] public Guid PlanGuid => Guid.Parse(PlanGuidStr);

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanJsonObject()
        {
        }

        public ProductionPlanJsonObject(Guid planGuid, string name, List<ProductionPlanTargetJsonObject> targets, ProductionPlanBeltJsonObject belt, List<ProductionPlanProcessJsonObject> processes, List<ProductionPlanNodePositionJsonObject> nodePositions)
        {
            PlanGuidStr = planGuid.ToString();
            Name = name;
            Targets = targets;
            Belt = belt;
            Processes = processes;
            NodePositions = nodePositions;
        }
    }
}
