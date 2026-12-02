using System;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Catalog;
using Game.ProductionPlan;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 送る前に弾く規則（目標にできるか・名前の長さ・計画の数）。上限はサーバーの ProductionPlanValidator と同じ定数
    /// Rules checked before sending (target eligibility, name length, plan count); limits are the server ProductionPlanValidator constants
    /// </summary>
    public static class ProductionPlanEditGuard
    {
        public static bool IsValidTargetRate(double rate) => ProductionPlanValidator.IsValidPerMinute(rate);

        public static bool TryAcceptTarget(ProductionCatalog catalog, ProductionPlanSnapshot plan, Guid itemGuid, out UiCommandRejectReason reason)
        {
            // 未解放 → 機械で作れない（手作りだけ） → 目標の数、の順で理由を決める。既にある目標は数に入れない（足しても増えない）
            // Decide the reason in order: locked, not machine-made (hand-craft only), then target count; an existing target never grows the count
            reason = UiCommandRejectReason.ProductionPlanTargetLocked;
            if (!catalog.IsItemUnlocked(itemGuid)) return false;
            reason = UiCommandRejectReason.ProductionPlanTargetNotProducible;
            if (!catalog.CanBeTarget(itemGuid)) return false;
            reason = UiCommandRejectReason.ProductionPlanTargetsFull;
            foreach (var target in plan.Targets) if (target.ItemGuid == itemGuid) return true;
            return plan.Targets.Count < ProductionPlanValidator.MaxTargets;
        }

        public static bool TryAcceptName(string name, out UiCommandRejectReason reason)
        {
            reason = UiCommandRejectReason.ProductionPlanNameTooLong;
            return name.Length <= ProductionPlanValidator.MaxNameLength;
        }

        public static bool TryAcceptNewPlan(int planCount, out UiCommandRejectReason reason)
        {
            reason = UiCommandRejectReason.ProductionPlanTooMany;
            return planCount < ProductionPlanValidator.MaxPlans;
        }
    }
}
