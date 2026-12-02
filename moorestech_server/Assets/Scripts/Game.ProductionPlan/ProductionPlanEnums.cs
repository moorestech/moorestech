using System;
using Newtonsoft.Json;

namespace Game.ProductionPlan
{
    // セーブと通信で数値として持つ。並びを変えない（数値がセーブに残る）
    // Stored as numbers in saves and packets; never reorder (the numbers persist in saves)
    [JsonConverter(typeof(PlanEnumJsonConverter<PlanMaterialKindJson>))]
    public enum PlanMaterialKindJson { Item = 0, Fluid = 1 }

    [JsonConverter(typeof(PlanEnumJsonConverter<PlanMachineModeJson>))]
    public enum PlanMachineModeJson { Auto = 0, Recipe = 1, Source = 2 }

    [JsonConverter(typeof(PlanEnumJsonConverter<PlanBeltModeJson>))]
    public enum PlanBeltModeJson { Auto = 0, Fixed = 1 }

    [JsonConverter(typeof(PlanEnumJsonConverter<PlanEndpointJson>))]
    public enum PlanEndpointJson { Produce = 0, Supply = 1 }

    internal sealed class PlanEnumJsonConverter<T> : JsonConverter<T> where T : struct, Enum
    {
        public override bool CanWrite => false;

        public override T ReadJson(JsonReader reader, Type objectType, T existingValue, bool hasExistingValue, JsonSerializer serializer)
        {
            // セーブの整数を縮小する前に検証し、不正値の桁あふれを計画単位の復元エラーにする
            // Validate before narrowing a saved integer so an overflow becomes a per-plan restore error
            if ((reader.TokenType == JsonToken.Integer || reader.TokenType == JsonToken.String)
                && Enum.TryParse<T>(reader.Value.ToString(), true, out var value) && Enum.IsDefined(typeof(T), value))
                return value;
            throw new JsonSerializationException($"Invalid {typeof(T).Name} at {reader.Path}: {reader.Value}");
        }

        public override void WriteJson(JsonWriter writer, T value, JsonSerializer serializer)
        {
            throw new NotSupportedException("Plan enums use default JSON serialization.");
        }
    }
}
