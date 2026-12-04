using System;
using System.Collections.Generic;
using System.Linq;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.Gear;
using Game.Block.Blocks.Machine;
using Game.Block.Blocks.Machine.Inventory;
using Game.Block.Component;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using Mooresmaster.Model.BlocksModule;
using Mooresmaster.Model.GearConnectOptionModule;
using Mooresmaster.Model.GearModule;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.Util;
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 歯車の挙動を固定する場面。各場面はサーバーを作り直し、tickごとに歯車の値を記録して返す
    // Scenarios pinning gear behaviour; each rebuilds the server and returns the per-tick record of gear values
    public static class GearCharacterizationScenarios
    {
        public static IReadOnlyList<string> GeneratorStartStop()
        {
            var (machine, generator, baseRpm, fullTorque) = GearCharacterizationWorlds.CreateMachineWithGenerator();
            var generatorComponent = generator.GetComponent<SimpleGearGeneratorComponent>();
            generatorComponent.SetGenerateRpm(baseRpm);
            generatorComponent.SetGenerateTorque(fullTorque * 2f);
            var trace = new GearCharacterizationTrace();

            // 起動中3tick → 停止2tick → 再起動2tick
            // Three running ticks, two stopped ticks, two restarted ticks
            Run(3, "run");
            generatorComponent.SetGenerateRpm(0f);
            Run(2, "stop");
            generatorComponent.SetGenerateRpm(baseRpm);
            Run(2, "restart");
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

            #endregion
        }

        public static IReadOnlyList<string> ConsumerDemandChange()
        {
            var (machine, generator, baseRpm, fullTorque) = GearCharacterizationWorlds.CreateMachineWithGenerator();
            var param = (GearMachineBlockParam)machine.BlockMasterElement.BlockParam;
            var idleTorque = fullTorque * param.GearConsumption.IdlePowerRate;
            var generatorComponent = generator.GetComponent<SimpleGearGeneratorComponent>();
            generatorComponent.SetGenerateRpm(baseRpm);
            generatorComponent.SetGenerateTorque((fullTorque + idleTorque) / 2f);
            var trace = new GearCharacterizationTrace();

            // 待機2tick → 加工開始 → 需要が供給を超えて止まるまでの4tick
            // Two idle ticks, then processing starts and four ticks follow while demand exceeds supply
            Run(2, "idle");
            InsertRecipeInputs();
            machine.GetComponent<VanillaMachineProcessorComponent>().Update();
            Run(4, "processing");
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

        public static IReadOnlyList<string> RebuildOnRemoveAndAdd()
        {
            var (generator, bigGear, smallGear) = GearCharacterizationWorlds.CreateGeneratorShaftGears(out _);
            var trace = new GearCharacterizationTrace();
            var world = ServerContext.WorldBlockDatastore;

            // 繋がった状態2tick → シャフト撤去で発電機から切れた2tick → 置き直して2tick
            // Two connected ticks, two ticks cut off from the generator after removing the shaft, two ticks after re-placing it
            Run(2, "connected");
            world.RemoveBlock(new Vector3Int(0, 0, 1), BlockRemoveReason.ManualRemove);
            Run(2, "removed");
            world.TryAddBlock(ForUnitTestModBlockId.Shaft, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            Run(2, "readded");
            return trace.Lines;

            #region Internal

            void Run(int ticks, string phase)
            {
                for (var i = 0; i < ticks; i++)
                {
                    GameUpdater.UpdateOneTick();
                    trace.Record($"{phase}{i}.generator", generator);
                    trace.Record($"{phase}{i}.bigGear", bigGear);
                    trace.Record($"{phase}{i}.smallGear", smallGear);
                }
            }

            #endregion
        }

        public static IReadOnlyList<string> LockedByRatioConflict()
        {
            var (generator, bigGear, smallGear) = GearCharacterizationWorlds.CreateGeneratorShaftGears(out var shaft);
            var trace = new GearCharacterizationTrace();
            GameUpdater.UpdateOneTick();
            trace.Record("free.smallGear", smallGear);

            // シャフト(原点と同じ回転数)と小歯車(2倍の回転数)を直結し、回転数の合わない輪を作る
            // Join the shaft (origin rpm) directly with the small gear (double rpm), closing a cycle whose rpm cannot agree
            GearCharacterizationWorlds.ForceConnectGear(shaft, smallGear);
            ServerContext.GetService<IGearNetworkDatastore>().MarkTopologyDirty();
            for (var i = 0; i < 2; i++)
            {
                GameUpdater.UpdateOneTick();
                trace.Record($"locked{i}.generator", generator);
                trace.Record($"locked{i}.bigGear", bigGear);
                trace.Record($"locked{i}.smallGear", smallGear);
            }
            return trace.Lines;
        }
    }
}
