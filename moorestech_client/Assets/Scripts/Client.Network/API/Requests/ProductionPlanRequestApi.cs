using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Server.Event.EventReceive.ProductionPlan;
using Server.Protocol.PacketResponse;

namespace Client.Network.API.Requests
{
    /// <summary>
    /// 生産計画の編集要求と一覧の取得。通信に失敗すると null が返る
    /// Production plan edit requests and list fetch; a failed exchange returns null
    /// </summary>
    public sealed class ProductionPlanRequestApi
    {
        private readonly PacketExchangeManager _packetExchangeManager;

        public ProductionPlanRequestApi(PacketExchangeManager packetExchangeManager)
        {
            _packetExchangeManager = packetExchangeManager;
        }

        public UniTask<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack> Edit(ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack request, CancellationToken ct)
        {
            return _packetExchangeManager.GetPacketResponse<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack>(request, ct);
        }

        public async UniTask<List<ProductionPlanMessagePack>> GetAll(CancellationToken ct)
        {
            var response = await _packetExchangeManager.GetPacketResponse<ProductionPlanListProtocol.ProductionPlanListResponseMessagePack>(new ProductionPlanListProtocol.ProductionPlanListRequestMessagePack(), ct);
            return response?.Plans;
        }
    }
}
