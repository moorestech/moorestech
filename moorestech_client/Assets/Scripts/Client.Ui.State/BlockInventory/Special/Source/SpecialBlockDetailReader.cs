using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.BeltTransport;
using Client.Game.InGame.Block;
using Client.Ui.State.BlockDetail;
using Client.Ui.State.BlockInventory.Common;
using Client.Ui.State.BlockInventory.Gear;
using Client.Ui.State.BlockInventory.Logic.Detail;
using Client.Ui.State.BlockInventory.Special.Cargo;
using Client.Ui.State.BlockInventory.Special.Details;
using Client.Ui.State.Text;
using Client.Ui.State.BlockInventory.Logic.Panel;
using Core.Master;
using Mooresmaster.Localization.Generated;
using Game.Block.Blocks.ElectricToGear;
using Game.Block.Blocks.GearToElectric;
using Game.Block.Blocks.SpaceElevator;
using Game.Block.Interface.Component;
using Game.Block.Interface.State;
using Game.Gear.Common;
using Mooresmaster.Model.BlocksModule;
using FilterSplitterOutputSideResolver = Core.Master.Validator.Block.FilterSplitter.FilterSplitterOutputSideResolver;

namespace Client.Ui.State.BlockInventory.Special.Source
{
    /// <summary>
    /// 開いたブロックの特殊族の詳細をまとめて読む（Web BlockDetailDtoBuilder の特殊族の部分と同じ源・同じ条件）
    /// Reads all special-family details of the open block (same sources and conditions as the special part of Web BlockDetailDtoBuilder)
    /// </summary>
    public static class SpecialBlockDetailReader
    {
        // gearAnomaly は歯車のマスタの食い違いの文面（無ければ null）。ログは同じ間 1 回だけ出すため呼び手（Model）が持つ
        // gearAnomaly is the gear master-mismatch text (null when none); the caller (Model) logs it once while it persists
        // unlockedPayloadItemIds は解放済みの積荷（発射台・拠点の一覧に出す種類を絞る）
        // unlockedPayloadItemIds are the unlocked cargo kinds, narrowing the pad and base lists
        public static SpecialBlockDetailViewModel Read(BlockGameObject block, BlockNetworkInfoCache networkCache, BeltTransportClientCache beltCache, IReadOnlyCollection<ItemId> unlockedPayloadItemIds, IGearReplicaReader gearReplica, out string gearAnomaly)
        {
            return Read(block, networkCache, beltCache, unlockedPayloadItemIds, gearReplica, BlockInventoryBodyKind.SectionStack, string.Empty, out gearAnomaly);
        }

