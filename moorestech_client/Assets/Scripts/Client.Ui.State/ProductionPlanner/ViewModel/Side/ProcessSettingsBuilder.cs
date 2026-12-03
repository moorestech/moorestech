using System;
using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    /// <summary>
    /// 工程の設定の VM を組む
    /// Builds the VM for the selected process's settings
    /// </summary>
    public sealed class ProcessSettingsBuilder
    {
        private ProductionPlanResult _result;
        private StandardProcessSettingsViewModel _settings;

        public bool TryBuildStandard(PlanContext context, out StandardProcessSettingsViewModel settings)
        {
            // 同じ計算結果と選択素材ならタブを替えても試算は変わらない
            // Tab changes keep previews valid for the same result and selected material.
            if (_result == context.Result && _settings != null && context.TryGetSelectedProcessKey(out var selected) && selected is StandardProcessKey standard && _settings.Material.Equals(standard.Material))
            {
                settings = _settings;
                return true;
            }
            var shown = TryBuildStandardSettings(context, out settings);
            _settings = settings;
            _result = context.Result;
            return shown;
        }

        public static bool TryBuildRegeneration(PlanContext context, out RegenerationSettingsViewModel settings)
        {
            settings = null;
            // silent-ok: 再生工程を押していない・再計算で消えた / 右の列は通常の設定を出すか区画を隠す
            if (!context.TryGetSelectedProcessKey(out var selected) || selected is not RegenerationProcessKey key || !context.Result.TryGetProcess(key, out var process)) return false;

            // 枠の数は通常の設定と同じ頭打ち（送った列がサーバーで拒否されない）
            // The slot count shares the standard settings' cap (the sent list is never rejected by the server)
            var (slots, allowQuality) = ModuleSlotOptions(process.Process);
            settings = new RegenerationSettingsViewModel(key, slots, allowQuality, context.Plan.ModulesOf(key));
            return true;
        }

        private static bool TryBuildStandardSettings(PlanContext context, out StandardProcessSettingsViewModel settings)
        {
            settings = null;
            // silent-ok: 通常工程を押していない・再計算で消えた / 右の列は再生の設定を出すか区画を隠す
            if (!context.TryGetSelectedProcessKey(out var selected) || selected is not StandardProcessKey standard || !context.Result.TryGetProcess(standard, out var current)) return false;
            var material = standard.Material;

            // 自動の印は ResolveAuto と同じ選択に付ける（循環する候補は先頭でも付かない）
            // The auto mark goes to the same choice as ResolveAuto (a looping candidate never gets it, even when first)
            var setting = context.Plan.GetStandardProcessSetting(material);
            var modules = context.Plan.ModulesOf(current.ModuleOwner);
            var isAuto = setting.Machine is AutoMachineChoice;
            var autoPick = ProcessResolver.ResolveAuto(context.Catalog, material);
            var candidates = ProcessResolver.ListCandidates(context.Catalog, material);
            var rows = new List<ProcessCandidateRow>();
            foreach (var candidate in candidates)
            {
                // 自動時は自動行だけを選択表示
                // Only the Auto row is selected in automatic mode.
                var isSelected = !isAuto && candidate.SameChoiceAs(current.Process);
                var (count, fitted) = Preview(candidate, ProductionPlanMachineEdit.StandardManualChoice(candidate));
                rows.Add(new ProcessCandidateRow(candidate, isSelected, candidate.SameChoiceAs(autoPick), count, fitted, candidate is RecipeProcess recipe && 1 < candidates.OfType<RecipeProcess>().Count(other => other.Recipe.Machine.BlockGuid == recipe.Recipe.Machine.BlockGuid)));
            }

            // 表示する枠の数も、候補へ収める枠の数も同じ頭打ちの数（送った列がサーバーで拒否されない）
            // The displayed slot count and the count candidates are fitted to share one cap (the sent list is never rejected by the server)
            var (slots, allowQuality) = ModuleSlotOptions(current.Process);
            var (autoCount, autoFitted) = Preview(autoPick, AutoMachineChoice.Instance);
            settings = new StandardProcessSettingsViewModel(material, current.ModuleOwner.Material, isAuto, rows, setting.Endpoint, slots, allowQuality, modules, autoFitted, autoCount);
            return true;

            #region Internal

            (double count, IReadOnlyList<Guid> modules) Preview(ResolvedProcess candidate, PlanMachineChoice choice)
            {
                var preview = ProductionPlanMachineEdit.ApplyStandardChoice(context.Catalog, context.Plan, material, current, candidate, choice);
                var result = ProductionPlanCalculator.Calculate(context.Catalog, preview);
                // silent-ok: 候補への切り替えで工程が消えた / 候補の台数は 0 と表示
                if (!result.TryGetProcess(material, out var output)) return (0d, Array.Empty<Guid>());
                return (output.MachineCount, preview.ModulesOf(output.ModuleOwner));
            }

            #endregion
        }
        private static (int slots, bool allowQuality) ModuleSlotOptions(ResolvedProcess process) =>
            ProcessMachineMath.TryGetMachine(process, out var machine)
                ? (ProductionPlanMachineEdit.CappedSlots(machine), machine.AllowQualityModule)
                : (0, false);

    }
}
