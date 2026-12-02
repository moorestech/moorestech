using System;
using System.Collections.Generic;
using Game.ProductionPlan;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;


namespace Game.SaveLoad.Json.WorldVersions
{
    internal sealed class DecodedProductionPlans : List<ProductionPlanJsonObject>
    {
        public Dictionary<int, string> Errors { get; } = new();
    }

    internal sealed class ProductionPlansSaveJsonConverter : JsonConverter<List<ProductionPlanJsonObject>>
    {
        public override bool CanWrite => false;

        public override List<ProductionPlanJsonObject> ReadJson(JsonReader reader, Type objectType, List<ProductionPlanJsonObject> existingValue, bool hasExistingValue, JsonSerializer serializer)
        {
            // ワールドの必須節として配列を要求する。null は復元前の必須項目検査に渡す
            // Require an array for this world section; let the pre-restore check report null
            if (reader.TokenType == JsonToken.Null) return null;
            var entries = JArray.Load(reader);
            var plans = new DecodedProductionPlans();
            foreach (var entry in entries)
            {
                // 外部入力のセーブJSONを計画単位で型変換し、壊れた要素を復元対象から隔離する
                // Deserialize external save JSON one plan at a time and exclude broken entries from restoration
                try
                {
                    if (entry is not JObject obj || obj["name"]?.Type != JTokenType.String)
                    {
                        plans.Errors.Add(plans.Count, "Required property 'name' must be a string");
                        plans.Add(null);
                        continue;
                    }
                    plans.Add(entry.ToObject<ProductionPlanJsonObject>(serializer));
                }
                catch (JsonException error)
                {
                    plans.Errors.Add(plans.Count, error.Message);
                    plans.Add(null);
                }
            }
            return plans;
        }

        public override void WriteJson(JsonWriter writer, List<ProductionPlanJsonObject> value, JsonSerializer serializer)
        {
            throw new NotSupportedException("Production plans use default JSON serialization.");
        }
    }
}
