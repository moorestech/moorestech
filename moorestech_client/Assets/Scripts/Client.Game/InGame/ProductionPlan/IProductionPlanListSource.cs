using System.Collections.Generic;
using System.Threading;
using Client.Game.InGame.Context;
using Cysharp.Threading.Tasks;
using Server.Event.EventReceive.ProductionPlan;

namespace Client.Game.InGame.ProductionPlan
{
    internal interface IProductionPlanListSource
    {
        UniTask<List<ProductionPlanMessagePack>> GetAll(CancellationToken ct);
    }

    internal sealed class VanillaProductionPlanListSource : IProductionPlanListSource
    {
        public UniTask<List<ProductionPlanMessagePack>> GetAll(CancellationToken ct) =>
            ClientContext.VanillaApi.Response.ProductionPlan.GetAll(ct);
    }
}
