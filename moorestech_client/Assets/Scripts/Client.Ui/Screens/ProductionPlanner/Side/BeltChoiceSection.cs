using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UniRx;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Side
{
    /// <summary>
    /// 右の列の「ベルトの種類」（計画ごとに 1 種）
    /// Side column "belt type" (one per plan)
    /// </summary>
    public sealed class BeltChoiceSection : IProductionPlannerSection
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly VisualElement _choices;
        private readonly CompositeDisposable _subscriptions = new();

        public BeltChoiceSection(VisualElement side, IProductionPlannerCommands commands, ProductionMaterialPresenter materials)
        {
            _commands = commands;
            _materials = materials;
            side.Add(TargetListSection.Heading(LocalizationKeys.Ui.ProductionPlanner.BeltType));
            _choices = new VisualElement { name = "production-planner-belts" };
            _choices.AddToClassList("plan-side__belts");
            side.Add(_choices);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            _subscriptions.Clear();
            _choices.Clear();
            foreach (var row in BeltChoiceRowsBuilder.Build(context))
            {
                // 自動は「自動（いま使っているベルト名）」、解放済みはベルト名、未解放に戻った固定は「名前（未解放・自動で計算中）」
                // Auto shows "Auto (belt in use)", unlocked shows the name, a fixed belt that became locked shows "name (locked; calculating with auto)"
                var isAutoRow = row.Kind is BeltChoiceKind.Auto or BeltChoiceKind.AutoNoBelt;
                var testid = isAutoRow ? "production-planner-belt-auto" : $"production-planner-belt-{row.BlockGuid}";
                var button = new FormButton(testid, Label(row), row.IsSelected ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
                if (row.Kind != BeltChoiceKind.AutoNoBelt && _materials.TryBlockIcon(row.BlockGuid, out var image))
                {
                    var icon = new GameIcon { pickingMode = PickingMode.Ignore };
                    icon.AddToClassList("plan-side__icon");
                    icon.SetIcon(image, GameIconFallback.IdText);
                    button.Insert(0, icon);
                }
                button.AddToClassList("plan-side__belt");
                button.SetLabelWrapping(true);
                PlanBeltChoice choice = isAutoRow ? AutoBeltChoice.Instance : new FixedBeltChoice(row.BlockGuid);
                // 未解放の固定を押し直しても同じ記録なので、押下は受けない（押せない見た目にする）
                // Re-pressing the locked fixed belt changes nothing, so it takes no press (shown as disabled)
                if (row.Kind == BeltChoiceKind.LockedFixed) button.SetEnabled(false);
                else _subscriptions.Add(button.OnClicked.Subscribe(_ => _commands.SetBelt(choice)));
                _choices.Add(button);
            }

            #region Internal

            UiText Label(BeltChoiceRow row)
            {
                // ベルト名は名前を出す種別でだけ引く（ベルト無しの行は Guid を持たない）
                // Look up the belt name only for kinds that show it (the no-belt row has no Guid)
                return row.Kind switch
                {
                    BeltChoiceKind.AutoNoBelt => new UiText(LocalizationKeys.Ui.ProductionPlanner.NoBelt),
                    BeltChoiceKind.Auto => new UiText(LocalizationKeys.Ui.ProductionPlanner.BeltAuto, NameParam(row)),
                    BeltChoiceKind.LockedFixed => new UiText(LocalizationKeys.Ui.ProductionPlanner.BeltLockedFixed, NameParam(row)),
                    _ => _materials.BlockName(row.BlockGuid),
                };
            }

            Client.Localization.LocalizationTextParam[] NameParam(BeltChoiceRow row)
            {
                return new[] { new Client.Localization.LocalizationTextParam("name", _materials.BlockName(row.BlockGuid).Resolve()) };
            }

            #endregion
        }
    }
}