        public static SpecialBlockDetailViewModel Read(BlockGameObject block, BlockNetworkInfoCache networkCache, BeltTransportClientCache beltCache, IReadOnlyCollection<ItemId> unlockedPayloadItemIds, IGearReplicaReader gearReplica, BlockInventoryBodyKind body, string screenId, out string gearAnomaly)
        {
            var param = block.BlockMasterElement.BlockParam;
            UiText unavailable = null;
            if (!BlockNetworkInfoCache.JoinsElectricNetwork(param))
                MissingFeature(BlockInventoryBodyKind.ElectricPole, LocalizationKeys.Ui.BlockInventory.ScreenRequiresElectricNetwork);
            var gearDetail = ReadGear(out gearAnomaly);
            var isGearNetworkMember = gearReplica.TryReadNetwork(block.BlockInstanceId, out var gearNetwork);
            return new SpecialBlockDetailViewModel(
                ReadElectricToGear(), ReadGearToElectric(), gearDetail, BeltThroughputReader.Read(block, beltCache),
                SpecialNetworkReader.Electric(networkCache.Electric), SpecialNetworkReader.Gear(isGearNetworkMember, gearNetwork), ReadFilterSplitter(),
                ReadRocketLaunchPad(), ReadSpaceElevator(), unavailable, block.BlockInstanceId);

            #region Internal

            // 詳細を作れない機能だけを、割り当てられた本文の理由として返す
            // Report a missing feature only when it belongs to the assigned body
            void MissingFeature(BlockInventoryBodyKind requiredBy, LocalizationKey message)
            {
                if (body == requiredBy)
                {
                    unavailable = new UiText(message)
                        .WithLeadingParam("target", $"{block.BlockMasterElement.Name} / {screenId}");
                }
            }

            ElectricToGearDetail ReadElectricToGear()
            {
                if (param is not ElectricToGearGeneratorBlockParam electricParam)
                {
                    MissingFeature(BlockInventoryBodyKind.ElectricToGear, LocalizationKeys.Ui.BlockInventory.ScreenRequiresElectricToGear);
                    return null;
                }
                var state = block.GetStateDetail<ElectricToGearGeneratorBlockStateDetail>(ElectricToGearGeneratorBlockStateDetail.BlockStateDetailKey);
                // silent-ok: 状態の初回到着待ち。本文は空のまま（Web と同じ） / 届かないままなら録画（R-12）の回転生成機の段で気づく
                if (state == null) return null;
                var modes = electricParam.OutputModes.Select(mode => new ElectricToGearOutputMode(mode.Rpm, mode.Torque, mode.RequiredPower)).ToList();
                return SpecialStateDetailReader.ElectricToGear(state, modes);
            }

            GearToElectricDetail ReadGearToElectric()
            {
                if (param is not GearToElectricGeneratorBlockParam generatorParam) return null;
                var state = block.GetStateDetail<GearToElectricGeneratorBlockStateDetail>(GearToElectricGeneratorBlockStateDetail.GearGeneratorBlockStateDetailKey);
                // silent-ok: 状態の初回到着待ちは区画を出さない / 届かないままなら録画（R-12）の回転発電機の段で気づく
                if (state == null) return null;
                return SpecialStateDetailReader.GearToElectric(state, UiNumberFormat.FromServerFloat(generatorParam.MaxGeneratedPower));
            }

            GearDetail ReadGear(out string anomaly)
            {
                anomaly = null;
                // 歯車駆動の種類は共通の 1 か所で読む
                // Read gear-drive kind at the shared single place
                var isGear = gearReplica.TryReadGear(block.BlockInstanceId, out var gear);
                var drive = GearDriveConversion.Read(isGear, gear, param);
                switch (drive.Kind)
                {
                    // silent-ok: 歯車でないブロックは歯車の複製に居ない / 歯車ブロックで出ないなら録画（R-12）の歯車の段で気づく
                    case GearDriveKind.Electric: return null;
                    case GearDriveKind.Generator: return SpecialStateDetailReader.Generator(gear);
                    case GearDriveKind.Consumer: return SpecialStateDetailReader.Consumer(gear, UiNumberFormat.FromServerFloat(ConsumptionOf(drive).GearConsumption.BaseRpm));
                    case GearDriveKind.InconsistentConsumer:
                        // 食い違いは歯車行なしで文面を返す
                        // Mismatch omits gear rows and returns the text
                        drive.TryGetAnomaly(out anomaly);
                        return null;
                    default: throw new ArgumentOutOfRangeException(nameof(drive.Kind), drive.Kind, null);
                }
            }

            IGearConsumptionParam ConsumptionOf(GearDriveReading drive)
            {
                // 種別が Consumer のときだけ呼ぶので必ず取れる
                // Called only for the Consumer kind, so it is always available
                drive.TryGetConsumption(out var consumption);
                return consumption;
            }

            FilterSplitterDetail ReadFilterSplitter()
            {
                // silent-ok: 分岐器でないブロックは分岐器の詳細を持たない（キャッシュも分岐器のときだけ取りに行く。BlockNetworkInfoCache.Track） / 分岐器で出ないなら録画の分岐器の段で気づく
                if (param is not FilterSplitterBlockParam splitterParam)
                {
                    MissingFeature(BlockInventoryBodyKind.FilterSplitter, LocalizationKeys.Ui.BlockInventory.ScreenRequiresItemFiltering);
                    return null;
                }

                // 出口の側は開いた分岐器のマスタの接続で決まる（発射台の枠の並びをマスタから組むのと同じ）
                // Exit sides come from the open splitter's master connectors (same as building the launch pad slot layout from the master)
                return SpecialNetworkReader.FilterSplitter(networkCache.FilterSplitter, FilterSplitterOutputSideResolver.ResolveAll(splitterParam.InventoryConnectors));
            }

            RocketLaunchPadDetail ReadRocketLaunchPad()
            {
                if (param is not RocketLaunchPadBlockParam rocketParam)
                {
                    MissingFeature(BlockInventoryBodyKind.RocketLaunchPad, LocalizationKeys.Ui.BlockInventory.ScreenRequiresRocketLaunch);
                    return null;
                }
                var state = block.GetStateDetail<RocketLaunchPadStateDetail>(RocketLaunchPadStateDetail.BlockStateDetailKey);
                // silent-ok: 状態の初回到着待ちは本文が「状態の取得を待っています」を出す / 録画（R-12）の発射台の段で気づく
                if (state == null) return null;
                var layout = new RocketLaunchPadSlotLayout(rocketParam);
                var materials = layout.MaterialSlots.Select(slot => Required(layout, slot)).ToList();
                var payloads = layout.PayloadSlots.Select(slot => Required(layout, slot)).ToList();
                // 一覧は発射台の積荷枠、今の便はロケットの積荷
                // List from the pad payload slots; current flight from the rocket cargo
                var carried = OrbitalCargoCatalog.ForCarried(layout.CarriedPayloads);
                var cargo = new OrbitalCargoDetail(state.SelectedCargoItemId, state.LoadedCargoItemId, carried, unlockedPayloadItemIds, rocketParam.BuildSeconds);
                var inletBindings = OrbitalCargoSlotBinding.PadShiftBindings(materials, payloads, cargo);
                return SpecialStateDetailReader.RocketLaunchPad(state, materials, payloads, inletBindings, layout.OutputSlotStart, cargo);
            }

            RequiredItemSlot Required(RocketLaunchPadSlotLayout layout, int slot)
            {
                var requirement = layout.RequirementAt(slot);
                return new RequiredItemSlot(slot, requirement.ItemId, requirement.Count);
            }

            SpaceElevatorDetail ReadSpaceElevator()
            {
                if (param is not SpaceElevatorBaseBlockParam elevatorParam)
                {
                    MissingFeature(BlockInventoryBodyKind.SpaceElevator, LocalizationKeys.Ui.BlockInventory.ScreenRequiresSpaceElevator);
                    return null;
                }
                var state = block.GetStateDetail<SpaceElevatorBaseStateDetail>(SpaceElevatorBaseStateDetail.BlockStateDetailKey);
                // silent-ok: 状態の初回到着待ちは区画が取得待ちを出す / 録画（R-12）の宇宙エレベーターの段で気づく
                if (state == null) return null;
                // 一覧は拠点の運搬種、今の便は昇降中の積荷
                // List from the base carried kinds; current flight from the climbing cargo
                var carried = OrbitalCargoCatalog.ForCarried(SpaceElevatorCarriedPayloads.Get(elevatorParam));
                var cargo = new OrbitalCargoDetail(state.SelectedCargoItemId, state.ClimbingCargoItemId, carried, unlockedPayloadItemIds, elevatorParam.ClimbSeconds);
                // 昇降中の実個数が1回ぶんと違う便（旧セーブの短い便）は、見出しをその個数で組む
                // A climbing flight whose count differs from one trip (short legacy flight) gets a headline built from its actual count
                if (state.ClimbingCargoItemId.HasValue && state.ClimbingCargoCount != 0) cargo.SetCurrentFlightChoice(OrbitalCargoCatalog.ForTrip(state.ClimbingCargoItemId.Value, state.ClimbingCargoCount));
                return SpecialStateDetailReader.SpaceElevator(state, SpaceElevatorBaseInventoryComponent.SatelliteSlot, SpaceElevatorBaseInventoryComponent.FirstOutputSlot, elevatorParam.OutputSlotCount, cargo);
            }

            #endregion
        }
    }
}
