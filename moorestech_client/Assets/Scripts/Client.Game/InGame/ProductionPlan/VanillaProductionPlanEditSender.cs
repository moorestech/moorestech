using System;
using System.Threading;
using Client.Game.InGame.Context;
using Client.Game.InGame.ProductionPlan.Model;
using Cysharp.Threading.Tasks;
using Game.ProductionPlan;
using static Server.Protocol.PacketResponse.ProductionPlanEditProtocol;

namespace Client.Game.InGame.ProductionPlan
{
    /// <summary>
    /// 計画の編集を va:productionPlanEdit で送り、応答の結果を返す
    /// Sends plan edits over va:productionPlanEdit and returns the response result
    /// </summary>
    public sealed class VanillaProductionPlanEditSender : IProductionPlanEditSender
    {
        public UniTask<ProductionPlanEditOutcome> Create(ProductionPlanSnapshot plan, CancellationToken ct)
        {
            return Send(ProductionPlanEditRequestMessagePack.CreateNew(ProductionPlanWireWriter.ToWire(plan)), ct);
        }

        public UniTask<ProductionPlanEditOutcome> Update(ProductionPlanSnapshot plan, CancellationToken ct)
        {
            return Send(ProductionPlanEditRequestMessagePack.CreateUpdate(ProductionPlanWireWriter.ToWire(plan)), ct);
        }

        public UniTask<ProductionPlanEditOutcome> Delete(Guid planGuid, CancellationToken ct)
        {
            return Send(ProductionPlanEditRequestMessagePack.CreateDelete(planGuid), ct);
        }

        private static async UniTask<ProductionPlanEditOutcome> Send(ProductionPlanEditRequestMessagePack request, CancellationToken ct)
        {
            var response = await ClientContext.VanillaApi.Response.ProductionPlan.Edit(request, ct);
            // 応答が無いのは通信の失敗。理由のログは呼び出し側のコマンドが出す
            // No response means the exchange failed; the calling command logs the reason
            if (response == null) return ProductionPlanEditOutcome.RequestFailed;
            return response.Result switch
            {
                ProductionPlanEditResult.Success => ProductionPlanEditOutcome.Success,
                ProductionPlanEditResult.NotFound => ProductionPlanEditOutcome.NotFound,
                ProductionPlanEditResult.TooManyPlans => ProductionPlanEditOutcome.TooManyPlans,
                _ => ProductionPlanEditOutcome.Invalid,
            };
        }
    }
}
