using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Game.ProductionPlan
{
    /// <summary>
    /// 再生工程の設定。機械と作り方は再生レシピで決まるので、素材・再生レシピ・モジュールだけを持つ
    /// Settings of a regeneration process; the recycling recipe fixes machine and route, so it holds only material, recipe and modules
    /// </summary>
    public class ProductionPlanRegenerationProcessJsonObject
    {
        [JsonProperty("materialKind", Required = Required.Always)] public PlanMaterialKindJson MaterialKind;
        [JsonProperty("materialGuid", Required = Required.Always)] public string MaterialGuidStr;
        [JsonProperty("recipeGuid", Required = Required.Always)] public string RecipeGuidStr;
        [JsonProperty("moduleItemGuids", Required = Required.Always)] public List<string> ModuleItemGuidStrs;

        internal ProductionPlanRegenerationProcessJsonObject Copy()
        {
            var copy = (ProductionPlanRegenerationProcessJsonObject)MemberwiseClone();
            copy.ModuleItemGuidStrs = new List<string>(ModuleItemGuidStrs);
            return copy;
        }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanRegenerationProcessJsonObject()
        {
        }

        public ProductionPlanRegenerationProcessJsonObject(PlanMaterialKindJson materialKind, Guid materialGuid, Guid recipeGuid, List<string> moduleItemGuidStrs)
        {
            MaterialKind = materialKind;
            MaterialGuidStr = materialGuid.ToString();
            RecipeGuidStr = recipeGuid.ToString();
            ModuleItemGuidStrs = moduleItemGuidStrs;
        }
    }

    /// <summary>
    /// 再生工程の箱の位置（素材と再生レシピの組ごとに1つ）
    /// Box position of a regeneration process (one per material and recycling recipe)
    /// </summary>
    public class ProductionPlanRegenerationNodePositionJsonObject
    {
        [JsonProperty("materialKind", Required = Required.Always)] public PlanMaterialKindJson MaterialKind;
        [JsonProperty("materialGuid", Required = Required.Always)] public string MaterialGuidStr;
        [JsonProperty("recipeGuid", Required = Required.Always)] public string RecipeGuidStr;
        [JsonProperty("x", Required = Required.Always)] public float X;
        [JsonProperty("y", Required = Required.Always)] public float Y;

        internal ProductionPlanRegenerationNodePositionJsonObject Copy() => (ProductionPlanRegenerationNodePositionJsonObject)MemberwiseClone();

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanRegenerationNodePositionJsonObject()
        {
        }

        public ProductionPlanRegenerationNodePositionJsonObject(PlanMaterialKindJson materialKind, Guid materialGuid, Guid recipeGuid, float x, float y)
        {
            MaterialKind = materialKind;
            MaterialGuidStr = materialGuid.ToString();
            RecipeGuidStr = recipeGuid.ToString();
            X = x;
            Y = y;
        }
    }
}
