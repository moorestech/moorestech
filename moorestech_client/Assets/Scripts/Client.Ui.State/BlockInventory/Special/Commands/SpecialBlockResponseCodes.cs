using System;
using Client.Network.API;
using Game.Block.Interface.Component;
using Server.Protocol.PacketResponse;
using FailureReason = Server.Protocol.PacketResponse.RocketLaunchPadCommandProtocol.RocketLaunchPadCommandFailureReason;
using CargoFailure = Server.Protocol.PacketResponse.OrbitalCargoSelectionProtocol.OrbitalCargoSelectionFailureReason;

namespace Client.Ui.State.BlockInventory.Special.Commands
{
    /// <summary>
    /// 通信結果と拒否理由を失敗コードへ写す
    /// Maps transport results and refusals to failure codes
    /// </summary>
    public static class SpecialBlockResponseCodes
    {
        public static SpecialBlockRequestOutcome FromWait(PacketWaitCompletionReason reason, string timeoutCode, string invalidResponseCode)
        {
            return reason switch
            {
                PacketWaitCompletionReason.Timeout => SpecialBlockRequestOutcome.Failed(timeoutCode),
                PacketWaitCompletionReason.DeserializeFailed => SpecialBlockRequestOutcome.Failed(invalidResponseCode),
                // サーバー失敗は従来どおり期限切れと同じ文言にする（ADR 0110 agent前提7）
                // A server failure keeps the same wording as a timeout, as before (ADR 0110 agent premise 7)
                PacketWaitCompletionReason.RequestFailed => SpecialBlockRequestOutcome.Failed(timeoutCode),
                _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "受信済みは応答の中身で写す"),
            };
        }

        public static SpecialBlockRequestOutcome FromConnectResult(SpaceElevatorConnectResult result)
        {
            return result switch
            {
                SpaceElevatorConnectResult.Connected => SpecialBlockRequestOutcome.Accepted,
                SpaceElevatorConnectResult.AlreadyConnected => SpecialBlockRequestOutcome.Stale("already_connected"),
                SpaceElevatorConnectResult.InsufficientCable => SpecialBlockRequestOutcome.Failed("insufficient_cable"),
                SpaceElevatorConnectResult.CargoNotSelected => SpecialBlockRequestOutcome.Failed("connect_cargo_not_selected"),
                SpaceElevatorConnectResult.NotSpaceElevatorBase => SpecialBlockRequestOutcome.Failed("not_space_elevator_base"),
                SpaceElevatorConnectResult.InvalidRequest => SpecialBlockRequestOutcome.Failed("connect_invalid_request"),
                SpaceElevatorConnectResult.BlockNotFound => SpecialBlockRequestOutcome.Failed("connect_block_not_found"),
                SpaceElevatorConnectResult.InstanceMismatch => SpecialBlockRequestOutcome.Failed("connect_instance_mismatch"),
                _ => throw new ArgumentOutOfRangeException(nameof(result), result, "未知の接続結果"),
            };
        }

        public static SpecialBlockRequestOutcome FromRocketFailure(FailureReason reason)
        {
            return reason switch
            {
                FailureReason.BlockNotFound => SpecialBlockRequestOutcome.Failed("rocket_command_block_not_found"),
                FailureReason.NotRocketLaunchPad => SpecialBlockRequestOutcome.Failed("rocket_command_not_launch_pad"),
                FailureReason.UnknownOperation => SpecialBlockRequestOutcome.Failed("rocket_command_unknown_operation"),
                FailureReason.InvalidRequest => SpecialBlockRequestOutcome.Failed("rocket_command_invalid_request"),
                FailureReason.NotAwaitingBuildCommand => SpecialBlockRequestOutcome.Stale("rocket_command_not_awaiting_build"),
                FailureReason.NotAwaitingLaunchCommand => SpecialBlockRequestOutcome.Stale("rocket_command_not_awaiting_launch"),
                FailureReason.MissingMaterials => SpecialBlockRequestOutcome.Failed("rocket_command_missing_materials"),
                FailureReason.MissingPayload => SpecialBlockRequestOutcome.Failed("rocket_command_missing_payload"),
                FailureReason.OutputFull => SpecialBlockRequestOutcome.Failed("rocket_command_output_full"),
                FailureReason.CargoNotSelected => SpecialBlockRequestOutcome.Failed("rocket_command_cargo_not_selected"),
                FailureReason.InstanceMismatch => SpecialBlockRequestOutcome.Failed("rocket_command_instance_mismatch"),
                _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "未知の合図の拒否理由"),
            };
        }

        // 積荷の選択拒否を専用コードへ写す
        // Map cargo selection refusals to dedicated codes
        public static SpecialBlockRequestOutcome FromCargoSelectionFailure(CargoFailure reason)
        {
            return reason switch
            {
                CargoFailure.InvalidRequest => SpecialBlockRequestOutcome.Failed("cargo_select_invalid_request"),
                CargoFailure.BlockNotFound => SpecialBlockRequestOutcome.Failed("cargo_select_block_not_found"),
                CargoFailure.InstanceMismatch => SpecialBlockRequestOutcome.Failed("cargo_select_instance_mismatch"),
                CargoFailure.NotCargoSelector => SpecialBlockRequestOutcome.Failed("cargo_select_not_cargo_selector"),
                CargoFailure.NotCarriedHere => SpecialBlockRequestOutcome.Failed("cargo_select_not_carried_here"),
                CargoFailure.Locked => SpecialBlockRequestOutcome.Failed("cargo_select_locked"),
                _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "未知の積荷の選択の拒否理由"),
            };
        }
    }
}
