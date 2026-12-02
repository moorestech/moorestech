using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner
{
    /// <summary>
    /// 選んでいる計画の導出の 1 か所。選択が無い・消えた（他者の削除）なら先頭を選んだことにする
    /// The single derivation of the selected plan; with no selection or a vanished one (deleted by someone else) the first plan counts as selected
    /// </summary>
    public static class ProductionPlannerSelection
    {
        public static bool TryResolve(IReadOnlyList<ProductionPlanSnapshot> plans, ProductionPlannerSession session, out ProductionPlanSnapshot plan)
        {
            // 画面の VM も全コマンドもここを通るので、見えている計画と編集される計画は必ず同じ
            // The screen VM and every command go through here, so the plan shown is always the plan edited
            plan = null;
            if (plans.Count == 0) return false;
            if (session.TryGetSelectedPlanGuid(out var guid))
            {
                foreach (var candidate in plans)
                {
                    if (candidate.PlanGuid != guid) continue;
                    plan = candidate;
                    return true;
                }
            }
            plan = plans[0];
            session.ResolvePlan(plan.PlanGuid);
            return true;
        }
    }
}
