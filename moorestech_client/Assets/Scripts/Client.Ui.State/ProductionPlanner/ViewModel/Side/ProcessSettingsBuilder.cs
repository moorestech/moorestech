using System;
using System.Collections.Generic;
using System.Linq;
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
    public static class ProcessSettingsBuilder
    {
        public static bool TryBuild(PlanContext context, out ProcessSettingsViewModel settings)
        {
            settings = null;
            // silent-ok: 工程を押していない・計画の再計算で消えた / 右の列は設定の区画を隠すだけ
            if (!context.TryGetSelectedProcess(out var material) || !context.Result.TryGetProcess(material, out var current)) return false;

            // 自動の印は ResolveAuto と同じ選択に付ける（循環する候補は先頭でも付かない）
            // The auto mark goes to the same choice as ResolveAuto (a looping candidate never gets it, even when first)
            var setting = context.Plan.GetProcessSetting(material);
            var isAuto = setting.Machine is AutoMachineChoice;
            var autoPick = ProcessResolver.ResolveAuto(context.Catalog, material);
            var candidates = ProcessResolver.ListCandidates(context.Catalog, material);
            // 現在の計画で自分へ戻す分を除き、全候補で同じ正味量を比較する
            // Compare all candidates against net output after the current process feeds itself
            var selfInput = context.Result.Edges.Where(edge => edge.Kind == PlanEdgeKind.Input && edge.From.Equals(material) && edge.To.Equals(material)).Sum(edge => edge.PerMinute);
            var netOutput = current.ProducedPerMinute - selfInput;
            var rows = new List<ProcessCandidateRow>();
            foreach (var candidate in candidates)
            {
                // 手動のときだけ同じ選択の候補に印（自動のときは「自動」の行に印が付く）
                // Mark the candidate with the same choice only when manual (auto marks the "Auto" row)
                var isSelected = !isAuto && candidate.SameChoiceAs(current.Process);
                var fitted = Fit(candidate);
                rows.Add(new ProcessCandidateRow(candidate, isSelected, candidate.SameChoiceAs(autoPick), CountFor(candidate, fitted), fitted));
            }

            // 表示する枠の数も、候補へ収める枠の数も同じ頭打ちの数（送った列がサーバーで拒否されない）
            // The displayed slot count and the count candidates are fitted to share one cap (the sent list is never rejected by the server)
            var hasMachine = ProcessMachineMath.TryGetMachine(current.Process, out var machine);
            var slots = hasMachine ? CappedSlots(machine) : 0;
            var allowQuality = hasMachine && machine.AllowQualityModule;
            settings = new ProcessSettingsViewModel(material, current, isAuto, rows, setting.Endpoint, slots, allowQuality, setting.ModuleItemGuids, Fit(autoPick));
            return true;

            #region Internal

            IReadOnlyList<Guid> Fit(ResolvedProcess candidate)
            {
                // その候補の機械の枠に今のモジュールを収める（機械が無い候補はモジュールを持たない）
                // Fit the current modules to the candidate's machine (a candidate without a machine holds none)
                return ProcessMachineMath.TryGetMachine(candidate, out var target) ? ProcessMachineMath.FitModules(setting.ModuleItemGuids, CappedSlots(target), target.AllowQualityModule, context.Catalog) : Array.Empty<Guid>();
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
                // 今の工程が出している毎分を、その候補で出すときの台数（グラフの箱と同じ式）
                // Machines this candidate needs for the current per-minute output (same rule as the graph box)
                if (!ProcessMachineMath.TryGetMachine(candidate, out var target)) return 0d;
                var modifiers = ProcessModifiers.From(context.Catalog, target, fitted);
                return ProcessMachineMath.MachineCount(candidate, ProcessMachineMath.RunRateFor(candidate, netOutput, modifiers), modifiers);
            }

            #endregion
        }
    }
}
