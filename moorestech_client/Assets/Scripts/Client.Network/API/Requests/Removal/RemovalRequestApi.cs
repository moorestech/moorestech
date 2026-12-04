using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using Game.Train.Unit;
using Server.Protocol.PacketResponse;
using UnityEngine;

namespace Client.Network.API.Requests.Removal
{
    // 既存の個別撤去応答を要求元へ返す
    // Return existing individual removal responses to their requester
    public sealed class RemovalRequestApi : ITrainCarRemovalSender
    {
        private readonly PacketExchangeManager _exchange;
        public RemovalRequestApi(PacketExchangeManager exchange) { _exchange = exchange; }

        public UniTask<PacketExchangeResult<RailConnectionEditProtocol.ResponseRailConnectionEditMessagePack>> DisconnectRail(int from, Guid fromGuid, int to, Guid toGuid, CancellationToken ct)
        {
            var request = RailConnectionEditProtocol.RailConnectionEditRequest.CreateDisconnectRequest(from, fromGuid, to, toGuid);
            return _exchange.GetFinalPacketResponse<RailConnectionEditProtocol.ResponseRailConnectionEditMessagePack>(request, ct);
        }

        public UniTask<PacketExchangeResult<ElectricWireDisconnectProtocol.ElectricWireDisconnectResponse>> DisconnectElectricWire(Vector3Int from, Vector3Int to, CancellationToken ct)
        {
            var request = ElectricWireDisconnectProtocol.ElectricWireDisconnectRequest.CreateDisconnectRequest(from, to);
            return _exchange.GetFinalPacketResponse<ElectricWireDisconnectProtocol.ElectricWireDisconnectResponse>(request, ct);
        }

        public UniTask<PacketExchangeResult<GearChainConnectionEditProtocol.GearChainConnectionEditResponse>> DisconnectGearChain(Vector3Int from, Vector3Int to, CancellationToken ct)
        {
            var request = GearChainConnectionEditProtocol.GearChainConnectionEditRequest.CreateDisconnectRequest(from, to);
            return _exchange.GetFinalPacketResponse<GearChainConnectionEditProtocol.GearChainConnectionEditResponse>(request, ct);
        }

        // 応答喪失で車両が永久に撤去待ちにならないよう、期限付きで待つ
        // Wait with the shared deadline so a lost response never leaves a car pending forever
        public UniTask<PacketExchangeResult<RemoveTrainCarProtocol.RemoveTrainCarResponseMessagePack>> RemoveTrain(TrainCarInstanceId id, CancellationToken ct)
        {
            var request = new RemoveTrainCarProtocol.RemoveTrainCarRequestMessagePack(id.AsPrimitive());
            return _exchange.GetPacketResult<RemoveTrainCarProtocol.RemoveTrainCarResponseMessagePack>(request, ct);
        }
    }
}
