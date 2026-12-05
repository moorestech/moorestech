using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Game.ProductionPlan
{
    public class ProductionPlanTargetJsonObject
    {
        [JsonProperty("itemGuid", Required = Required.Always)] public string ItemGuidStr;
        [JsonProperty("perMinute", Required = Required.Always)] public double PerMinute;

        internal ProductionPlanTargetJsonObject Copy() => (ProductionPlanTargetJsonObject)MemberwiseClone();

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanTargetJsonObject()
        {
        }

        public ProductionPlanTargetJsonObject(Guid itemGuid, double perMinute)
        {
            ItemGuidStr = itemGuid.ToString();
            PerMinute = perMinute;
        }
    }

    public class ProductionPlanBeltJsonObject
    {
        [JsonProperty("mode", Required = Required.Always)] public PlanBeltModeJson Mode;
        // 自動のときは null
        // Null when the mode is auto
        [JsonProperty("blockGuid")] public string BlockGuidStr;

        internal ProductionPlanBeltJsonObject Copy() => (ProductionPlanBeltJsonObject)MemberwiseClone();

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanBeltJsonObject()
        {
        }

        private ProductionPlanBeltJsonObject(PlanBeltModeJson mode, string blockGuidStr)
        {
            Mode = mode;
            BlockGuidStr = blockGuidStr;
        }

        public static ProductionPlanBeltJsonObject Auto() => new(PlanBeltModeJson.Auto, null);
        public static ProductionPlanBeltJsonObject Fixed(Guid blockGuid) => new(PlanBeltModeJson.Fixed, blockGuid.ToString());
    }

    public class ProductionPlanStandardProcessJsonObject
    {
        [JsonProperty("materialKind", Required = Required.Always)] public PlanMaterialKindJson MaterialKind;
        [JsonProperty("materialGuid", Required = Required.Always)] public string MaterialGuidStr;
        [JsonProperty("machineMode", Required = Required.Always)] public PlanMachineModeJson MachineMode;
        // 自動のときは null、レシピ選択はレシピ Guid、取り方選択はブロック Guid
        // Null for auto, the recipe Guid for a recipe pick, the block Guid for a source pick
        [JsonProperty("choiceGuid")] public string ChoiceGuidStr;
        [JsonProperty("moduleItemGuids", Required = Required.Always)] public List<string> ModuleItemGuidStrs;
        [JsonProperty("endpoint", Required = Required.Always)] public PlanEndpointJson Endpoint;

        internal ProductionPlanStandardProcessJsonObject Copy()
        {
            var copy = (ProductionPlanStandardProcessJsonObject)MemberwiseClone();
            copy.ModuleItemGuidStrs = new List<string>(ModuleItemGuidStrs);
            return copy;
        }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanStandardProcessJsonObject()
        {
        }

        public ProductionPlanStandardProcessJsonObject(PlanMaterialKindJson materialKind, Guid materialGuid, PlanMachineModeJson machineMode, string choiceGuidStr, List<string> moduleItemGuidStrs, PlanEndpointJson endpoint)
        {
            MaterialKind = materialKind;
            MaterialGuidStr = materialGuid.ToString();
            MachineMode = machineMode;
            ChoiceGuidStr = choiceGuidStr;
            ModuleItemGuidStrs = moduleItemGuidStrs;
            Endpoint = endpoint;
        }
    }

    public class ProductionPlanStandardNodePositionJsonObject
    {
        [JsonProperty("materialKind", Required = Required.Always)] public PlanMaterialKindJson MaterialKind;
        [JsonProperty("materialGuid", Required = Required.Always)] public string MaterialGuidStr;
        [JsonProperty("x", Required = Required.Always)] public float X;
        [JsonProperty("y", Required = Required.Always)] public float Y;

        internal ProductionPlanStandardNodePositionJsonObject Copy() => (ProductionPlanStandardNodePositionJsonObject)MemberwiseClone();

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanStandardNodePositionJsonObject()
        {
        }

        public ProductionPlanStandardNodePositionJsonObject(PlanMaterialKindJson materialKind, Guid materialGuid, float x, float y)
        {
            MaterialKind = materialKind;
            MaterialGuidStr = materialGuid.ToString();
            X = x;
            Y = y;
        }
    }
}
