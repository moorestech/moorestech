using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Json
{
    /// <summary>セーブJSONの文字列を木へ読む唯一の入口。日付らしい文字列を日付型へ化けさせない</summary>
    /// <summary>The single entry that reads save JSON text into a tree without turning date-like strings into dates</summary>
    public static class SaveJsonObjectReader
    {
        // 既定のDateParseHandlingは日付らしい文字列をDateTimeへ変え、書き戻すと綴りが変わる
        // The default DateParseHandling turns date-like strings into DateTime, and writing them back changes their spelling
        public static JObject Read(string saveJsonText)
        {
            using var textReader = new StringReader(saveJsonText);
            using var jsonReader = new SaveJsonTextReader(textReader) { DateParseHandling = DateParseHandling.None };
            var save = JObject.Load(jsonReader);

            // 先頭の値の後ろにコメント以外が残るテキストはセーブとして完結していない（JObject.Parseと同じ判定）
            // Text with anything but comments left after the first value is not a complete save, matching JObject.Parse
            while (jsonReader.Read())
            {
                if (jsonReader.TokenType != JsonToken.Comment) throw new JsonReaderException($"セーブJSONの末尾に余分な内容があります。 path={jsonReader.Path}");
            }

            jsonReader.MarkInvalidPlans(save);
            return save;
        }
        internal sealed class DuplicatePlanName
        {
        }

        private sealed class SaveJsonTextReader : JsonTextReader
        {
            private static readonly Regex PlanNamePath = new(@"^productionPlans\[(\d+)\]\.name$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            private readonly HashSet<int> _names = new();
            private readonly HashSet<int> _duplicates = new();

            internal SaveJsonTextReader(TextReader reader) : base(reader)
            {
            }

            public override bool Read()
            {
                var read = base.Read();
                // JObject が同じキーを上書きする前に、各計画の名前欄を数える
                // Count plan names before JObject can replace an identical property
                if (read && TokenType == JsonToken.StartArray && Depth == 1 && string.Equals(Path, "productionPlans", StringComparison.OrdinalIgnoreCase))
                {
                    _names.Clear();
                    _duplicates.Clear();
                }
                if (read && TokenType == JsonToken.PropertyName && Depth == 3 && string.Equals(Value as string, "name", StringComparison.OrdinalIgnoreCase))
                {
                    var match = PlanNamePath.Match(Path);
                    if (match.Success && int.TryParse(match.Groups[1].Value, out var index) && !_names.Add(index)) _duplicates.Add(index);
                }
                return read;
            }

            internal void MarkInvalidPlans(JObject save)
            {
                // 注釈はワールドのJSON形を変えず、行単位の復元拒否に理由を渡す
                // Carry each rejection to the plan decoder without changing the save shape
                if (save.GetValue("productionPlans", StringComparison.OrdinalIgnoreCase) is not JArray plans) return;
                foreach (var index in _duplicates)
                    if (index < plans.Count) plans[index].AddAnnotation(new DuplicatePlanName());
            }
        }
    }
}
