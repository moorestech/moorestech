using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    internal static class DemandEquipment
    {
        internal static double NetDemand(MaterialKey material, double demand, IReadOnlyDictionary<MaterialKey, double> credits,
            IReadOnlyDictionary<MaterialKey, double> ownCredits, IReadOnlyDictionary<MaterialKey, double> ownDemand)
            => demand - Value(ownDemand, material) - (Value(credits, material) - Value(ownCredits, material));

        internal static Dictionary<MaterialKey, double> CountsForBalance(ProcessTable table, IReadOnlyDictionary<MaterialKey, double> rates,
            IReadOnlyDictionary<MaterialKey, double> recipeCounts)
        {
            var equipment = new Dictionary<MaterialKey, double>();
            foreach (var (material, runs) in rates)
            {
                var process = table.Get(material);
                equipment[material] = process is RecipeProcess ? recipeCounts[material]
                    : ProcessMachineMath.MachineCount(process, runs, table.ModifiersOf(material));
            }
            return equipment;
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
