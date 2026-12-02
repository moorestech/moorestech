using System;
using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Game.ProductionPlan;
using UnityEngine;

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
                // 手動のときだけ同じ選択の候補に印（自動のときは「自動」の行に印が付く）
                // Mark the candidate with the same choice only when manual (auto marks the "Auto" row)
                var isSelected = !isAuto && candidate.SameChoiceAs(current.Process);
                var fitted = Fit(candidate);
                rows.Add(new ProcessCandidateRow(candidate, isSelected, candidate.SameChoiceAs(autoPick), CountFor(candidate, fitted), fitted, candidate is RecipeProcess recipe && 1 < candidates.OfType<RecipeProcess>().Count(other => other.Recipe.Machine.BlockGuid == recipe.Recipe.Machine.BlockGuid)));
            }

            // 表示する枠の数も、候補へ収める枠の数も同じ頭打ちの数（送った列がサーバーで拒否されない）
            // The displayed slot count and the count candidates are fitted to share one cap (the sent list is never rejected by the server)
            var hasMachine = ProcessMachineMath.TryGetMachine(current.Process, out var machine);
            var slots = hasMachine ? CappedSlots(machine) : 0;
            var allowQuality = hasMachine && machine.AllowQualityModule;
            settings = new ProcessSettingsViewModel(material, current.EquipmentOwner, isAuto, rows, setting.Endpoint, slots, allowQuality, modules, Fit(autoPick), CountForAuto());
            return true;

            #region Internal

            IReadOnlyList<Guid> Fit(ResolvedProcess candidate)
            {
                // その候補の機械の枠に今のモジュールを収める（機械が無い候補はモジュールを持たない）
                // Fit the current modules to the candidate's machine (a candidate without a machine holds none)
                return ProcessMachineMath.TryGetMachine(candidate, out var target) ? ProcessMachineMath.FitModules(modules, CappedSlots(target), target.AllowQualityModule, context.Catalog) : Array.Empty<Guid>();
            }

            int CappedSlots(ProductionMachine target)
            {
                // 枠の数はサーバーの上限で頭打ち（超える機械はマスタ側の問題なのでログへ）
                // Cap the slot count at the server limit (a machine above it is a master issue, so log it)
                if (target.ModuleSlotCount <= ProductionPlanValidator.MaxModulesPerProcess) return target.ModuleSlotCount;
                Debug.LogWarning($"[ProcessSettingsBuilder] machine {target.BlockGuid} has {target.ModuleSlotCount} module slots; capped at {ProductionPlanValidator.MaxModulesPerProcess} (server limit)");
                return ProductionPlanValidator.MaxModulesPerProcess;
            }

            double CountFor(ResolvedProcess candidate, IReadOnlyList<Guid> fitted)
            {
                var choice = candidate switch
                {
                    RecipeProcess recipe => (PlanMachineChoice)new ManualRecipeChoice(recipe.Recipe.RecipeGuid),
                    SourceProcess source => new ManualSourceChoice(source.Source.Machine.BlockGuid),
                    _ => AutoMachineChoice.Instance,
                };
                return CountPlan(choice, fitted);
            }

            double CountForAuto() => CountPlan(AutoMachineChoice.Instance, Fit(autoPick));

            double CountPlan(PlanMachineChoice choice, IReadOnlyList<Guid> fitted)
            {
                var preview = ProductionPlanEditing.SetProcessSetting(context.Plan, new PlanProcessSetting(material, choice, fitted, ProcessEndpoint.Produce));
                var result = ProductionPlanCalculator.Calculate(context.Catalog, preview);
                // silent-ok: 候補へ切り替えて需要も産出も消えた素材には設備が要らない / 候補に0台と表示する
                if (!result.TryGetProcess(material, out var output)) return 0d;
                return output.MachineCount;
            }

            #endregion
        }
    }
}
