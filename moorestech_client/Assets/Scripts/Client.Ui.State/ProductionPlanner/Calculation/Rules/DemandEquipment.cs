using System;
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

        internal static Dictionary<MaterialKey, double> CountsForBalance(ProcessTable table, IReadOnlyDictionary<MaterialKey, double> rates,
            IReadOnlyDictionary<MaterialKey, double> demand, IReadOnlyDictionary<MaterialKey, double> credits,
            IReadOnlyDictionary<MaterialKey, double> ownCredits, IReadOnlyDictionary<MaterialKey, double> ownDemand)
        {
            var equipment = rates.ToDictionary(entry => entry.Key,
                entry => ProcessMachineMath.MachineCount(table.Get(entry.Key), entry.Value, table.ModifiersOf(entry.Key)));
            var owners = rates.Keys.Where(material => table.Get(material) is RecipeProcess)
                .ToDictionary(material => ((RecipeProcess)table.Get(material)).Recipe);
            foreach (var (material, quantity) in demand)
            {
                if (table.Get(material) is not RecipeProcess recipe || !owners.TryGetValue(recipe.Recipe, out var owner)) continue;
                var needed = NetDemand(material, quantity, credits, ownCredits, ownDemand);
                if (needed <= 0d) continue;
                // 同時解の稼働台数に加え、共有する各素材の正味需要も比較する
                // Keep the solved run capacity and also check each shared material's net demand.
                var count = ProcessMachineMath.CountForDemand(recipe, needed, table.ModifiersOf(owner));
                equipment[owner] = Math.Max(equipment[owner], count);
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
