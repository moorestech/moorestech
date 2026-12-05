using System;
using System.Threading;
using Core.Master;
using Game.Block.Interface;
using Cysharp.Threading.Tasks;
using Server.Protocol.PacketResponse;
using Server.Util.MessagePack;
using UnityEngine;

namespace Client.Network.API.Requests
{
    public sealed class BlockRequestApi
    {
        private readonly PacketExchangeManager _packetExchangeManager;

        public BlockRequestApi(PacketExchangeManager packetExchangeManager)
        {
            _packetExchangeManager = packetExchangeManager;
        }

        public async UniTask<RemoveBlockProtocol.RemoveBlockResponseMessagePack> BlockRemove(Vector3Int pos, CancellationToken ct)
        {
            var request = new RemoveBlockProtocol.RemoveBlockProtocolMessagePack(pos);
            return await _packetExchangeManager.GetPacketResponse<RemoveBlockProtocol.RemoveBlockResponseMessagePack>(request, ct);
        }

        public async UniTask<RemoveBlockProtocol.RemoveBlockResponseMessagePack> BlockRemoveIfInstance(
            Vector3Int pos, BlockInstanceId expectedInstanceId, CancellationToken ct)
        {
            var request = new RemoveBlockProtocol.RemoveBlockProtocolMessagePack(pos, expectedInstanceId);
            return await _packetExchangeManager.GetPacketResponse<RemoveBlockProtocol.RemoveBlockResponseMessagePack>(request, ct);
        }

        // 削除ツールは表示期限後も同一個体への最終応答を待つ
        // The delete tool awaits the final instance response beyond its UI deadline
        public UniTask<PacketExchangeResult<RemoveBlockProtocol.RemoveBlockResponseMessagePack>> BlockRemoveIfInstanceAwaitFinal(
            Vector3Int pos, BlockInstanceId expectedInstanceId, CancellationToken ct)
        {
            var request = new RemoveBlockProtocol.RemoveBlockProtocolMessagePack(pos, expectedInstanceId);
            return _packetExchangeManager.GetFinalPacketResponse<RemoveBlockProtocol.RemoveBlockResponseMessagePack>(request, ct);
        }

        // ElectricToGear の出力モードを切り替える
        // Switch the output mode of an ElectricToGear block
        public async UniTask<SetElectricToGearOutputModeResponse> SetElectricToGearOutputMode(
            Vector3Int position, int index, CancellationToken ct)
        {
            var request = new SetElectricToGearOutputModeRequest(position, index);
            return await _packetExchangeManager.GetPacketResponse<SetElectricToGearOutputModeResponse>(request, ct);
        }

        public async UniTask<(ConnectSpaceElevatorResponse response, PacketWaitCompletionReason reason)> ConnectSpaceElevator(
            Vector3Int position, BlockInstanceId expectedInstanceId, CancellationToken ct)
        {
            var request = new ConnectSpaceElevatorRequest(position, expectedInstanceId);
            return await _packetExchangeManager.GetPacketResponseWithReason<ConnectSpaceElevatorResponse>(request, ct);
        }

        // Get/SetMode/SetFilterItemを統合
        // Filter splitter state request (single endpoint for Get/SetMode/SetFilterItem)
        public async UniTask<FilterSplitterStateProtocol.FilterSplitterStateResponse> SendFilterSplitterStateRequest(
            FilterSplitterStateProtocol.FilterSplitterStateRequest request, CancellationToken ct)
        {
            return await _packetExchangeManager.GetPacketResponse<FilterSplitterStateProtocol.FilterSplitterStateResponse>(request, ct);
        }

        // SetRecipe/Clearを1メソッドで送信
        // Machine recipe selection request (single endpoint for SetRecipe / Clear)
        public async UniTask<MachineRecipeSelectionProtocol.MachineRecipeSelectionResponse> SendMachineRecipeSelectionRequest(
            MachineRecipeSelectionProtocol.MachineRecipeSelectionRequest request, CancellationToken ct)
        {
            return await _packetExchangeManager.GetPacketResponse<MachineRecipeSelectionProtocol.MachineRecipeSelectionResponse>(request, ct);
        }

