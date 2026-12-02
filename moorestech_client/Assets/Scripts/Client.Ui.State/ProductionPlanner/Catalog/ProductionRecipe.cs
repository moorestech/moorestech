using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    public readonly struct MaterialAmount
    {
        public MaterialKey Material { get; }
        public double Amount { get; }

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
        public ProductionMachine Machine { get; }
        public double Seconds { get; }
        public IReadOnlyList<MaterialAmount> Inputs { get; }
        public IReadOnlyList<MaterialAmount> Outputs { get; }

        public ProductionRecipe(Guid recipeGuid, ProductionMachine machine, double seconds, IReadOnlyList<MaterialAmount> inputs, IReadOnlyList<MaterialAmount> outputs)
        {
            RecipeGuid = recipeGuid;
            Machine = machine;
            Seconds = seconds;
            Inputs = Array.AsReadOnly(inputs.ToArray());
            Outputs = Array.AsReadOnly(outputs.ToArray());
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

        // 加工時間は実機と同じ順でティックへ丸める
        // Round processing time to ticks in the same order as the machine
        internal double ProcessingSeconds(double timeMultiplier) => Core.Update.GameUpdater.TicksToSeconds(global::Game.Block.Blocks.Machine.Module.MachineModuleEffect.ProcessingTicks(Seconds, (float)timeMultiplier));

        internal double PerMinutePerMachine(MaterialKey material) => OutputPerCraft(material) * 60d / ProcessingSeconds(1d);
    }
}
