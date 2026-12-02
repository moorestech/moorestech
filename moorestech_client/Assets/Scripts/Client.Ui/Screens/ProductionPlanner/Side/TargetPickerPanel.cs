using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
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
    /// 「＋目標を追加」で開く、検索つきの品目一覧（解放済みで機械か採掘で作れる品目だけ）
    /// Searchable item list opened by "+ Add target" (only unlocked, machine- or miner-made items)
    /// </summary>
    internal sealed class TargetPickerPanel : VisualElement
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly GameTextField _search;
        private readonly GameScrollView _list;
        private readonly LocalizedLabel _empty;
        private readonly CompositeDisposable _rowSubscriptions = new();
        private PlanContext _context;
        private string _query = string.Empty;
        private bool _open;

        internal TargetPickerPanel(IProductionPlannerCommands commands, ProductionMaterialPresenter materials)
        {
            _commands = commands;
            _materials = materials;
            name = "production-planner-target-picker";
            AddToClassList("plan-side__picker");

            // 打鍵ごとに一覧を絞り直す（送信はしないので打鍵ごとでよい）
            // Re-filter the list on every keystroke (nothing is sent, so per-keystroke is fine)
            _search = new GameTextField("production-planner-target-search", false, GameTextFieldLook.MantineInput);
            _search.SetPlaceholder(new UiText(LocalizationKeys.Ui.ProductionPlanner.TargetSearchPlaceholder));
            _search.OnValueChanged.Subscribe(text =>
            {
                _query = text.Trim();
                RebuildRows();
            });
            Add(_search);
            _list = new GameScrollView("production-planner-target-picker-list", GameScrollAxis.Vertical);
            _list.AddToClassList("plan-side__picker-list");
            Add(_list);
            _empty = new LocalizedLabel(new UiText(LocalizationKeys.Ui.ProductionPlanner.TargetPickerEmpty));
            _empty.AddToClassList(UiTypographyClass.TextDimmed);
            Add(_empty);
            UiDisplay.SetShown(this, false);
        }

        internal void Toggle()
        {
            // 開くたびに検索語を空にして全件から始める
            // Each open starts from the full list with an empty query
            _open = !_open;
            UiDisplay.SetShown(this, _open);
            // silent-ok: 閉じた / 一覧が消えたのが見えている
            if (!_open) return;
            _query = string.Empty;
            _search.SetValueWithoutNotify(string.Empty);
            RebuildRows();
        }

        internal void Render(PlanContext context)
        {
            // 計画が変わったら（足した目標が消える等）開いている一覧を合わせる
            // When the plan changes (e.g. the added target leaves the list), sync the open list
            _context = context;
            if (_open) RebuildRows();
        }

        private void RebuildRows()
        {
            _rowSubscriptions.Clear();
            _list.Clear();
            // silent-ok: 計画がまだ描かれていない / 計画なしの案内が見えている
            if (_context == null) return;
            var rows = TargetPickerRowsBuilder.Build(_context, _query);
            UiDisplay.SetShown(_empty, rows.Count == 0);
            foreach (var row in rows) _list.Add(CreateRow(row));

            #region Internal

            VisualElement CreateRow(TargetPickerRow row)
            {
                // 行はアイコンと名前。押すと目標に足して一覧を閉じる（重複・上限はコマンドがトーストで止める）
                // A row is icon and name; pressing adds the target and closes the list (duplicates and limits are refused by the command with a toast)
                var button = new FormButton($"production-planner-target-pick-{row.ItemGuid}", UiText.Empty, FormButtonVariant.Subtle);
                button.AddToClassList("plan-side__picker-row");
                var icon = new GameIcon { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("plan-side__icon");
                icon.SetIcon(_materials.ItemIcon(row.ItemId), GameIconFallback.IdText);
                button.Add(icon);
                var label = new LocalizedLabel(_materials.Name(MaterialRefResolver.Resolve(Client.Game.InGame.ProductionPlan.Model.MaterialKey.Item(row.ItemGuid)))) { pickingMode = PickingMode.Ignore };
                button.Add(label);
                var itemGuid = row.ItemGuid;
                _rowSubscriptions.Add(button.OnClicked.Subscribe(_ =>
                {
                    _commands.AddTarget(itemGuid);
                    _open = false;
                    UiDisplay.SetShown(this, false);
                }));
                return button;
            }

            #endregion
        }

    }
}
