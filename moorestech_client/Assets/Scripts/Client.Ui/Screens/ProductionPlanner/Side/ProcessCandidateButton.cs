using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Client.Ui.Components.Slots;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Side
{
    /// <summary>
    /// 工程の候補 1 つの見た目（押下は ProcessSettingsSection が FormButton で受ける）
    /// Look of one process candidate (presses are taken by the FormButton in ProcessSettingsSection)
    /// </summary>
    internal static class ProcessCandidateButton
    {
        internal static VisualElement Content(ProcessCandidateRow row, ProductionMaterialPresenter materials)
        {
            var content = new VisualElement { pickingMode = PickingMode.Ignore };
            content.AddToClassList("plan-side__candidate-content");
            var machineRow = new VisualElement { pickingMode = PickingMode.Ignore };
            machineRow.AddToClassList("plan-side__candidate-line");
            content.Add(machineRow);
            if (ProcessMachineMath.TryGetMachine(row.Candidate, out var machine))
            {
                var icon = new GameIcon { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("plan-side__candidate-icon");
                icon.SetIcon(materials.MachineIcon(machine), GameIconFallback.IdText);
                machineRow.Add(icon);
                machineRow.Add(Text(materials.MachineName(machine), "plan-side__candidate-name"));
            }
            var details = new VisualElement { pickingMode = PickingMode.Ignore };
            details.AddToClassList("plan-side__candidate-line");
            content.Add(details);
            var count = Text(ProductionNumberText.MachineCount(row.MachineCount, ProcessMachineMath.Ceiling(row.MachineCount)), "plan-side__candidate-count");
            count.AddToClassList(UiTypographyClass.TextBold);
            details.Add(count);
            if (row.IsAutoPick) details.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.AutoBadge), "plan-side__auto-badge"));
            if (row.ShowRecipe)
            {
                var formula = UiText.Join(" → ", new[] { Side(row.RecipeInputs), Side(row.RecipeOutputs) });
                content.Add(Text(formula, "plan-side__candidate-line"));
            }
            return content;

            #region Internal

            UiText Side(IReadOnlyList<(MaterialKey Material, double Amount)> amounts)
            {
                if (amounts.Count == 0) return UiText.FromVerbatim("∅");
                return UiText.Join(" + ", amounts.Select(amount => UiText.Join(" × ", new[]
                {
                    materials.Name(MaterialRefResolver.Resolve(amount.Material)),
                    UiText.FromVerbatim(amount.Amount.ToString("R", CultureInfo.InvariantCulture)),
                })).ToArray());
            }

            #endregion

            #region Internal

            LocalizedLabel Text(UiText text, string className)
            {
                var label = new LocalizedLabel(text) { pickingMode = PickingMode.Ignore };
                label.AddToClassList(className);
                return label;
            }

            #endregion
        }

    }
}
