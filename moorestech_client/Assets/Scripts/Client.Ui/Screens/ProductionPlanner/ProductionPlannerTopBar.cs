using System.Collections.Generic;
using Client.Ui.Components.Controls;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UniRx;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 上の帯（計画の選択と操作・タブ・閉じる案内）
    /// Top bar (plan selection and actions, tabs, close hint)
    /// </summary>
    public sealed class ProductionPlannerTopBar : VisualElement
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly IUiOsCursor _osCursor;
        private readonly VisualElement _planHost;
        private readonly ModeSwitch<ProductionPlannerTab> _tabs;
        private readonly VisualElement _planActions;
        private readonly CompositeDisposable _planSubscriptions = new();

        public ProductionPlannerTopBar(IProductionPlannerCommands commands, IUiOsCursor osCursor)
        {
            _commands = commands;
            _osCursor = osCursor;
            AddToClassList("production-planner__top-bar");

            // 計画の切り替え（計画ごとのボタン）と新規・名前変更・削除
            // Plan switch (one button per plan) plus create, rename and delete
            _planHost = new VisualElement { name = "production-planner-plans" };
            _planHost.AddToClassList("production-planner__plans");
            Add(_planHost);
            _planActions = new VisualElement();
            _planActions.AddToClassList("production-planner__plan-actions");
            var rename = ActionButton("production-planner-plan-rename", LocalizationKeys.Ui.ProductionPlanner.Rename);
            rename.OnClicked.Subscribe(_ => commands.RenameSelectedPlan());
            var delete = ActionButton("production-planner-plan-delete", LocalizationKeys.Ui.ProductionPlanner.Delete);
            delete.OnClicked.Subscribe(_ => commands.DeleteSelectedPlan());
            var create = ActionButton("production-planner-plan-new", LocalizationKeys.Ui.ProductionPlanner.NewPlan);
            create.OnClicked.Subscribe(_ => commands.CreatePlan());
            _planActions.Add(rename);
            _planActions.Add(delete);
            Add(create);
            Add(_planActions);

            // タブ
            // Tabs
            _tabs = new ModeSwitch<ProductionPlannerTab>("production-planner-tabs", ModeSwitchOrientation.Horizontal, ModeSwitchRole.Tablist, new[]
            {
                new ModeSwitchOption<ProductionPlannerTab>("production-planner-tab-graph", ProductionPlannerTab.Graph, new UiText(LocalizationKeys.Ui.ProductionPlanner.TabGraph)),
                new ModeSwitchOption<ProductionPlannerTab>("production-planner-tab-merged", ProductionPlannerTab.MergedList, new UiText(LocalizationKeys.Ui.ProductionPlanner.TabMergedList)),
                new ModeSwitchOption<ProductionPlannerTab>("production-planner-tab-tree", ProductionPlannerTab.Tree, new UiText(LocalizationKeys.Ui.ProductionPlanner.TabTree)),
                new ModeSwitchOption<ProductionPlannerTab>("production-planner-tab-raw", ProductionPlannerTab.RawTable, new UiText(LocalizationKeys.Ui.ProductionPlanner.TabRawTable)),
            }, osCursor);
            _tabs.AddToClassList("production-planner__tabs");
            _tabs.OnOptionSelected.Subscribe(commands.SelectTab);
            Add(_tabs);

            var closeHint = new LocalizedLabel(new UiText(LocalizationKeys.Ui.ProductionPlanner.CloseHint));
            closeHint.AddToClassList(UiTypographyClass.TextSm);
            closeHint.AddToClassList(UiTypographyClass.TextDimmed);
            closeHint.AddToClassList("production-planner__close-hint");
            Add(closeHint);
        }

        public void Render(ProductionPlannerViewModel vm)
        {
            // 計画のボタンは一覧が変わるたびに作り直す（計画は数件）
            // Plan buttons are rebuilt whenever the list changes (a handful of plans)
            _planSubscriptions.Clear();
            _planHost.Clear();
            foreach (var plan in vm.Plans)
            {
                var button = new FormButton($"production-planner-plan-{plan.PlanGuid}", UiText.FromVerbatim(plan.Name), plan.IsSelected ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
                var planGuid = plan.PlanGuid;
                _planSubscriptions.Add(button.OnClicked.Subscribe(_ => _commands.SelectPlan(planGuid)));
                _planHost.Add(button);
            }
            UiDisplay.SetShown(_planActions, vm.Plan is PlanReadyState);
            _tabs.SetSelected(vm.Tab);
        }

        private PanelActionButton ActionButton(string testid, LocalizationKey label)
        {
            return new PanelActionButton(testid, new UiText(label), _osCursor);
        }
    }
}
