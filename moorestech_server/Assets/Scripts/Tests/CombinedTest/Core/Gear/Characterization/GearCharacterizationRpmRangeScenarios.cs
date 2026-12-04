using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.Gear;
using Game.Block.Blocks.Machine;
using Game.Block.Blocks.Machine.Inventory;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using Mooresmaster.Model.BlocksModule;
using Mooresmaster.Model.GearConsumptionModule;
using Tests.Module.TestMod;
using Tests.Util;

namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 要求トルクの累乗が効く回転数の範囲(基準未満・基準超・下限未満)と、過負荷からの復帰を固定する場面
    // Scenarios pinning the rpm range where the required-torque power matters (below base, above base, under the minimum) and the recovery from overload
    public static class GearCharacterizationRpmRangeScenarios
    {
        // 発電機の回転数を基準の 0.25・0.5・1.5・2.5 倍へ段階的に変え、各段2tickずつ記録する
        // Steps the generator rpm through 0.25, 0.5, 1.5 and 2.5 times the base and records two ticks at each step
        public static IReadOnlyList<string> GeneratorRpmSweep()
        {
            var (machine, generator, baseRpm, fullTorque) = GearCharacterizationWorlds.CreateMachineWithGenerator();
            var generatorComponent = generator.GetComponent<SimpleGearGeneratorComponent>();
            generatorComponent.SetGenerateTorque(fullTorque * 2f);
            var trace = new GearCharacterizationTrace();

            foreach (var ratio in new[] { 0.25f, 0.5f, 1.5f, 2.5f })
            {
                generatorComponent.SetGenerateRpm(baseRpm * ratio);
                for (var i = 0; i < 2; i++)
                {
                    GameUpdater.UpdateOneTick();
                    var label = $"x{ratio.ToString(CultureInfo.InvariantCulture)}_{i}";
                    trace.Record($"{label}.machine", machine);
                    trace.Record($"{label}.generator", generator);
                }
            }
            return trace.Lines;
        }

        // 加工中の過負荷で止めた後、発電機のトルクを上げて動き出すまでを記録する
        // Records the overload stop during processing, then the restart after raising the generator torque
        public static IReadOnlyList<string> OverloadRecovery()
        {
            var (machine, generator, baseRpm, fullTorque) = GearCharacterizationWorlds.CreateMachineWithGenerator();
            var param = (GearMachineBlockParam)machine.BlockMasterElement.BlockParam;
            var idleTorque = fullTorque * param.GearConsumption.IdlePowerRate;
            var generatorComponent = generator.GetComponent<SimpleGearGeneratorComponent>();
            generatorComponent.SetGenerateRpm(baseRpm);
            generatorComponent.SetGenerateTorque((fullTorque + idleTorque) / 2f);
            var trace = new GearCharacterizationTrace();

            InsertRecipeInputs();
            machine.GetComponent<VanillaMachineProcessorComponent>().Update();
            Run(2, "overloaded");
            generatorComponent.SetGenerateTorque(fullTorque * 2f);
            Run(2, "recovered");
            return trace.Lines;

            #region Internal

            void Run(int ticks, string phase)
            {
                for (var i = 0; i < ticks; i++)
                {
                    GameUpdater.UpdateOneTick();
                    trace.Record($"{phase}{i}.machine", machine);
                    trace.Record($"{phase}{i}.generator", generator);
                }
            }

            void InsertRecipeInputs()
            {
                var machineGuid = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.GearMachine).BlockGuid;
                var recipe = MasterHolder.MachineRecipesMaster.MachineRecipes.Data.First(r => r.BlockGuid == machineGuid);
                MachineRecipeSelectTestUtil.SelectRecipe(machine, recipe);
                var inventory = machine.GetComponent<VanillaMachineBlockInventoryComponent>();
                foreach (var inputItem in recipe.InputItems) inventory.InsertItem(ServerContext.ItemStackFactory.Create(inputItem.ItemGuid, inputItem.Count));
            }

            #endregion
        }

        // 要求トルクの式そのものを、下限(2rpm)を持つ係数で回転数ごとに記録する。マスタには下限が0の消費しか無いので式を直接呼ぶ
        // Records the required-torque formula itself per rpm with coefficients that have a minimum (2 rpm); the test master only has zero minimums, so the formula is called directly
        // 形式: label|requiredTorque|operatingRate(現在トルクは要求の半分・要求倍率1)
        // Format: label|requiredTorque|operatingRate (current torque is half the requirement, request rate 1)
        public static IReadOnlyList<string> RequiredTorqueFormula()
        {
            var consumptions = new (string name, GearConsumption consumption)[]
            {
                ("standard", new GearConsumption(10f, 2f, 0.1f, 0.2f, 2f, 1.585f)),
                ("fractional", new GearConsumption(10f, 2f, 3f, 0.2f, 1.3f, 2.7f)),
            };
            var rpms = new[] { 0f, 1f, 1.999f, 2f, 2.5f, 5f, 7.5f, 9.99f, 10f, 10.01f, 12.5f, 15f, 25f, 40f, 100f };
            var lines = new List<string>();
            foreach (var (name, consumption) in consumptions)
            foreach (var rpm in rpms)
            {
                var required = GearConsumptionCalculator.CalcRequiredTorque(consumption, new RPM(rpm)).AsPrimitive();
                var operatingRate = GearConsumptionCalculator.CalcOperatingRate(consumption, new RPM(rpm), new Torque(required * 0.5f), 1f);
                lines.Add(string.Join("|", $"{name}@{rpm.ToString("R", CultureInfo.InvariantCulture)}", required.ToString("R", CultureInfo.InvariantCulture), operatingRate.ToString("R", CultureInfo.InvariantCulture)));
            }
            return lines;
        }
    }
}
