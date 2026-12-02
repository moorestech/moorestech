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
    /// 押した工程の設定の VM を組む
    /// Builds the VM for the selected process's settings
    /// </summary>
    public sealed class ProcessSettingsBuilder
    {
        private ProductionPlanResult _result;
        private ProcessSettingsViewModel _settings;

        public bool TryBuild(PlanContext context, out ProcessSettingsViewModel settings)
        {
            // 同じ計算結果と選択素材ならタブを替えても試算は変わらない
            // Tab changes keep previews valid for the same result and selected material.
            if (_result == context.Result && _settings != null && context.TryGetSelectedProcess(out var selected) && _settings.Material.Equals(selected))
            {
                settings = _settings;
                return true;
            }
            var shown = TryBuildSettings(context, out settings);
            _settings = settings;
            _result = context.Result;
            return shown;
        }

        private static bool TryBuildSettings(PlanContext context, out ProcessSettingsViewModel settings)
        {
            settings = null;
            // silent-ok: 工程を押していない・計画の再計算で消えた / 右の列は設定の区画を隠すだけ
            if (!context.TryGetSelectedProcess(out var material) || !context.Result.TryGetProcess(material, out var current)) return false;

            // 自動の印は ResolveAuto と同じ選択に付ける（循環する候補は先頭でも付かない）
            // The auto mark goes to the same choice as ResolveAuto (a looping candidate never gets it, even when first)
            var setting = context.Plan.GetProcessSetting(material);
            var modules = context.Plan.GetProcessSetting(current.EquipmentOwner).ModuleItemGuids;
            var isAuto = setting.Machine is AutoMachineChoice;
            var autoPick = ProcessResolver.ResolveAuto(context.Catalog, material);
            var candidates = ProcessResolver.ListCandidates(context.Catalog, material);
            var rows = new List<ProcessCandidateRow>();
            foreach (var candidate in candidates)
            {
                // 自動時は自動行だけを選択表示
                // Only the Auto row is selected in automatic mode.
                var isSelected = !isAuto && candidate.SameChoiceAs(current.Process);
                var (count, fitted) = Preview(candidate, ProductionPlanMachineEdit.ManualChoice(candidate));
                rows.Add(new ProcessCandidateRow(candidate, isSelected, candidate.SameChoiceAs(autoPick), count, fitted, candidate is RecipeProcess recipe && 1 < candidates.OfType<RecipeProcess>().Count(other => other.Recipe.Machine.BlockGuid == recipe.Recipe.Machine.BlockGuid)));
            }

            // 表示する枠の数も、候補へ収める枠の数も同じ頭打ちの数（送った列がサーバーで拒否されない）
            // The displayed slot count and the count candidates are fitted to share one cap (the sent list is never rejected by the server)
            var hasMachine = ProcessMachineMath.TryGetMachine(current.Process, out var machine);
            var slots = hasMachine ? ProductionPlanMachineEdit.CappedSlots(machine) : 0;
            var allowQuality = hasMachine && machine.AllowQualityModule;
            var (autoCount, autoFitted) = Preview(autoPick, AutoMachineChoice.Instance);
            settings = new ProcessSettingsViewModel(material, current.EquipmentOwner, isAuto, rows, setting.Endpoint, slots, allowQuality, modules, autoFitted, autoCount);
            return true;

            #region Internal

            (double count, IReadOnlyList<Guid> modules) Preview(ResolvedProcess candidate, PlanMachineChoice choice)
            {
                var preview = ProductionPlanMachineEdit.Apply(context.Catalog, context.Plan, material, current, candidate, choice);
                var result = ProductionPlanCalculator.Calculate(context.Catalog, preview);
                // silent-ok: 候補への切り替えで工程が消えた / 候補の台数は 0 と表示
                if (!result.TryGetProcess(material, out var output)) return (0d, Array.Empty<Guid>());
                return (output.MachineCount, preview.GetProcessSetting(output.EquipmentOwner).ModuleItemGuids);
            }

            #endregion
        }
    }
}
