using Client.Ui.Content;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Foundation.Root;
using Client.Ui.Foundation.Stage;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.Routing;
using UniRx;
using VContainer.Unity;

namespace Client.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 生産計画画面の登録・表示・描画
    /// Mounts, shows and draws the production planner
    /// </summary>
    public sealed class ProductionPlannerPresenter : IInitializable
    {
        private readonly GameUiRoot _gameUiRoot;
        private readonly ProductionPlannerModel _model;
        private readonly UiRoutingState _routing;
        private readonly IProductionPlannerCommands _commands;
        private readonly GameContentPresentation _content;
        private readonly IUiOsCursor _osCursor;
        private readonly SerialDisposable _modelSubscription = new();

        public ProductionPlannerPresenter(GameUiRoot gameUiRoot, ProductionPlannerModel model, UiRoutingState routing, IProductionPlannerCommands commands, GameContentPresentation content, IUiOsCursor osCursor)
        {
            _gameUiRoot = gameUiRoot;
            _model = model;
            _routing = routing;
            _commands = commands;
            _content = content;
            _osCursor = osCursor;
        }

        public void Initialize()
        {
            // 研究と同じ舞台の重ね層に載せ、表示中だけモデルを購読する
            // Mount on the same stage overlay layer as research and follow the model only while shown
            var materials = new ProductionMaterialPresenter(_content);
            var view = new ProductionPlannerView(_commands, materials, _osCursor);
            view.AddSection(new Graph.PlanGraphTabView(view.TabContent(ProductionPlannerTab.Graph), _commands, materials, _osCursor));
            view.AddSection(new Graph.PlanPowerFooter(view.GraphFooter));
            view.AddSection(new Tables.MergedListTabView(view.TabContent(ProductionPlannerTab.MergedList), _commands, materials));
            view.AddSection(new Tables.PlanTreeTabView(view.TabContent(ProductionPlannerTab.Tree), _commands, materials));
            view.AddSection(new Tables.RawMaterialTabView(view.TabContent(ProductionPlannerTab.RawTable), materials));
            view.AddSection(new Side.TargetListSection(view.SideColumn, _commands, materials, _osCursor));
            view.AddSection(new Side.BeltChoiceSection(view.SideColumn, _commands, materials));
            view.AddSection(new Side.ProcessSettingsSection(view.SideColumn, _commands, materials, _osCursor));
            view.Render(_model.Current.Value);
            _gameUiRoot.GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(view);
            _routing.Current.Select(ProductionPlannerScreenVisibility.IsShown).DistinctUntilChanged().Subscribe(SetShown);

            #region Internal

            void SetShown(bool shown)
            {
                view.SetShown(shown);
                _modelSubscription.Disposable = shown ? _model.Current.Subscribe(view.Render) : Disposable.Empty;
            }

            #endregion
        }
    }
}
