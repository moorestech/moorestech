using System;
using Client.Game.InGame.ProductionPlan;
using Client.Localization;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Routing;
using UniRx;
using VContainer.Unity;

namespace Client.Ui.State.ProductionPlanner
{
    /// <summary>
    /// 計画一覧・カタログ・セッション・言語の変化で画面の VM を組み直す（表示中だけ）
    /// Rebuilds the screen VM on plan, catalog, session and language changes (only while shown)
    /// </summary>
    public sealed class ProductionPlannerModel : IInitializable
    {
        private readonly ClientProductionPlanStore _store;
        private readonly ProductionCatalogSource _catalog;
        private readonly ProductionPlannerSession _session;
        private readonly UiRoutingState _routing;
        private readonly ReactiveProperty<ProductionPlannerViewModel> _current = new(ProductionPlannerViewModel.Unavailable);
        private readonly ProductionPlannerViewModelFactory _factory = new();
        private bool _shown;

        public IReadOnlyReactiveProperty<ProductionPlannerViewModel> Current => _current;

        public ProductionPlannerModel(ClientProductionPlanStore store, ProductionCatalogSource catalog, ProductionPlannerSession session, UiRoutingState routing)
        {
            _store = store;
            _catalog = catalog;
            _session = session;
            _routing = routing;
        }

        public void Initialize()
        {
            // 開くたびに組み直すので、自動選定の工程は開くたびに最新の解放へ付け替わる（ADR）
            // Rebuilt on every open, so auto-picked processes follow the latest unlocks each time (ADR)
            _store.Plans.Subscribe(_ => RebuildWhileShown());
            _catalog.Current.Subscribe(_ => RebuildWhileShown());
            _session.OnChanged.Subscribe(_ => RebuildWhileShown());
            Localize.OnLanguageChanged.Subscribe(_ => RebuildWhileShown());
            _routing.Current.Select(ProductionPlannerScreenVisibility.IsShown).DistinctUntilChanged().Subscribe(shown =>
            {
                _session.SetShown(shown);
                _shown = shown;
                RebuildWhileShown();
            });

            #region Internal

            void RebuildWhileShown()
            {
                // silent-ok: 隠れている間は組まない / 開いた瞬間に上の購読が組み直す
                if (!_shown) return;
                if (!_store.HasCompleteList && _store.Plans.Value.Count == 0)
                {
                    _current.Value = ProductionPlannerViewModel.Unavailable;
                    return;
                }
                _current.Value = _factory.Build(_store.Plans.Value, _catalog.Current.Value, _session);
            }

            #endregion
        }
    }
}
