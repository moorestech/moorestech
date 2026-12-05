using System.Collections.Generic;
using Client.Ui.Components.Controls;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.Foundation.Text.WrapSafe;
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
    internal sealed class ProductionPlannerTopBar : VisualElement
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly IUiOsCursor _osCursor;
        private readonly FormButton _planSelector;
        private bool _listOpen;
        private IReadOnlyList<PlanListEntry> _plans;
        internal GameScrollView PlanList { get; }
        private readonly ModeSwitch<ProductionPlannerTab> _tabs;
        private readonly VisualElement _planActions;
        private readonly CompositeDisposable _planSubscriptions = new();

        internal ProductionPlannerTopBar(IProductionPlannerCommands commands, IUiOsCursor osCursor)
        {
            _commands = commands;
            _osCursor = osCursor;
            AddToClassList("production-planner__top-bar");

            // 計画選択・新規作成・改名・削除
            // Select, create, rename or delete a plan.
            _planSelector = new FormButton("production-planner-plan-select", UiText.FromVerbatim(string.Empty), FormButtonVariant.Subtle);
            _planSelector.AddToClassList("production-planner__plan-selector");
            _planSelector.SetLabelEllipsis(true);
            var arrow = new WrapSafeLabel("▼") { pickingMode = PickingMode.Ignore };
            arrow.AddToClassList(UiTypographyClass.TextDimmed);
            _planSelector.Add(arrow);
            _planSelector.OnClicked.Subscribe(_ => SetListOpen(!_listOpen));
            Add(_planSelector);
            PlanList = new GameScrollView("production-planner-plans", GameScrollAxis.Vertical);
            PlanList.AddToClassList("production-planner__plans");
            SetListOpen(false);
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

            #region Internal

            PanelActionButton ActionButton(string testid, LocalizationKey label)
            {
                return new PanelActionButton(testid, new UiText(label), _osCursor);
            }

            #endregion
        }

        internal void Render(ProductionPlannerViewModel vm)
        {
            _plans = vm.Plans;
            UiDisplay.SetShown(_planSelector, 0 < _plans.Count);
            if (_plans.Count == 0) SetListOpen(false);
            foreach (var plan in _plans)
                if (plan.IsSelected) _planSelector.SetLabel(UiText.FromVerbatim(UiText.EscapeLiteral(plan.Name)));
            if (_listOpen) RebuildList();
            UiDisplay.SetShown(_planActions, vm.Plan is PlanContext);
            _tabs.SetSelected(vm.Tab);
        }

        private void RebuildList()
        {
            _planSubscriptions.Clear();
            PlanList.Clear();
            foreach (var plan in _plans)
            {
                var button = new FormButton($"production-planner-plan-{plan.PlanGuid}", UiText.FromVerbatim(UiText.EscapeLiteral(plan.Name)), plan.IsSelected ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
                var planGuid = plan.PlanGuid;
                _planSubscriptions.Add(button.OnClicked.Subscribe(_ =>
                {
                    SetListOpen(false);
                    _commands.SelectPlan(planGuid);
                }));
                PlanList.Add(button);
            }
        }

        internal void ClosePlanList() => SetListOpen(false);

        private void SetListOpen(bool open)
        {
            _listOpen = open;
            if (open) RebuildList();
            else
            {
                _planSubscriptions.Clear();
                PlanList.Clear();
            }
            UiDisplay.SetShown(PlanList, open);
        }

    }
}
