using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    public sealed class ProcessCandidateRow
    {
        public ResolvedProcess Candidate { get; }
        public bool IsSelected { get; }
        public bool IsAutoPick { get; }
        public bool ShowRecipe { get; }
        public IReadOnlyList<(MaterialKey Material, double Amount)> RecipeInputs { get; }
        public IReadOnlyList<(MaterialKey Material, double Amount)> RecipeOutputs { get; }
        public double MachineCount { get; }

        public IReadOnlyList<Guid> FittedModules { get; }

        internal ProcessCandidateRow(ResolvedProcess candidate, bool isSelected, bool isAutoPick, double machineCount, IReadOnlyList<Guid> fittedModules, bool showRecipe)
        {
            Candidate = candidate;
            IsSelected = isSelected;
            IsAutoPick = isAutoPick;
            MachineCount = machineCount;
            FittedModules = fittedModules;
            ShowRecipe = showRecipe;
            if (showRecipe && candidate is RecipeProcess recipe)
            {
                RecipeInputs = recipe.Recipe.InputSlots.Select(input => (input.Material, input.Amount)).ToArray();
                RecipeOutputs = recipe.Recipe.Outputs.Select(output => (output.Material, output.Amount)).ToArray();
            }
            else
            {
                RecipeInputs = Array.Empty<(MaterialKey, double)>();
                RecipeOutputs = Array.Empty<(MaterialKey, double)>();
            }
        }
    }

    /// <summary>
    /// 工程の設定（候補・自動か・終点・モジュールの枠）
    /// Settings of the selected process (candidates, auto or not, endpoint, module slots)
    /// </summary>
    public sealed class StandardProcessSettingsViewModel
    {
        public MaterialKey Material { get; }
        public MaterialKey EquipmentOwner { get; }
        public bool IsAuto { get; }
        public double AutoMachineCount { get; }
        public IReadOnlyList<ProcessCandidateRow> Candidates { get; }
        public ProcessEndpoint Endpoint { get; }
        public int ModuleSlotCount { get; }
        public bool AllowQualityModule { get; }
        public IReadOnlyList<Guid> ModuleItemGuids { get; }
        public IReadOnlyList<Guid> AutoFittedModules { get; }

        internal StandardProcessSettingsViewModel(MaterialKey material, MaterialKey equipmentOwner, bool isAuto, IReadOnlyList<ProcessCandidateRow> candidates, ProcessEndpoint endpoint, int moduleSlotCount, bool allowQualityModule, IReadOnlyList<Guid> moduleItemGuids, IReadOnlyList<Guid> autoFittedModules, double autoMachineCount)
        {
            Material = material;
            EquipmentOwner = equipmentOwner;
            IsAuto = isAuto;
            Candidates = candidates;
            Endpoint = endpoint;
            ModuleSlotCount = moduleSlotCount;
            AllowQualityModule = allowQualityModule;
            ModuleItemGuids = moduleItemGuids;
            AutoFittedModules = autoFittedModules;
            AutoMachineCount = autoMachineCount;
        }
    }
}
