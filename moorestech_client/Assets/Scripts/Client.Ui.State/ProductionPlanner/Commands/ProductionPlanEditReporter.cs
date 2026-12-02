using Client.Game.InGame.ProductionPlan;
using Client.Ui.State.Commands;
using Client.Ui.State.Toast;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 計画の編集結果を UiCommandResult にしてトーストへ出す
    /// Turns plan edit outcomes into UiCommandResult and reports them as toasts
    /// </summary>
    internal static class ProductionPlanEditReporter
    {
        internal static bool Report(IUiCommandResultToaster toaster, string commandName, ProductionPlanEditOutcome outcome)
        {
            if (outcome == ProductionPlanEditOutcome.Success)
            {
                toaster.Report(commandName, UiCommandAccepted.Instance);
                return true;
            }
            var reason = outcome switch
            {
                ProductionPlanEditOutcome.NotFound => UiCommandRejectReason.ProductionPlanNotFound,
                ProductionPlanEditOutcome.TooManyPlans => UiCommandRejectReason.ProductionPlanTooMany,
                ProductionPlanEditOutcome.RequestFailed => UiCommandRejectReason.ProductionPlanRequestFailed,
                _ => UiCommandRejectReason.ProductionPlanInvalid,
            };
            Debug.LogWarning($"[{commandName}] rejected: {outcome}");
            toaster.Report(commandName, UiCommandRejected.Of(reason));
            return false;
        }
    }
}
