using Client.Ui.Components.Controls;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Tables
{
    /// <summary>
    /// 原料表タブ（原料・毎分・取り方）
    /// Raw-material tab (material, per minute, how it is obtained)
    /// </summary>
    public sealed class RawMaterialTabView : IProductionPlannerSection
    {
        private readonly ProductionMaterialPresenter _materials;
        private readonly GameScrollView _rows;

        public RawMaterialTabView(VisualElement host, ProductionMaterialPresenter materials)
        {
            _materials = materials;
            _rows = new GameScrollView("production-planner-raw-rows", GameScrollAxis.Vertical);
            _rows.AddToClassList("plan-table__rows");
            host.Add(_rows);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            // silent-ok: 見えていないタブは描かない / タブを切り替えた Render で描く
            if (tab != ProductionPlannerTab.RawTable) return;
            _rows.contentContainer.Clear();
            foreach (var row in RawMaterialRowsBuilder.Build(context.Result))
            {
                var element = new VisualElement { pickingMode = PickingMode.Ignore };
                element.AddToClassList("plan-raw__row");
                element.AddToClassList("plan-table__row");
                element.Add(ProcessMachineCell.MaterialCell(row.Material, _materials));
                element.Add(ProcessMachineCell.Label(ProductionNumberText.PerMinute(row.PerMinute), "plan-table__per-minute"));
                element.Add(ProcessMachineCell.Create(row.Process, row.Process.MachineCount, _materials));
                _rows.Add(element);
            }
        }
    }
}
