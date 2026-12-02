using System.Globalization;
using Client.Ui.Components.Controls;
using Client.Ui.Foundation.Text;
using Client.Ui.Foundation.Layout;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using Client.Ui.State.Text;
using Client.Localization;
using Mooresmaster.Localization.Generated;
using UniRx;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Tables
{
    /// <summary>
    /// 合算一覧タブ（素材ごと 1 行・右上の「電力も表示」・末尾に合計台数）
    /// Merged list tab (one row per material, "show power" at the top right, total machines at the end)
    /// </summary>
    public sealed class MergedListTabView : IProductionPlannerSection
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly FormButton _showPower;
        private readonly GameScrollView _rows;
        private readonly LocalizedLabel _total;
        private bool _showPowerValue;

        public MergedListTabView(VisualElement host, IProductionPlannerCommands commands, ProductionMaterialPresenter materials)
        {
            _commands = commands;
            _materials = materials;
            var header = new VisualElement();
            header.AddToClassList("plan-table__header");
            _showPower = new FormButton("production-planner-show-power", new UiText(LocalizationKeys.Ui.ProductionPlanner.ShowPower), FormButtonVariant.Subtle);
            _showPower.OnClicked.Subscribe(_ => _commands.SetShowPower(!_showPowerValue));
            header.Add(_showPower);
            host.Add(header);
            _rows = new GameScrollView("production-planner-merged-rows", GameScrollAxis.Vertical);
            _rows.AddToClassList("plan-table__rows");
            host.Add(_rows);
            _total = ProcessMachineCell.Label(UiText.Empty, "plan-table__total");
            _total.name = "production-planner-merged-total";
            host.Add(_total);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            // silent-ok: 見えていないタブは描かない / タブを切り替えた Render で描く
            if (tab != ProductionPlannerTab.MergedList) return;
            _showPowerValue = context.ShowPower;
            _showPower.SetVariant(context.ShowPower ? FormButtonVariant.Filled : FormButtonVariant.Subtle);

            // 素材ごとの行: 素材のアイコンと名前（大）・機械のアイコンと台数（大）・毎分（小）・電力（切替）
            // Per-material rows: material icon and name (large), machine icon and count (large), per minute (small), power (toggle)
            var rows = MergedListRowsBuilder.Build(context.Result);
            _rows.contentContainer.Clear();
            foreach (var row in rows)
            {
                var element = new VisualElement();
                element.AddToClassList("plan-table__row");
                var material = row.Material;
                element.RegisterCallback<ClickEvent>(_ => _commands.SelectProcess(material));
                element.Add(ProcessMachineCell.MaterialCell(material, _materials));
                element.Add(ProcessMachineCell.Create(row.Process, row.Process.MachineCount, _materials));
                var rates = new VisualElement { pickingMode = PickingMode.Ignore };
                rates.Add(ProcessMachineCell.Label(ProductionNumberText.PerMinute(row.Process.ProducedPerMinute + row.ReceivedByproductPerMinute), "plan-table__per-minute"));
                if (row.ReceivedByproductPerMinute > 0d)
                {
                    rates.Add(ProcessMachineCell.Label(ProductionNumberText.ReceivedByproductPerMinute(row.ReceivedByproductPerMinute), "plan-table__per-minute"));
                }
                element.Add(rates);
                var power = ProcessMachineCell.Label(ProductionPowerText.Of(row.Process.Power), "plan-table__power");
                UiDisplay.SetShown(power, context.ShowPower);
                element.Add(power);
                _rows.Add(element);
            }
            _total.SetText(new UiText(LocalizationKeys.Ui.ProductionPlanner.TotalMachines, new[] { new LocalizationTextParam("count", MergedListRowsBuilder.TotalMachines(rows).ToString(CultureInfo.InvariantCulture)) }));
        }
    }
}
