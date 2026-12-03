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

        public bool Equals(MaterialKey other) => Kind == other.Kind && Guid == other.Guid;
        public override bool Equals(object obj) => obj is MaterialKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine((int)Kind, Guid);
        public override string ToString() => ToNodeKey();
    }
}
