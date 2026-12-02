using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UniRx;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Side
{
    /// <summary>
    /// 右の列の「目標（毎分）」
    /// Side column "targets (per minute)"
    /// </summary>
    public sealed class TargetListSection : IProductionPlannerSection
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly IUiOsCursor _osCursor;
        private readonly VisualElement _rows;
        private readonly TargetPickerPanel _picker;
        private readonly Dictionary<Guid, TargetRow> _active = new();
        private ProductionPlanSnapshot _latestPlan;

        private sealed class TargetRow
        {
            public readonly VisualElement Element = new();
            public readonly CompositeDisposable Subscriptions = new();
            public GameTextField Field;
            public bool Editing;
            public bool Pending;
            public int Version;
        }

        public TargetListSection(VisualElement side, IProductionPlannerCommands commands, ProductionMaterialPresenter materials, IUiOsCursor osCursor)
        {
            _commands = commands;
            _materials = materials;
            _osCursor = osCursor;
            side.Add(Heading(LocalizationKeys.Ui.ProductionPlanner.Targets));
            _rows = new VisualElement { name = "production-planner-targets" };
            side.Add(_rows);
            // 画面内の品目一覧を開閉
            // Toggle the item picker within the planner.
            var add = new FormButton("production-planner-target-add", new UiText(LocalizationKeys.Ui.ProductionPlanner.AddTarget), FormButtonVariant.Subtle);
            _picker = new TargetPickerPanel(commands, materials);
            add.OnClicked.Subscribe(_ => _picker.Toggle());
            side.Add(add);
            side.Add(_picker);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            _picker.Render(context);
            var wanted = context.Plan.Targets.Select(target => target.ItemGuid).ToHashSet();
            var samePlan = _latestPlan?.PlanGuid == context.Plan.PlanGuid;
            _latestPlan = context.Plan;
            foreach (var key in _active.Keys.Where(key => !samePlan || !wanted.Contains(key)).ToArray())
            {
                var removed = _active[key];
                _active.Remove(key);
                removed.Subscriptions.Dispose();
                removed.Element.RemoveFromHierarchy();
            }
            for (var i = 0; i < context.Plan.Targets.Count; i++)
            {
                var target = context.Plan.Targets[i];
                if (!_active.TryGetValue(target.ItemGuid, out var row))
                {
                    row = CreateRow(target);
                    _active.Add(target.ItemGuid, row);
                    _rows.Insert(i, row.Element);
                }
                else if (_rows.IndexOf(row.Element) != i) row.Element.PlaceBehind(_rows[i]);
                if (!row.Editing && !row.Pending) row.Field.SetValueWithoutNotify(EditableRate(target.PerMinute));
            }

            #region Internal

            TargetRow CreateRow(PlanTarget target)
            {
                var state = new TargetRow();
                var row = state.Element;
                row.AddToClassList("plan-side__target-row");
                var display = MaterialRefResolver.Resolve(MaterialKey.Item(target.ItemGuid));
                if (_materials.TryIcon(display, out var icon))
                {
                    var iconElement = new GameIcon();
                    iconElement.AddToClassList("plan-side__icon");
                    iconElement.SetIcon(icon, GameIconFallback.IdText);
                    row.Add(iconElement);
                }
                var name = new LocalizedLabel(_materials.Name(display));
                name.AddToClassList("plan-side__target-name");
                row.Add(name);

                // 毎分量は離脱かEnterで送信
                // Submit the per-minute rate on blur or Enter.
                var itemGuid = target.ItemGuid;
                var field = new GameTextField($"production-planner-target-{itemGuid}", false, GameTextFieldLook.MantineInput);
                field.AddToClassList("plan-side__target-field");
                field.SetValueWithoutNotify(EditableRate(target.PerMinute));
                var owner = _latestPlan.PlanGuid;
                state.Field = field;
                state.Subscriptions.Add(field.OnValueChanged.Subscribe(_ => { state.Editing = true; state.Version++; }));
                field.Field.RegisterCallback<FocusOutEvent>(_ => CommitEdit(owner, itemGuid, state).Forget());
                field.Field.RegisterCallback<KeyDownEvent>(e =>
                {
                    if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) CommitEdit(owner, itemGuid, state).Forget();
                });
                row.Add(field);

                var remove = new IconButton($"production-planner-target-remove-{itemGuid}", new IconButtonCloseGlyph(), _osCursor);
                remove.AddToClassList("plan-side__target-remove");
                state.Subscriptions.Add(remove.OnClicked.Subscribe(_ => _commands.RemoveTarget(itemGuid)));
                row.Add(remove);
                return state;
            }

            async UniTaskVoid CommitEdit(Guid owner, Guid itemGuid, TargetRow state)
            {
                if (!IsActive(owner, itemGuid, state)) return; // silent-ok: 消えた行の編集は破棄 / 最新の一覧が画面に出る
                if (!state.Editing) return; // silent-ok: 確定済みの欄の再離脱 / 先の確定操作が表示を更新する
                state.Editing = false;
                state.Pending = true;
                var version = state.Version;
                if (double.TryParse(state.Field.Field.value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                    await _commands.TrySetTargetPerMinute(owner, itemGuid, value);
                else Debug.LogWarning($"[productionPlanner.edit] invalid target rate '{state.Field.Field.value}' for {itemGuid}");

                if (!IsActive(owner, itemGuid, state) || version != state.Version) return; // silent-ok: 新しい入力を優先 / 入力欄に表示済み
                state.Pending = false;
                // 応答待ちに受けた他プレイヤーの更新も表示する
                // Include updates received from other players while awaiting the response.
                var saved = _latestPlan.Targets.First(entry => entry.ItemGuid == itemGuid);
                state.Field.SetValueWithoutNotify(EditableRate(saved.PerMinute));
            }

            bool IsActive(Guid owner, Guid itemGuid, TargetRow state) => _latestPlan.PlanGuid == owner && _active.TryGetValue(itemGuid, out var active) && active == state;

            #endregion
        }

        private static string EditableRate(double rate) => rate.ToString("R", CultureInfo.InvariantCulture);

        internal static LocalizedLabel Heading(LocalizationKey key)
        {
            var heading = new LocalizedLabel(new UiText(key));
            heading.AddToClassList(UiTypographyClass.TextSm);
            heading.AddToClassList(UiTypographyClass.TextBold);
            heading.AddToClassList("plan-side__heading");
            return heading;
        }
    }
}
