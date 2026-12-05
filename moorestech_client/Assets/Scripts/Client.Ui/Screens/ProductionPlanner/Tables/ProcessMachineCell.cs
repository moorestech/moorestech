using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Tables
{
    /// <summary>
    /// 表の「機械のアイコン＋台数」の欄（機械名の字は出さない）
    /// Table cell with the machine icon and count (no machine name text)
    /// </summary>
    internal static class ProcessMachineCell
    {
        public static VisualElement Create(ProcessResult process, double machineCount, ProductionMaterialPresenter materials)
        {
            var cell = new VisualElement { pickingMode = PickingMode.Ignore };
            cell.AddToClassList("plan-table__machine");
            if (!ProcessMachineMath.TryGetMachine(process.Process, out var machine))
            {
                // 供給・未解放は機械が無いので文言だけ
                // Supplied and locked have no machine, so only a label
                var key = process.Process is SuppliedProcess ? LocalizationKeys.Ui.ProductionPlanner.SuppliedShort : LocalizationKeys.Ui.ProductionPlanner.Locked;
                cell.Add(Label(new UiText(key), "plan-table__count"));
                return cell;
            }
            var icon = new GameIcon();
            icon.AddToClassList("plan-table__machine-icon");
            icon.SetIcon(materials.MachineIcon(machine), GameIconFallback.None);
            cell.Add(icon);
            cell.Add(Label(ProductionNumberText.MachineCount(machineCount, ProcessMachineMath.Ceiling(machineCount)), "plan-table__count"));
            return cell;
        }

        // 素材のアイコンと名前（大）。3 つのタブで共用
        // Material icon and name (large), shared by the three tabs
        public static VisualElement MaterialCell(MaterialKey material, ProductionMaterialPresenter materials)
        {
            var cell = new VisualElement { pickingMode = PickingMode.Ignore };
            cell.AddToClassList("plan-table__material");
            var display = MaterialRefResolver.Resolve(material);
            if (materials.TryIcon(display, out var icon))
            {
                var iconElement = new GameIcon();
                iconElement.AddToClassList("plan-table__material-icon");
                iconElement.SetIcon(icon, GameIconFallback.IdText);
                cell.Add(iconElement);
            }
            cell.Add(Label(materials.Name(display), "plan-table__name"));
            return cell;
        }

        public static LocalizedLabel Label(UiText text, string className)
        {
            var label = new LocalizedLabel(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            if (className is "plan-table__count" or "plan-table__name" or "plan-table__total")
            {
                label.AddToClassList(UiTypographyClass.TextBold);
            }
            return label;
        }
    }
}
