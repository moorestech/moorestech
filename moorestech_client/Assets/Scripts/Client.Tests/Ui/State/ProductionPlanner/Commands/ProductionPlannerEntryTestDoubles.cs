using System.Collections.Generic;
using System.Threading;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.UI.UIState;
using Client.Tests.Ui.State.Recipe.Source;
using Client.Ui.State.Routing;
using Cysharp.Threading.Tasks;
using Server.Event.EventReceive.ProductionPlan;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    internal static class ProductionPlannerEntryTestDoubles
    {
        // 呼ばれた時点の解放状態からカタログを組む偽（本番の ProductionCatalogSource と同じ組み立て）
        // Fake catalog built from current unlocks.
        internal sealed class EntryTestProductionCatalog : Client.Ui.State.ProductionPlanner.Catalog.IProductionCatalogLookup
        {
            private readonly FakeGameUnlockStateData _unlock;

            public EntryTestProductionCatalog(FakeGameUnlockStateData unlock)
            {
                _unlock = unlock;
            }

            public Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog GetCurrent() => Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalogFromMaster.Build(_unlock, 1, new FixedCraftCapLookup(), new Client.Tests.Ui.State.ItemMove.FixedMaxStackLookup(64));
        }

        internal sealed class ListSource : IProductionPlanListSource
        {
            internal List<ProductionPlanMessagePack> Plans = new();

            public UniTask<List<ProductionPlanMessagePack>> GetAll(CancellationToken ct) => UniTask.FromResult(Plans);
        }

        internal sealed class PendingListSource : IProductionPlanListSource
        {
            private readonly UniTaskCompletionSource<List<ProductionPlanMessagePack>> _response = new();

            public UniTask<List<ProductionPlanMessagePack>> GetAll(CancellationToken ct) => _response.Task;
            internal void Complete(List<ProductionPlanMessagePack> plans) => _response.TrySetResult(plans);
        }

        internal sealed class RecordingTransitionRequester : IUiStateTransitionRequester
        {
            public List<UIStateEnum> Requested { get; } = new();

            public bool RequestTransition(UIStateEnum requested)
            {
                Requested.Add(requested);
                return true;
            }
        }

        // 遷移を必ず断る（入口の拒否の通知を確かめる）
        // Always refuses the transition (to check the entry's rejection report)
        internal sealed class RefusingTransitionRequester : IUiStateTransitionRequester
        {
            public bool RequestTransition(UIStateEnum requested) => false;
        }
    }
}
