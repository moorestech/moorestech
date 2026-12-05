using System;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// 計画の工程の識別子。通常工程は素材ごとに1つ、再生工程は素材と再生レシピの組で1つ。役割は派生型で分け、再生レシピは再生側だけが持つ
    /// Identity of a plan process: one standard process per material, one regeneration process per material and recycling recipe; the role is the subtype and only regeneration carries a recipe
    /// </summary>
    public abstract class ProcessKey : IEquatable<ProcessKey>
    {
        public MaterialKey Material { get; }

        private protected ProcessKey(MaterialKey material)
        {
            Material = material;
        }

        public static StandardProcessKey Standard(MaterialKey material) => new(material);
        public static RegenerationProcessKey Regeneration(MaterialKey material, Guid recipeGuid) => new(material, recipeGuid);

        public abstract string ToNodeKey();
        public abstract bool Equals(ProcessKey other);
        public override bool Equals(object obj) => obj is ProcessKey other && Equals(other);
        public abstract override int GetHashCode();
        public override string ToString() => ToNodeKey();
    }

    public sealed class StandardProcessKey : ProcessKey
    {
        internal StandardProcessKey(MaterialKey material) : base(material)
        {
        }

        // 通常工程は素材のキーのまま（既存の testid と録画に一致させる）
        // Standard processes keep the material key (matching existing testids and recordings)
        public override string ToNodeKey() => Material.ToNodeKey();
        public override bool Equals(ProcessKey other) => other is StandardProcessKey && Material.Equals(other.Material);
        public override int GetHashCode() => HashCode.Combine(0, Material);
    }

    public sealed class RegenerationProcessKey : ProcessKey
    {
        // 再生レシピの BaseRecipeGuid（レシピのレベル違いが替わっても同じ設定・位置に当たる）
        // The recycling recipe's BaseRecipeGuid (the same settings and position apply across level variants)
        internal Guid RecipeGuid { get; }

        internal RegenerationProcessKey(MaterialKey material, Guid recipeGuid) : base(material)
        {
            RecipeGuid = recipeGuid;
        }

        public override string ToNodeKey() => $"{Material.ToNodeKey()}/regeneration:{RecipeGuid:N}";
        public override bool Equals(ProcessKey other) => other is RegenerationProcessKey regeneration && Material.Equals(regeneration.Material) && RecipeGuid == regeneration.RecipeGuid;
        public override int GetHashCode() => HashCode.Combine(1, Material, RecipeGuid);
    }
}
