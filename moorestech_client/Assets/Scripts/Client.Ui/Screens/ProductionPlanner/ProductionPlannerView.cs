using System.Collections.Generic;
using Client.Ui.Components.Panels;
using Client.Ui.Components.Controls;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 生産計画画面（舞台いっぱい。上の帯・左のタブの中身・右の列）
    /// Production planner screen (full stage: top bar, tab content on the left, side column on the right)
    /// </summary>
    public sealed class ProductionPlannerView : VisualElement
    {
        private readonly ProductionPlannerTopBar _topBar;
        private readonly Dictionary<ProductionPlannerTab, VisualElement> _tabContents = new();
        private readonly LocalizedLabel _notConverged;
        private readonly LocalizedLabel _noPlan;
        private readonly VisualElement _body;
        private readonly List<IProductionPlannerSection> _sections = new();

        public VisualElement SideColumn { get; }
        public VisualElement GraphFooter { get; }

        public ProductionPlannerView(IProductionPlannerCommands commands, ProductionMaterialPresenter materials, IUiOsCursor osCursor)
        {
            name = "production-planner";
            AddToClassList("production-planner");
            pickingMode = PickingMode.Ignore;

            var panel = new GamePanel("production-planner-panel", GamePanelFrame.Default);
            panel.AddToClassList("production-planner__panel");
            panel.SetTitle(new UiText(LocalizationKeys.Ui.ProductionPlanner.Title));
            _topBar = new ProductionPlannerTopBar(commands, osCursor);
            panel.Add(_topBar);
            panel.Add(_topBar.PlanList);

            // 計画が無いときの案内
            // Guidance when there is no plan
            _noPlan = new LocalizedLabel(new UiText(LocalizationKeys.Ui.ProductionPlanner.NoPlan)) { name = "production-planner-no-plan" };
            _noPlan.AddToClassList(UiTypographyClass.TextDimmed);
            _noPlan.AddToClassList("production-planner__no-plan");
            panel.Add(_noPlan);
            _notConverged = new LocalizedLabel(new UiText(LocalizationKeys.Ui.ProductionPlanner.NotConverged)) { name = "production-planner-not-converged" };
            _notConverged.AddToClassList("plan-graph__warning");
            panel.Add(_notConverged);

            // 左の大部分にタブの中身、右に列
            // Tab content takes most of the left; the column sits on the right
            _body = new VisualElement();
            _body.AddToClassList("production-planner__body");
            var main = new VisualElement();
            main.AddToClassList("production-planner__main");
            foreach (ProductionPlannerTab tab in System.Enum.GetValues(typeof(ProductionPlannerTab)))
            {
                var content = new VisualElement { name = $"production-planner-content-{tab}" };
                content.AddToClassList("production-planner__tab-content");
                _tabContents[tab] = content;
                main.Add(content);
            }
            GraphFooter = new VisualElement { name = "production-planner-graph-footer" };
            GraphFooter.AddToClassList("production-planner__graph-footer");
            _tabContents[ProductionPlannerTab.Graph].Add(GraphFooter);
            SideColumn = new GameScrollView("production-planner-side", GameScrollAxis.Vertical);
            SideColumn.AddToClassList("production-planner__side");
            SideColumn.contentContainer.AddToClassList("plan-side__scroll-content");
            _body.Add(main);
            _body.Add(SideColumn);
            panel.Add(_body);
            Add(panel);
        }

        public VisualElement TabContent(ProductionPlannerTab tab) => _tabContents[tab];

        // タブの中身と右の列の部品は Task 6〜8 がここへ登録し、計画があるときだけ描かれる
        // Tab and side-column parts from Tasks 6-8 register here and are drawn only when a plan exists
        public void AddSection(IProductionPlannerSection section)
        {
            _sections.Add(section);
        }

        public void Render(ProductionPlannerViewModel vm)
        {
            _topBar.Render(vm);
            var ready = vm.Plan as PlanContext;
            if (ready == null) _noPlan.SetText(new UiText(vm.Plan is UnavailablePlanState ? LocalizationKeys.Ui.CommandRejected.ProductionPlanRequestFailed : LocalizationKeys.Ui.ProductionPlanner.NoPlan));
            UiDisplay.SetShown(_noPlan, ready == null);
            UiDisplay.SetShown(_body, ready != null);
            UiDisplay.SetShown(_notConverged, ready?.Result.Status == Client.Ui.State.ProductionPlanner.Calculation.DemandSolveStatus.NotConverged);
            foreach (var (tab, content) in _tabContents) UiDisplay.SetShown(content, tab == vm.Tab);
            // silent-ok: 計画が無ければ中身は描かない / _noPlan の案内が見えている
            if (ready == null) return;
            foreach (var section in _sections) section.Render(ready, vm.Tab);
        }

        public void SetShown(bool shown)
        {
            if (!shown) _topBar.ClosePlanList();
            UiDisplay.SetShown(this, shown);
        }
    }

    /// <summary>
    /// 画面の一区画（タブの中身・右の列の部品）。選んだ計画の文脈で描く
    /// One screen section (tab content or side-column part); draws from the selected plan's context
    /// </summary>
    public interface IProductionPlannerSection
    {
        void Render(PlanContext context, ProductionPlannerTab tab);
    }
}
