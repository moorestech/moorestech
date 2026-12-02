using Client.Ui.Components.Slots;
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
    public static class ProcessCandidateButton
    {
        public static VisualElement Content(ProcessCandidateRow row, ProductionMaterialPresenter materials)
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
            return content;
        }

        private static LocalizedLabel Text(UiText text, string className)
        {
            var label = new LocalizedLabel(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }
    }
}
