using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    public sealed class ProcessCandidateRow
    {
        public ResolvedProcess Candidate { get; }
        public bool IsSelected { get; }
        public bool IsAutoPick { get; }
        public double MachineCount { get; }

        public IReadOnlyList<Guid> FittedModules { get; }

        public ProcessCandidateRow(ResolvedProcess candidate, bool isSelected, bool isAutoPick, double machineCount, IReadOnlyList<Guid> fittedModules)
        {
            Candidate = candidate;
            IsSelected = isSelected;
            IsAutoPick = isAutoPick;
            MachineCount = machineCount;
            FittedModules = fittedModules;
        }
    }

    /// <summary>
    /// 押した工程の設定（候補・自動か・終点・モジュールの枠）
    /// Settings of the selected process (candidates, auto or not, endpoint, module slots)
    /// </summary>
    public sealed class ProcessSettingsViewModel
    {
        public MaterialKey Material { get; }
        public ProcessResult Current { get; }
        public bool IsAuto { get; }
        public IReadOnlyList<ProcessCandidateRow> Candidates { get; }
        public ProcessEndpoint Endpoint { get; }
        public int ModuleSlotCount { get; }
        public bool AllowQualityModule { get; }
        public IReadOnlyList<Guid> ModuleItemGuids { get; }
        public IReadOnlyList<Guid> AutoFittedModules { get; }

        public ProcessSettingsViewModel(MaterialKey material, ProcessResult current, bool isAuto, IReadOnlyList<ProcessCandidateRow> candidates, ProcessEndpoint endpoint, int moduleSlotCount, bool allowQualityModule, IReadOnlyList<Guid> moduleItemGuids, IReadOnlyList<Guid> autoFittedModules)
        {
            Material = material;
            Current = current;
            IsAuto = isAuto;
            Candidates = candidates;
            Endpoint = endpoint;
            ModuleSlotCount = moduleSlotCount;
            AllowQualityModule = allowQualityModule;
            ModuleItemGuids = moduleItemGuids;
            AutoFittedModules = autoFittedModules;
        }
    }
}
