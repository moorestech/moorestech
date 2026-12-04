using Client.Localization;
using Client.Ui.Components.Controls;
using Client.Ui.Foundation.Text.WrapSafe;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Tables
{
    /// <summary>
    /// ツリータブ（L 字の線と字下げ。行は使い先ごと）
    /// Tree tab (L-lines and indentation; one row per consumer)
    /// </summary>
    public sealed class PlanTreeTabView : IProductionPlannerSection
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly ScrollView _rows;
        private bool _wasTruncated;

        public PlanTreeTabView(VisualElement host, IProductionPlannerCommands commands, ProductionMaterialPresenter materials)
        {
            _commands = commands;
            _materials = materials;
            _rows = new ScrollView(ScrollViewMode.VerticalAndHorizontal) { name = "production-planner-tree-rows" };
            _rows.AddToClassList("plan-table__rows");
            host.Add(_rows);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            // silent-ok: 見えていないタブは描かない / タブを切り替えた Render で描く
            if (tab != ProductionPlannerTab.Tree) return;
            _rows.contentContainer.Clear();
            var rows = PlanTreeBuilder.Build(context.Result, context.Plan.Targets, out var truncated);
            foreach (var row in rows) _rows.Add(CreateRow(row));

            // 上限の理由は末尾に出し、同じ打ち切りのログを連続して出さない
            // Explain the limit at the end and avoid logging consecutive truncations
            if (truncated)
            {
                var parameters = new[] { new LocalizationTextParam("count", PlanTreeBuilder.MaxRows.ToString(System.Globalization.CultureInfo.InvariantCulture)) };
                _rows.Add(ProcessMachineCell.Label(new UiText(LocalizationKeys.Ui.ProductionPlanner.TreeTruncated, parameters), "plan-table__notice"));
                if (!_wasTruncated) Debug.LogWarning($"[ProductionPlanner] tree truncated at {PlanTreeBuilder.MaxRows} rows");
            }
            _wasTruncated = truncated;

            #region Internal

            VisualElement CreateRow(PlanTreeRow row)
            {
                var element = new VisualElement();
                element.AddToClassList("plan-tree__row");
                element.RegisterCallback<ClickEvent>(_ => _commands.SelectProcess(row.Process.Key));

                // 祖先ごとの縦線と、自分の枝（├ か └）
                // A vertical line per ancestor, then this row's branch (├ or └)
                for (var i = 1; i < row.AncestorHasNext.Count; i++) element.Add(Guide(row.AncestorHasNext[i] ? "│" : string.Empty));
                if (0 < row.Depth) element.Add(Guide(row.HasNextSibling ? "├" : "└"));

                var item = new VisualElement { pickingMode = PickingMode.Ignore };
                item.AddToClassList("plan-tree__item");
                item.Add(ProcessMachineCell.MaterialCell(row.Material, _materials));
                if (!row.IsRecycled && !row.IsAncestorReference) item.Add(ProcessMachineCell.Create(row.Process, row.MachineCount, _materials));
                item.Add(ProcessMachineCell.Label(ProductionNumberText.PerMinute(row.PerMinute), "plan-table__per-minute"));
                if (row.Process.IsRegeneration) item.Add(ProcessMachineCell.Label(new UiText(LocalizationKeys.Ui.ProductionPlanner.Recycled), "plan-table__per-minute"));
                if (row.IsByproductSource) item.Add(ProcessMachineCell.Label(new UiText(LocalizationKeys.Ui.ProductionPlanner.ByproductSource), "plan-table__per-minute"));
                if (row.IsCycle) item.Add(ProcessMachineCell.Label(new UiText(LocalizationKeys.Ui.ProductionPlanner.Cycle), "plan-table__per-minute"));
                element.Add(item);
                return element;
            }

            VisualElement Guide(string glyph)
            {
                var guide = new WrapSafeLabel(glyph) { pickingMode = PickingMode.Ignore };
                guide.AddToClassList("plan-tree__guide");
                return guide;
            }

            #endregion
        }
    }
}