        public async UniTask<(RocketLaunchPadCommandProtocol.RocketLaunchPadCommandResponse response, PacketWaitCompletionReason reason)> SendRocketLaunchPadCommand(
            Vector3Int position, RocketLaunchPadCommandProtocol.RocketLaunchPadCommandOperation operation, BlockInstanceId expectedInstanceId, CancellationToken ct)
        {
            var request = new RocketLaunchPadCommandProtocol.RocketLaunchPadCommandRequest(position, operation, expectedInstanceId);
            return await _packetExchangeManager.GetPacketResponseWithReason<RocketLaunchPadCommandProtocol.RocketLaunchPadCommandResponse>(request, ct);
        }

        // 発射台・拠点の積荷を選ぶ。結果の表示はブロック状態の更新で行う
        // Select a launch pad's or base's cargo; the result is shown through the block state update
        public async UniTask<(OrbitalCargoSelectionProtocol.OrbitalCargoSelectionResponse response, PacketWaitCompletionReason reason)> SendOrbitalCargoSelection(
            Vector3Int position, ItemId payloadItemId, BlockInstanceId expectedInstanceId, CancellationToken ct)
        {
            var request = new OrbitalCargoSelectionProtocol.OrbitalCargoSelectionRequest(position, expectedInstanceId, payloadItemId);
            return await _packetExchangeManager.GetPacketResponseWithReason<OrbitalCargoSelectionProtocol.OrbitalCargoSelectionResponse>(request, ct);
        }

        // BP Create/GetAll/Deleteを1メソッドで統合
        // Blueprint request (single endpoint for Create / GetAll / Delete)
        public async UniTask<BlueprintResponse> SendBlueprintRequest(BlueprintRequest request, CancellationToken ct)
        {
            return await _packetExchangeManager.GetPacketResponse<BlueprintResponse>(request, ct);
        }

        // 電線延長の唯一送信口（組立はRequest側）
        // Sole send entry for wire-extend; assembly delegated to Request
        public async UniTask<ElectricWireExtendProtocol.ElectricWireExtendResponse> SendElectricWireExtend(
            ElectricWireExtendProtocol.ElectricWireExtendRequest request,
            CancellationToken ct)
        {
            return await _packetExchangeManager.GetPacketResponse<ElectricWireExtendProtocol.ElectricWireExtendResponse>(request, ct);
        }

        // 起点ポールから新規ポールを自動設置しつつチェーン接続する
        // Place a new pole from the source pole and connect the chain
        public async UniTask<GearChainPoleExtendProtocol.GearChainPoleExtendResponse> ExtendGearChainPole(
            Vector3Int fromPolePos,
            BlockId poleBlockId,
            PlaceInfo polePlaceInfo,
            Guid connectToolGuid,
            CancellationToken ct)
        {
            var request = GearChainPoleExtendProtocol.GearChainPoleExtendRequest.CreateExtendRequest(fromPolePos, poleBlockId, polePlaceInfo, connectToolGuid);
            return await _packetExchangeManager.GetPacketResponse<GearChainPoleExtendProtocol.GearChainPoleExtendResponse>(request, ct);
        }

        // 接続なしの孤立ポールを設置する
        // Place an isolated pole without any connection
        public async UniTask<GearChainPoleExtendProtocol.GearChainPoleExtendResponse> PlaceIsolatedGearChainPole(
            BlockId poleBlockId,
            PlaceInfo polePlaceInfo,
            CancellationToken ct)
        {
            var request = GearChainPoleExtendProtocol.GearChainPoleExtendRequest.CreateIsolatedPlaceRequest(poleBlockId, polePlaceInfo);
            return await _packetExchangeManager.GetPacketResponse<GearChainPoleExtendProtocol.GearChainPoleExtendResponse>(request, ct);
        }
    }
}
