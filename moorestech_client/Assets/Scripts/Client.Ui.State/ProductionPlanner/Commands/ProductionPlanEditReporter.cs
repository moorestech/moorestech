using Client.Game.InGame.ProductionPlan;
using Client.Ui.State.Commands;
using Client.Ui.State.Toast;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 編集結果をトーストで通知
    /// Report edit outcomes as toasts.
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
                ProductionPlanEditOutcome.ProcessesFull => UiCommandRejectReason.ProductionPlanProcessesFull,
                ProductionPlanEditOutcome.NodePositionsFull => UiCommandRejectReason.ProductionPlanNodePositionsFull,
                ProductionPlanEditOutcome.AlreadyExists => UiCommandRejectReason.ProductionPlanAlreadyExists,
                _ => UiCommandRejectReason.ProductionPlanInvalid,
            };
            Debug.LogWarning($"[{commandName}] rejected: {outcome}");
            toaster.Report(commandName, UiCommandRejected.Of(reason));
            return false;
        }
    }
}
