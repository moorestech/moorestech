using System.Globalization;
using System.Linq;
using Client.Localization;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Graph
{
    /// <summary>
    /// グラフ下の帯（必要電力・回転数ごとの歯車トルクと合計の歯車動力）
    /// Footer under the graph (electric power, gear torque per rpm and total gear power)
    /// </summary>
    public sealed class PlanPowerFooter : IProductionPlannerSection
    {
        private readonly LocalizedLabel _electric;
        private readonly LocalizedLabel _gear;

        public PlanPowerFooter(VisualElement footer)
        {
            _electric = Create("production-planner-power-electric");
            _gear = Create("production-planner-power-gear");

            #region Internal

            LocalizedLabel Create(string testid)
            {
                // 計画が無い間は Render が来ないので、空の文で載せる（文の無い LocalizedLabel は載せた時に LogError を出す）
                // Render does not run without a plan, so attach with empty text (a text-less LocalizedLabel logs an error on attach)
                var label = new LocalizedLabel(UiText.Empty) { name = testid };
                label.AddToClassList(UiTypographyClass.TextSm);
                label.AddToClassList("production-planner__power");
                footer.Add(label);
                return label;
            }

            #endregion
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            var power = context.Result.Power;
            _electric.SetText(new UiText(LocalizationKeys.Ui.ProductionPlanner.ElectricPower, new[] { new LocalizationTextParam("value", ProductionNumberText.Decimal(power.ElectricWatts)) }));
            // 歯車が無い計画は空の回転数欄を出さない
            // Omit the RPM breakdown if the plan uses no gears
            if (power.GearByRpm.Count == 0)
            {
                _gear.SetText(new UiText(LocalizationKeys.Ui.ProductionPlanner.NoGearPower));
                return;
            }

            var perRpm = string.Join(" / ", power.GearByRpm.Select(g => $"{ProductionNumberText.Decimal(g.Torque)}@{g.Rpm.ToString(CultureInfo.InvariantCulture)}rpm"));
            _gear.SetText(new UiText(LocalizationKeys.Ui.ProductionPlanner.GearPower, new[] { new LocalizationTextParam("total", ProductionNumberText.Decimal(power.GearPower)), new LocalizationTextParam("detail", perRpm) }));
        }

    }
}
