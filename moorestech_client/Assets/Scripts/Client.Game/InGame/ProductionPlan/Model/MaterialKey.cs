using System;

namespace Client.Game.InGame.ProductionPlan.Model
{
    public enum MaterialKind
    {
        Item,
        Fluid,
    }

    /// <summary>
    /// 計画の素材（アイテムか液体）。工程とグラフの箱はこれ1つにつき1つ
    /// A plan material (item or fluid); one process and one graph box per key
    /// </summary>
    public readonly struct MaterialKey : IEquatable<MaterialKey>
    {
        public MaterialKind Kind { get; }
        public Guid Guid { get; }

        private MaterialKey(MaterialKind kind, Guid guid)
        {
            Kind = kind;
            Guid = guid;
        }

        public static MaterialKey Item(Guid guid) => new(MaterialKind.Item, guid);
        public static MaterialKey Fluid(Guid guid) => new(MaterialKind.Fluid, guid);

        // グラフのノードキー（"Item:<guid>"）。押下の戻りを素材へ戻すため往復できる形にする
        // Graph node key ("Item:<guid>"); round-trippable so taps map back to the material
        public string ToNodeKey() => $"{Kind}:{Guid}";

        public static bool TryParseNodeKey(string key, out MaterialKey material)
        {
            material = default;
            // 外から届いたキーは、ノードに使う2種類の接頭辞だけを受け付ける
            // Accept only the two prefixes used by graph nodes
            var parts = key?.Split(':');
            if (parts == null || parts.Length != 2 || !Guid.TryParse(parts[1], out var guid)) return false; // silent-ok: 不正なキーを結果で表す / 呼び出し側が false を扱う
            if (parts[0] != nameof(MaterialKind.Item) && parts[0] != nameof(MaterialKind.Fluid)) return false; // silent-ok: 未知の素材種別を結果で表す / 呼び出し側が false を扱う
            var kind = parts[0] == nameof(MaterialKind.Item) ? MaterialKind.Item : MaterialKind.Fluid;
            material = new MaterialKey(kind, guid);
            return true;
        }

        public bool Equals(MaterialKey other) => Kind == other.Kind && Guid == other.Guid;
        public override bool Equals(object obj) => obj is MaterialKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine((int)Kind, Guid);
        public override string ToString() => ToNodeKey();
    }
}
