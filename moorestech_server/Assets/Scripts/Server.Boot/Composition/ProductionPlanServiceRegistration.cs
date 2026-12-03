using Game.ProductionPlan;
using Microsoft.Extensions.DependencyInjection;

namespace Server.Boot.Composition
{
    // 生産計画のデータストアをワールドに 1 つ置き、読む口と書く口へ流す
    // Registers one production-plan datastore per world and exposes its read and write ports
    internal static class ProductionPlanServiceRegistration
    {
        internal static void Register(ServiceCollection services)
        {
            services.AddSingleton<ProductionPlanDatastore>();
            services.AddSingleton<IProductionPlanLookup>(provider => provider.GetRequiredService<ProductionPlanDatastore>());
            services.AddSingleton<IProductionPlanMutation>(provider => provider.GetRequiredService<ProductionPlanDatastore>());
        }
    }
}
