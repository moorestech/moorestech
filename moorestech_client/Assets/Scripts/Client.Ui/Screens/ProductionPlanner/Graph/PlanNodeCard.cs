using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Icons;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Graph;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Graph
{
    /// <summary>
    /// 工程の箱（機械のアイコン・台数・機械名・素材のアイコンと名前・毎分・供給/未解放/余剰）。押下は NodeGraphView へ渡す
    /// Process box (machine icon, count, machine name, material icon and name, per minute, supplied/locked/surplus); passes presses through to NodeGraphView
    /// </summary>
    internal static class PlanNodeCard
    {
        internal static VisualElement Create(PlanGraphNodeViewModel node, ProductionMaterialPresenter materials)
        {
            var card = new VisualElement { name = $"plan-node-{node.Key}", pickingMode = PickingMode.Position };
            card.AddToClassList("plan-node-card");
            card.EnableInClassList("plan-node-card--selected", node.IsSelected);
            card.EnableInClassList("plan-node-card--target", node.Result.IsTarget);

            // 1 行目: 機械のアイコンと台数（大）
            // Row 1: machine icon and count (large)
            var head = Row("plan-node-card__head");
            if (ProcessMachineMath.TryGetMachine(node.Result.Process, out var machine))
            {
                head.Add(Icon(materials.MachineIcon(machine)));
                head.Add(Text(ProductionNumberText.MachineCount(node.Result.MachineCount, node.Result.MachineCountCeiling), "plan-node-card__count"));
            }
            else if (node.Result.Process is SuppliedProcess)
            {
                head.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.Supplied, new[] { new Client.Localization.LocalizationTextParam("value", ProductionNumberText.Decimal(node.Result.ProducedPerMinute)) }), "plan-node-card__count"));
            }
            else
            {
                head.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.Locked), "plan-node-card__count"));
            }
            card.Add(head);
            if (machine != null) card.Add(Text(materials.MachineName(machine), "plan-node-card__machine-name"));

            // 2 行目: 素材のアイコンと名前（大）、3 行目: 毎分（小）と余剰
            // Row 2: material icon and name (large); row 3: per minute (small) and surplus
            var display = MaterialRefResolver.Resolve(node.Material);
            var name = Row("plan-node-card__material");
            if (materials.TryIcon(display, out var icon)) name.Add(Icon(icon));
            name.Add(Text(materials.Name(display), "plan-node-card__name"));
            card.Add(name);
            card.Add(Text(ProductionNumberText.PerMinute(node.Result.ProducedPerMinute + node.ReceivedByproductPerMinute), "plan-node-card__per-minute"));
            if (0d < node.ReceivedByproductPerMinute)
            {
                card.Add(Text(ProductionNumberText.ReceivedByproductPerMinute(node.ReceivedByproductPerMinute), "plan-node-card__per-minute"));
            }
            if (0d < node.Result.SurplusPerMinute) card.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.Surplus, new[] { new Client.Localization.LocalizationTextParam("value", ProductionNumberText.Decimal(node.Result.SurplusPerMinute)) }), "plan-node-card__surplus"));
            return card;

            #region Internal

            VisualElement Row(string className)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList(className);
                return row;
            }

            GameIcon Icon(UiIcon icon)
            {
                var element = new GameIcon { pickingMode = PickingMode.Ignore };
                element.AddToClassList("plan-node-card__icon");
                element.SetIcon(icon, GameIconFallback.IdText);
                return element;
            }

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
