using System.Collections.Generic;
using System.Linq;
using Core.BeltTransport;
using Core.Update;
using Game.Block.Blocks.BeltConveyor.Topology;
using Client.Game.InGame.ProductionPlan.Model;
using Core.Master;
using Mooresmaster.Model.BlocksModule;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// ブロックのマスタを生産計画の機械・取り方・ベルトへ読み替える
    /// Reads block masters into production machines, sources and belts
    /// </summary>
    internal static class ProductionBlockSpecReader
    {
        // 加工機（機械レシピを持つ 3 種）。それ以外は false
        // Processors (the three kinds with machine recipes); false for anything else
        public static bool TryReadProcessor(BlockMasterElement block, out ProductionMachine machine)
        {
            machine = block.BlockParam switch
            {
                ElectricMachineBlockParam p => Create(block, new ElectricPowerSpec(p.RequiredPower), p.ModuleSlotCount, p.AllowQualityModule),
                CleanRoomMachineBlockParam p => Create(block, new ElectricPowerSpec(p.RequiredPower), p.ModuleSlotCount, p.AllowQualityModule),
                GearMachineBlockParam p => Create(block, new GearPowerSpec(p.GearConsumption.BaseTorque, p.GearConsumption.BaseRpm), p.ModuleSlotCount, p.AllowQualityModule),
                _ => null,
            };
            return machine != null;
        }

        // 採掘機とポンプを、取れる素材ごとの取り方へ展開する（採掘は 60/time 個/分、ポンプは amount/generateTime×60）
        // Expand miners and pumps into one source per material (mining 60/time per minute, pumps amount/generateTime×60)
        public static List<ProductionSource> ReadSources(BlockMasterElement block)
        {
            // mineSettings・generateFluid は配列でなく .items を持つ入れ物（前例 VanillaMinerProcessorComponent・PumpFluidGenerationUtility）
            // mineSettings and generateFluid are containers with .items, not arrays (precedents VanillaMinerProcessorComponent, PumpFluidGenerationUtility)
            var sources = new List<ProductionSource>();
            switch (block.BlockParam)
            {
                case ElectricMinerBlockParam p:
                    var electricMiner = Create(block, new ElectricPowerSpec(p.RequiredPower), 0, false);
                    foreach (var group in p.MineSettings.items.GroupBy(setting => setting.ItemGuid)) sources.Add(Mining(electricMiner, group.Key, group.Max(setting => setting.Time)));
                    break;
                case GearMinerBlockParam p:
                    var gearMiner = Create(block, new GearPowerSpec(p.GearConsumption.BaseTorque, p.GearConsumption.BaseRpm), 0, false);
                    foreach (var group in p.MineSettings.items.GroupBy(setting => setting.ItemGuid)) sources.Add(Mining(gearMiner, group.Key, group.Max(setting => setting.Time)));
                    break;
                case ElectricPumpBlockParam p:
                    var electricPump = Create(block, new ElectricPowerSpec(p.RequiredPower), 0, false);
                    foreach (var fluid in p.GenerateFluid.items) sources.Add(Pumping(electricPump, fluid.FluidGuid, fluid.Amount, fluid.GenerateTime));
                    break;
                case GearPumpBlockParam p:
                    var gearPump = Create(block, new GearPowerSpec(p.GearConsumption.BaseTorque, p.GearConsumption.BaseRpm), 0, false);
                    foreach (var fluid in p.GenerateFluid.items) sources.Add(Pumping(gearPump, fluid.FluidGuid, fluid.Amount, fluid.GenerateTime));
                    break;
            }
            return sources;

            #region Internal

            ProductionSource Mining(ProductionMachine machine, System.Guid itemGuid, double seconds) => new(machine, MaterialKey.Item(itemGuid), 60d / GameUpdater.TicksToSeconds(System.Math.Max(1u, GameUpdater.SecondsToTicks(seconds))));

            ProductionSource Pumping(ProductionMachine machine, System.Guid fluidGuid, double amount, double generateSeconds) => new(machine, MaterialKey.Fluid(fluidGuid), amount / generateSeconds * 60d);

            #endregion
        }

        // 直進で出口が1つのベルトだけを数える（坂と分岐器を除く。分岐器は直進でも出口が3つ）
        // Count only straight belts with a single exit (slopes and splitters excluded; splitters are straight but have three exits)
        public static bool TryReadBelt(BlockMasterElement block, out ProductionBelt belt)
        {
            belt = block.BlockParam switch
            {
                BeltConveyorBlockParam p when p.SlopeType == BeltConveyorBlockParam.SlopeTypeConst.Straight && p.InventoryConnectors.OutputConnects.Length == 1 => CreateBelt(p.BeltSpeedPerSecond),
                GearBeltConveyorBlockParam p when p.SlopeType == GearBeltConveyorBlockParam.SlopeTypeConst.Straight && p.InventoryConnectors.OutputConnects.Length == 1 => CreateBelt(p.BeltSpeedPerSecond),
                _ => null,
            };
            return belt != null;

            #region Internal

            ProductionBelt CreateBelt(double beltSpeedPerSecond)
            {
                return new ProductionBelt(block.BlockGuid, SortPriorityOf(block), 60d * BeltSpeedConversion.ToPerTick(beltSpeedPerSecond) * GameUpdater.TicksPerSecond / BeltConstants.ItemWidth);
            }

            #endregion
        }

        private static ProductionMachine Create(BlockMasterElement block, MachinePowerSpec power, int moduleSlotCount, bool allowQualityModule)
        {
            // 消費 0 の電気機械（石窯など）は動力不要として扱う
            // Electric machines with zero draw (kilns etc.) count as needing no power
            if (power is ElectricPowerSpec electric && electric.Watts <= 0) power = NoPowerSpec.Instance;
            return new ProductionMachine(block.BlockGuid, MasterHolder.BlockMaster.GetBlockId(block.BlockGuid), SortPriorityOf(block), power, moduleSlotCount, allowQualityModule);
        }

        // sortPriority はスキーマで optional・default: 0 なので生成物は int?。?? 0 はスキーマの既定値そのもので、欠損の補完ではない（前例 UnlockedElectricPoleLister）
        // sortPriority is optional with default: 0 in the schema, so the generated type is int?; ?? 0 is that schema default, not gap-filling (precedent UnlockedElectricPoleLister)
        private static int SortPriorityOf(BlockMasterElement block) => block.SortPriority ?? 0;
    }
}
