using System;
using System.Collections.Generic;
using Game.Block.Blocks.Gear;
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
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 特性テストの場面が使う世界の組み立て。どれもサーバーを作り直してからブロックを置く
    // World setups used by the characterization scenarios; each rebuilds the server before placing blocks
    public static class GearCharacterizationWorlds
    {
        // 歯車機械(原点)と発電機(z+1)を置く。GearIdleDemandRecalcTest と同じ並び
        // Places a gear machine at the origin and a generator at z+1, the same layout as GearIdleDemandRecalcTest
        public static (IBlock machine, IBlock generator, float baseRpm, float fullTorque) CreateMachineWithGenerator()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;
            world.TryAddBlock(ForUnitTestModBlockId.GearMachine, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var machine);
            world.TryAddBlock(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var generator);
            var param = (GearMachineBlockParam)machine.BlockMasterElement.BlockParam;
            var baseRpm = param.GearConsumption.BaseRpm;
            var fullTorque = GearConsumptionCalculator.CalcRequiredTorque(param.GearConsumption, new RPM(baseRpm)).AsPrimitive();
            return (machine, generator, baseRpm, fullTorque);
        }

        // 発電機—シャフト—大歯車—小歯車。GearNetworkTest.SimpleGeneratorAndGearRpmTest と同じ並び
        // generator - shaft - big gear - small gear, the same layout as GearNetworkTest.SimpleGeneratorAndGearRpmTest
        public static (IBlock generator, IBlock bigGear, IBlock smallGear) CreateGeneratorShaftGears(out IBlock shaft)
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;
            world.TryAddBlock(ForUnitTestModBlockId.InfinityTorqueSimpleGearGenerator, new Vector3Int(0, 0, 0), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var generator);
            world.TryAddBlock(ForUnitTestModBlockId.Shaft, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out shaft);
            world.TryAddBlock(ForUnitTestModBlockId.BigGear, new Vector3Int(-1, -1, 2), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var bigGear);
            world.TryAddBlock(ForUnitTestModBlockId.Teeth10RequireTorqueTestGear, new Vector3Int(2, 0, 2), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var smallGear);
            return (generator, bigGear, smallGear);
        }

        // 2つの歯車のコネクタへ、噛み合い(反転)の接続を両方向に足す。GearNetworkTest.ForceConnectGear と同じ手順
        // Adds a meshing (reversing) connection to both gears' connectors in both directions, the same procedure as GearNetworkTest.ForceConnectGear
        public static void ForceConnectGear(IBlock gear1, IBlock gear2)
        {
            var gear1Connector = gear1.GetComponent<BlockConnectorComponent<IGearEnergyTransformer, GearContext>>();
            var gear1Transform = gear1.GetComponent<IGearEnergyTransformer>();
            var gear2Connector = gear2.GetComponent<BlockConnectorComponent<IGearEnergyTransformer, GearContext>>();
            var gear2Transform = gear2.GetComponent<IGearEnergyTransformer>();
            var gear1Info = new ConnectedInfo(CreateGearConnector(0), CreateGearConnector(1), gear1);
            var gear2Info = new ConnectedInfo(CreateGearConnector(0), CreateGearConnector(1), gear2);
            ((Dictionary<IGearEnergyTransformer, ConnectedInfo>)gear1Connector.ConnectedTargets).Add(gear2Transform, gear2Info);
            ((Dictionary<IGearEnergyTransformer, ConnectedInfo>)gear2Connector.ConnectedTargets).Add(gear1Transform, gear1Info);

            #region Internal

            GearConnectsElement CreateGearConnector(int index)
            {
                return new GearConnectsElement(index, Guid.NewGuid(), null, Vector3Int.zero, Array.Empty<Vector3Int>(), new GearConnectOption(true, null));
            }

            #endregion
        }
    }
}
