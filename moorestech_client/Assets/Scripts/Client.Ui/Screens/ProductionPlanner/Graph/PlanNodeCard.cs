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
    /// 機械・台数と素材・毎分量／供給・未解放・余剰を表示／押下はグラフが処理
    /// Show machines, counts, materials and rates / Mark supply, locked and surplus states / Graph handles pointer input.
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

            // 同じ素材の通常工程と見分けられるよう札を付ける
            // Distinguish a regeneration process from the standard process for the same material.
            if (node.Result.IsRegeneration) card.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.Recycled), "plan-node-card__recycled"));

            // 素材は大きく、毎分量と余剰は下段
            // Emphasize material and show rate and surplus below.
            var display = MaterialRefResolver.Resolve(node.Material);
            var name = Row("plan-node-card__material");
            if (materials.TryIcon(display, out var icon)) name.Add(Icon(icon));
            name.Add(Text(materials.Name(display), "plan-node-card__name"));
            card.Add(name);
            card.Add(Text(ProductionNumberText.PerMinute(node.AvailablePerMinute), "plan-node-card__per-minute"));
            if (0d < node.ReceivedByproductPerMinute)
            {
                card.Add(Text(ProductionNumberText.ReceivedByproductPerMinute(node.ReceivedByproductPerMinute), "plan-node-card__per-minute"));
            }
            if (0d < node.Result.SurplusPerMinute) card.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.Surplus, new[] { new Client.Localization.LocalizationTextParam("value", ProductionNumberText.Decimal(node.Result.SurplusPerMinute)) }), "plan-node-card__surplus"));
            if (node.Result.IsAutoCycleFallback)
            {
                card.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.AutomaticCycleFallback), "plan-node-card__cycle"));
            }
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
