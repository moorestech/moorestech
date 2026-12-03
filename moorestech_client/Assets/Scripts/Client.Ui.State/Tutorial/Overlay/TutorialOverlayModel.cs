using Client.Ui.State.Routing;
using Client.Game.InGame.Tutorial;
using UniRx;
using VContainer.Unity;

namespace Client.Ui.State.Tutorial.Overlay
{
    public sealed class TutorialOverlayModel : IInitializable
    {
        private readonly TutorialPresentationStateStore _store;
        private readonly TutorialOverlayProjection _projection = new();
        private readonly UiRoutingState _routing;
        private readonly ReactiveProperty<TutorialOverlayViewModel> _current = new(TutorialOverlayViewModel.Empty);

        public IReadOnlyReactiveProperty<TutorialOverlayViewModel> Current => _current;

        public TutorialOverlayModel(TutorialPresentationStateStore store, UiRoutingState routing)
        {
            _routing = routing;
            _store = store;
        }

        public void Initialize()
        {
            // 演出データが変わるたび枠と DragGuide を組み直す
            // Rebuild outlines and drag guides whenever the presentation data changes
            _store.ObserveChanged().Subscribe(_ => Rebuild());

            // 生産計画を開くと非表示にし、閉じると現在の進行状態から復元する
            // Hide during planning and restore the latest progress on return
            // 画面状態の初回通知で、初期化より前にストアへ入ったガイドも表示する
            // The initial routing emission also renders guides added to the store before initialization
            _routing.Current.Select(snapshot => snapshot.Screen == UiScreen.ProductionPlanner).DistinctUntilChanged().Subscribe(_ => Rebuild());

            #region Internal

            void Rebuild()
            {
                _current.Value = _routing.Current.Value.Screen == UiScreen.ProductionPlanner
                    ? TutorialOverlayViewModel.Empty
                    : _projection.Project(_store.GetCurrent());
            }

            #endregion
        }

    }
}
