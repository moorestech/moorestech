using Client.Game.InGame.UI.UIState.State;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using VContainer;
using VContainer.Unity;

namespace Client.Starter.Registration.GameUi.Screens.ProductionPlanner
{
    // 生産計画画面の GameUi 登録（計画の写しと送信は MainGameModelRegistration）
    // Registers the production planner GameUi (the plan copy and sender live in MainGameModelRegistration)
    internal static class ProductionPlannerGameUiRegistration
    {
        public static void Register(ContainerBuilder builder)
        {
            // UI 状態は MainGameInteractionRegistration（215 行で 200 行超）でなくここで登録する
            // The UI state is registered here rather than in MainGameInteractionRegistration (215 lines, over 200)
            builder.Register<ProductionPlannerState>(Lifetime.Singleton);
            builder.RegisterEntryPoint<ProductionCatalogSource>().AsSelf().As<IProductionCatalogLookup>();
            builder.Register<ProductionPlannerSession>(Lifetime.Singleton);
            builder.RegisterEntryPoint<ProductionPlannerModel>().AsSelf();
            builder.Register<ProductionPlannerPlanListCommands>(Lifetime.Singleton);
            builder.Register<ProductionPlannerCommands>(Lifetime.Singleton).As<IProductionPlannerCommands>();
            builder.Register<ProductionPlannerEntryCommands>(Lifetime.Singleton).As<IProductionPlannerEntryCommands>();
            builder.RegisterEntryPoint<ProductionPlannerPresenter>();
        }
    }
}
