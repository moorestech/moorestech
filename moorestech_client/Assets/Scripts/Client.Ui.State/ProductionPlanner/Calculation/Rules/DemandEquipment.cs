using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    internal static class DemandEquipment
    {
        internal static double NetDemand(MaterialKey material, double demand, IReadOnlyDictionary<MaterialKey, double> credits,
            IReadOnlyDictionary<MaterialKey, double> ownCredits, IReadOnlyDictionary<MaterialKey, double> ownDemand)
            => demand - Value(ownDemand, material) - (Value(credits, material) - Value(ownCredits, material));

        internal static Dictionary<MaterialKey, double> CountsForBalance(ProcessTable table, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> rates,
            IReadOnlyDictionary<MaterialKey, double> recipeCounts)
        {
            var equipment = new Dictionary<MaterialKey, double>();
            foreach (var (material, runs) in rates)
            {
                var process = table.Get(material);
                equipment[material] = process switch
                {
                    RecipeProcess => recipeCounts[material],
                    SourceProcess source => runs.EquipmentCountForCapacity(source.Source.CapacityNumerator, source.Source.CapacityDivisor),
                    _ => 0d,
                };
            }
            return equipment;
        }

        internal static (Dictionary<MaterialKey, MaterialRunRatio> Rates, Dictionary<MaterialKey, MaterialRunRatio> Demand, Dictionary<MaterialKey, double> Credits, Dictionary<MaterialKey, MaterialRunRatio> ExactCredits) BalanceFlows(
            IReadOnlyDictionary<MaterialKey, MaterialRunRatio> seedDemand, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> seedCredit, ProcessTable table, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> exactRates)
        {
            // 群をまたぐ変換比を保持したまま総需要と副産物を集計（起点の目標・再生は RegenerationFlows の 1 か所）
            // Preserve conversion ratios across components while summing gross demand and by-products (targets and regeneration seeded in RegenerationFlows)
            var demands = new Dictionary<MaterialKey, MaterialRunRatio>(seedDemand);
            var credits = new Dictionary<MaterialKey, MaterialRunRatio>(seedCredit);
            foreach (var (material, rate) in exactRates)
            {
                var recipe = (RecipeProcess)table.Get(material);
                var modifiers = table.ModifiersOf(material);
                foreach (var input in recipe.Recipe.Inputs) Add(demands, input.Material, rate * MaterialRunRatio.FromDouble(input.Amount));
                foreach (var output in recipe.Recipe.Outputs)
                {
                    if (output.Material.Equals(material)) continue;
                    Add(credits, output.Material, rate * MaterialRunRatio.FromDouble(output.Amount) * MaterialRunRatio.FromDouble(modifiers.YieldOf(output.Material)));
                }
            }

            var rates = exactRates.ToDictionary(pair => pair.Key, pair => pair.Value);
            foreach (var (material, demand) in demands)
            {
                if (table.Get(material) is RecipeProcess) continue;
                var remainder = demand - (credits.TryGetValue(material, out var credit) ? credit : default);
                if (remainder.Sign > 0) rates.Add(material, remainder);
            }
            return (rates, demands, credits.ToDictionary(pair => pair.Key, pair => pair.Value.Runs), credits);

            #region Internal

            static void Add(Dictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material, MaterialRunRatio addition)
                => amounts[material] = (amounts.TryGetValue(material, out var current) ? current : default) + addition;

            #endregion
        }

        internal static bool CanDisplay(ProcessTable table, IReadOnlyDictionary<MaterialKey, double> rates,
            IReadOnlyDictionary<MaterialKey, double> equipment, IReadOnlyDictionary<MaterialKey, double> credits)
        {
            // 流量と同じく、設備・電力が有限の反復だけを採用する
            // Keep only iterations with finite counts and drive, in addition to finite flows.
            double machines = 0, watts = 0, torque = 0, gearPower = 0;
            foreach (var (material, runs) in rates)
            {
                var process = table.Get(material);
                if (!ProcessMachineMath.TryGetMachine(process, out var machine)) continue;
                var modifiers = table.ModifiersOf(material);
                var produced = process is RecipeProcess recipe ? ProcessMachineMath.MultiplyFlow(runs, recipe.Recipe.OutputPerCraft(material) * modifiers.YieldOf(material)) : runs;
                if (!double.IsFinite(produced + Value(credits, material))) return false;
                var count = ProcessMachineMath.Ceiling(equipment[material]);
                var drive = machine.Power.ForMachines(count, modifiers.PowerMultiplier);
                machines += count;
                watts += drive.ElectricWatts;
                torque += drive.GearTorque;
                gearPower += drive.GearTorque * drive.GearRpm;
            }
            return double.IsFinite(machines) && double.IsFinite(watts) && double.IsFinite(torque) && double.IsFinite(gearPower);
        }

        private static double Value(IReadOnlyDictionary<MaterialKey, double> map, MaterialKey material) => map.TryGetValue(material, out var value) ? value : 0d;
    }
}
