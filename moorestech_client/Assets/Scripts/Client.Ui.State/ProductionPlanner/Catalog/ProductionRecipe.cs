using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Buffers.Binary;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    public readonly struct MaterialAmount
    {
        internal MaterialKey Material { get; }
        internal double Amount { get; }

        public MaterialAmount(MaterialKey material, double amount)
        {
            Material = material;
            Amount = amount;
        }
    }

    /// <summary>
    /// 解放済みの機械レシピ1件。量は1回の加工あたり（アイテムは count、液体は amount。percent はゲームが使っていないので掛けない）
    /// One unlocked machine recipe; amounts are per craft (items count, fluids amount; percent is not applied because the game ignores it)
    /// </summary>
    public sealed class ProductionRecipe
    {
        public Guid RecipeGuid { get; }
        internal Guid BaseRecipeGuid { get; }
        public ProductionMachine Machine { get; }
        public double Seconds { get; }
        internal IReadOnlyList<MaterialAmount> Inputs { get; }
        internal IReadOnlyList<MaterialAmount> Outputs { get; }

        public ProductionRecipe(Guid recipeGuid, ProductionMachine machine, double seconds, IReadOnlyList<MaterialAmount> inputs, IReadOnlyList<MaterialAmount> outputs)
            : this(recipeGuid, null, machine, seconds, inputs, outputs)
        {
        }

        internal ProductionRecipe(Guid recipeGuid, int? level, ProductionMachine machine, double seconds, IReadOnlyList<MaterialAmount> inputs, IReadOnlyList<MaterialAmount> outputs)
        {
            BaseRecipeGuid = recipeGuid;
            RecipeGuid = VariantGuid(recipeGuid, level);
            Machine = machine;
            Seconds = seconds;
            Inputs = Array.AsReadOnly(inputs.ToArray());
            Outputs = Array.AsReadOnly(outputs.ToArray());
        }

        private static Guid VariantGuid(Guid baseGuid, int? level)
        {
            // Lv1は既存IDを保ち、上位レベルはセーブ・再読込で同じIDを再生成する
            // Preserve the existing ID for level one; regenerate stable IDs for higher levels on reload
            if (!level.HasValue || level.Value == 1) return baseGuid;
            var key = new byte[20];
            baseGuid.TryWriteBytes(key);
            BinaryPrimitives.WriteInt32BigEndian(key.AsSpan(16), level.Value);
            using var sha = SHA256.Create();
            var bytes = sha.ComputeHash(key);
            bytes[7] = (byte)((bytes[7] & 0x0f) | 0x80);
            bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
            return new Guid(bytes.AsSpan(0, 16));
        }

        public double OutputPerCraft(MaterialKey material)
        {
            var total = 0d;
            foreach (var output in Outputs)
            {
                if (output.Material.Equals(material)) total += output.Amount;
            }
            return total;
        }

        public double InputPerCraft(MaterialKey material)
        {
            var total = 0d;
            foreach (var input in Inputs)
            {
                if (input.Material.Equals(material)) total += input.Amount;
            }
            return total;
        }

        // 加工時間は実機と同じ順で丸め、待機から加工を開始する1 tickを加える
        // Round processing ticks as on the machine and include its idle-to-processing tick
        internal double CapacityPerMinute(double unitsPerCraft, double timeMultiplier)
        {
            var cycleTicks = 1d + global::Game.Block.Blocks.Machine.Module.MachineModuleEffect.ProcessingTicks(Seconds, (float)timeMultiplier);
            // 素材量を加工回数へ先に丸めると定格直上が消えるため、1台の能力を素材単位で計算
            // Keep material units through capacity calculation to preserve demand just above a boundary.
            const double ticksPerMinute = 60d * Core.Update.GameUpdater.TicksPerSecond;
            var unitsPerMinute = unitsPerCraft * ticksPerMinute;
            return double.IsInfinity(unitsPerMinute) ? unitsPerCraft / cycleTicks * ticksPerMinute : unitsPerMinute / cycleTicks;
        }

        internal double PerMinutePerMachine(MaterialKey material) => CapacityPerMinute(OutputPerCraft(material), 1d);
    }
}
