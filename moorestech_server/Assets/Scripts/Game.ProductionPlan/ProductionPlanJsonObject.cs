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
        [JsonProperty("processes", Required = Required.Always)] public List<ProductionPlanStandardProcessJsonObject> StandardProcesses;
        [JsonProperty("nodePositions", Required = Required.Always)] public List<ProductionPlanStandardNodePositionJsonObject> StandardNodePositions;

        [JsonProperty("regenerationProcesses", Required = Required.Always)] public List<ProductionPlanRegenerationProcessJsonObject> RegenerationProcesses;
        [JsonProperty("regenerationNodePositions", Required = Required.Always)] public List<ProductionPlanRegenerationNodePositionJsonObject> RegenerationNodePositions;

        // 検証済みの計画でだけ読む（検証は Guid の形を確かめる）
        // Read only on validated plans (validation checks the Guid shape)
        [JsonIgnore] public Guid PlanGuid => Guid.Parse(PlanGuidStr);

        internal ProductionPlanJsonObject Copy()
        {
            // 保存形の文字列表記も含めて保持し、可変の各行だけを複製する
            // Preserve the exact saved strings and detach every mutable row
            var copy = (ProductionPlanJsonObject)MemberwiseClone();
            copy.Targets = Targets.ConvertAll(target => target.Copy());
            copy.Belt = Belt.Copy();
            copy.StandardProcesses = StandardProcesses.ConvertAll(process => process.Copy());
            copy.StandardNodePositions = StandardNodePositions.ConvertAll(node => node.Copy());
            copy.RegenerationProcesses = RegenerationProcesses.ConvertAll(process => process.Copy());
            copy.RegenerationNodePositions = RegenerationNodePositions.ConvertAll(node => node.Copy());
            return copy;
        }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanJsonObject()
        {
        }

        public ProductionPlanJsonObject(Guid planGuid, string name, List<ProductionPlanTargetJsonObject> targets, ProductionPlanBeltJsonObject belt,
            List<ProductionPlanStandardProcessJsonObject> standardProcesses, List<ProductionPlanStandardNodePositionJsonObject> standardNodePositions,
            List<ProductionPlanRegenerationProcessJsonObject> regenerationProcesses, List<ProductionPlanRegenerationNodePositionJsonObject> regenerationNodePositions)
        {
            PlanGuidStr = planGuid.ToString();
            Name = name;
            Targets = targets;
            Belt = belt;
            StandardProcesses = standardProcesses;
            StandardNodePositions = standardNodePositions;
            RegenerationProcesses = regenerationProcesses;
            RegenerationNodePositions = regenerationNodePositions;
        }
    }
}
