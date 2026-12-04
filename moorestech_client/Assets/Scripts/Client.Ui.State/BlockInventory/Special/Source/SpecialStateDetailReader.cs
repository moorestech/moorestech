using System;
using System.Collections.Generic;
using Client.Ui.State.BlockInventory.Logic.Detail;
using Client.Ui.State.BlockInventory.Logic.SlotRestriction;
using Client.Ui.State.BlockInventory.Special.Cargo;
using Client.Ui.State.BlockInventory.Special.Details;
using Client.Ui.State.Text;
using Game.Block.Blocks.ElectricToGear;
using Game.Block.Blocks.GearToElectric;
using Game.Block.Interface.State;
using Game.Gear.Common;
using Game.Gear.Simulation;

namespace Client.Ui.State.BlockInventory.Special.Source
{
    /// <summary>
    /// state detail とマスタの値から各詳細を組む（Web の ElectricToGear/GearToElectric/Gear/RocketLaunchPad/SpaceElevator の DtoBuilder の写し）
    /// Builds each detail from state details and master values (port of the Web DtoBuilders)
    /// </summary>
    public static class SpecialStateDetailReader
    {
        public static ElectricToGearDetail ElectricToGear(ElectricToGearGeneratorBlockStateDetail state, IReadOnlyList<ElectricToGearOutputMode> outputModes)
        {
            return new ElectricToGearDetail(outputModes, state.SelectedIndex, UiNumberFormat.FromServerFloat(state.ElectricFulfillmentRate), UiNumberFormat.FromServerFloat(state.ConsumedElectricPower));
        }

        public static GearToElectricDetail GearToElectric(GearToElectricGeneratorBlockStateDetail state, double maxGeneratedPower)
        {
            return new GearToElectricDetail(ToDisplayState(state.GenerationState), UiNumberFormat.FromServerFloat(state.GeneratedElectricPower), maxGeneratedPower);

            #region Internal

            static GearToElectricDisplayState ToDisplayState(GearToElectricGenerationState state)
            {
                return state switch
                {
                    GearToElectricGenerationState.Generating => GearToElectricDisplayState.Generating,
                    GearToElectricGenerationState.Idle => GearToElectricDisplayState.Idle,
                    GearToElectricGenerationState.Stopped => GearToElectricDisplayState.Stopped,
                    _ => throw new ArgumentOutOfRangeException(nameof(state), state, "未知の回転発電機の状態"),
                };
            }

            #endregion
        }

        public static GearDetail Generator(GearRotationReading gear)
        {
            return GearDetail.Generator(UiNumberFormat.FromServerFloat(gear.CurrentRpm), UiNumberFormat.FromServerFloat(gear.CurrentTorque));
        }

        public static GearDetail Consumer(GearRotationReading gear, double baseRpm)
        {
            return GearDetail.Consumer(UiNumberFormat.FromServerFloat(gear.CurrentRpm), UiNumberFormat.FromServerFloat(gear.CurrentTorque), baseRpm);
        }

        public static RocketLaunchPadDetail RocketLaunchPad(RocketLaunchPadStateDetail state, IReadOnlyList<RequiredItemSlot> materialSlots, IReadOnlyList<RequiredItemSlot> payloadSlots, IReadOnlyList<InletSlotBinding> inletBindings, int outputSlotStart, OrbitalCargoDetail cargo)
        {
            return new RocketLaunchPadDetail(state.Phase, state.WaitReason, state.Progress, materialSlots, payloadSlots, inletBindings, outputSlotStart, cargo);
        }

        // 入口は 1 枠で選んだ積荷だけを受け（未選択は何も受けない）、出口は先頭から連番
        // One inlet slot accepting only the selected cargo (nothing when unselected) and consecutive outlets from the first output slot
        public static SpaceElevatorDetail SpaceElevator(SpaceElevatorBaseStateDetail state, int satelliteSlot, int firstOutputSlot, int outputSlotCount, OrbitalCargoDetail cargo)
        {
            var outputs = new List<int>(outputSlotCount);
            for (var i = 0; i < outputSlotCount; i++) outputs.Add(firstOutputSlot + i);
            var inletBindings = OrbitalCargoSlotBinding.ElevatorShiftBindings(satelliteSlot, cargo.SelectedCargoItemId);
            return new SpaceElevatorDetail(new[] { satelliteSlot }, outputs, inletBindings, state.IsConnected, state.CablePoolAmount, state.RequiredCableCount, state.ClimbProgress, state.Status, cargo);
        }
    }
}
