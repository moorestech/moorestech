using System;
using System.Collections.Generic;
using System.Linq;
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
            // 保存木から読む場合は、生JSON読取時の重複名注釈を保持する
            // Keep raw-reader duplicate-name annotations when decoding from the save tree
            var entries = (reader as JTokenReader)?.CurrentToken as JArray;
            if (entries == null) entries = JArray.Load(reader);
            else reader.Skip();
            var plans = new DecodedProductionPlans();
            foreach (var entry in entries)
            {
                // 外部入力のセーブJSONを計画単位で型変換し、壊れた要素を復元対象から隔離する
                // Deserialize external save JSON one plan at a time and exclude broken entries from restoration
                try
                {
                    // DTO と同じ照合規則で名前欄を特定し、変換時の上書きを防ぐ
                    // Match the DTO's name field before conversion so an alias cannot overwrite it
                    var names = (entry as JObject)?.Properties()
                        .Where(property => string.Equals(property.Name, "name", StringComparison.OrdinalIgnoreCase)).ToArray();
                    if (entry.Annotation<SaveJsonObjectReader.DuplicatePlanName>() != null || names == null || names.Length != 1 || names[0].Value.Type != JTokenType.String)
                    {
                        var reason = entry.Annotation<SaveJsonObjectReader.DuplicatePlanName>() != null
                            ? "Required property 'name' occurs more than once"
                            : names != null && 1 < names.Length
                            ? $"Required property 'name' occurs more than once ({string.Join(", ", names.Select(property => property.Path))})"
                            : "Required property 'name' must be a string";
                        plans.Errors.Add(plans.Count, reason);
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
