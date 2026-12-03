using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Commands;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    /// <summary>
    /// 押した再生工程の設定の VM を組む（裁定 2026-12-04「設定と位置を持たせる」）
    /// Builds the VM for the selected regeneration process's settings (ruling 2026-12-04)
    /// </summary>
    public static class RegenerationSettingsBuilder
    {
        public static bool TryBuild(PlanContext context, out RegenerationSettingsViewModel settings)
        {
            settings = null;
            // silent-ok: 再生工程を押していない・再計算で消えた / 右の列は通常の設定を出すか区画を隠す
            if (!context.TryGetSelectedProcessKey(out var selected) || selected is not RegenerationProcessKey key || !context.Result.TryGetProcess(key, out var process)) return false;

            // 枠の数は通常の設定と同じ頭打ち（送った列がサーバーで拒否されない）
            // The slot count shares the standard settings' cap (the sent list is never rejected by the server)
            var hasMachine = ProcessMachineMath.TryGetMachine(process.Process, out var machine);
            var slots = hasMachine ? ProductionPlanMachineEdit.CappedSlots(machine) : 0;
            settings = new RegenerationSettingsViewModel(key, slots, hasMachine && machine.AllowQualityModule, context.Plan.ModulesOf(key));
            return true;
        }
    }
}
