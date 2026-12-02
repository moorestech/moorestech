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
        private readonly CompositeDisposable _rowSubscriptions = new();
        private readonly Dictionary<Guid, GameTextField> _fields = new();
        private ProductionPlanSnapshot _latestPlan;
        private Guid[] _lastTargetGuids = Array.Empty<Guid>();

        public TargetListSection(VisualElement side, IProductionPlannerCommands commands, ProductionMaterialPresenter materials, IUiOsCursor osCursor)
        {
            _commands = commands;
            _materials = materials;
            _osCursor = osCursor;
            side.Add(Heading(LocalizationKeys.Ui.ProductionPlanner.Targets));
            _rows = new VisualElement { name = "production-planner-targets" };
            side.Add(_rows);
            // 「＋目標を追加」は画面の中の品目一覧を開け閉めする（裁定「画面の中で品目を選ぶ」）
            // "+ Add target" toggles the in-screen item list (ruling "pick items inside the screen")
            var add = new FormButton("production-planner-target-add", new UiText(LocalizationKeys.Ui.ProductionPlanner.AddTarget), FormButtonVariant.Subtle);
            _picker = new TargetPickerPanel(commands, materials);
            add.OnClicked.Subscribe(_ => _picker.Toggle());
            side.Add(add);
            side.Add(_picker);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            _picker.Render(context);
            // 並びが同じなら作り直さず、入力中でない欄の値だけ合わせる（エコーで入力中の欄を壊さない）
            // Same order: keep rows and only sync fields not being edited (the echo must not destroy a field in use)
            var guids = context.Plan.Targets.Select(t => t.ItemGuid).ToArray();
            var samePlan = _latestPlan?.PlanGuid == context.Plan.PlanGuid;
            _latestPlan = context.Plan;
            if (samePlan && guids.SequenceEqual(_lastTargetGuids))
            {
                foreach (var target in context.Plan.Targets) SyncField(_fields[target.ItemGuid], target.PerMinute);
                return;
            }
            _lastTargetGuids = guids;
            _rowSubscriptions.Clear();
            _fields.Clear();
            _rows.Clear();
            foreach (var target in context.Plan.Targets) _rows.Add(CreateRow(target));
        }

        private VisualElement CreateRow(PlanTarget target)
        {
            var row = new VisualElement();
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

            // 毎分の入力。欄を離れたときと Enter で送る
            // Per-minute field; sent on focus-out and on Enter
            var itemGuid = target.ItemGuid;
            var field = new GameTextField($"production-planner-target-{itemGuid}", false, GameTextFieldLook.MantineInput);
            field.AddToClassList("plan-side__target-field");
            field.SetValueWithoutNotify(EditableRate(target.PerMinute));
            var owner = _latestPlan.PlanGuid;
            var edited = false;
            _rowSubscriptions.Add(field.OnValueChanged.Subscribe(_ => edited = true));
            field.Field.RegisterCallback<FocusOutEvent>(_ => CommitEdit());
            field.Field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) CommitEdit();
            });
            _fields[itemGuid] = field;
            row.Add(field);

            var remove = new IconButton($"production-planner-target-remove-{itemGuid}", new IconButtonCloseGlyph(), _osCursor);
            remove.AddToClassList("plan-side__target-remove");
            _rowSubscriptions.Add(remove.OnClicked.Subscribe(_ => _commands.RemoveTarget(itemGuid)));
            row.Add(remove);
            return row;

            #region Internal

            void CommitEdit()
            {
                // silent-ok: 未編集・送信済み・別計画の欄は送らない / 現在の計画は Render で表示する
                if (!edited || owner != _latestPlan.PlanGuid || !_fields.TryGetValue(itemGuid, out var active) || active != field) return;
                edited = false;
                Commit(itemGuid, field);
            }

            #endregion
        }

        private void Commit(Guid itemGuid, GameTextField field)
        {
            // 入力中に届いた変更も含めて、拒否時は最新の保存値を表示する
            // Restore the latest saved rate on rejection, including updates received while editing
            var text = field.Field.value;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && ProductionPlanEditGuard.IsValidTargetRate(value))
            {
                _commands.SetTargetPerMinute(itemGuid, value);
                return;
            }
            Debug.LogWarning($"[productionPlanner.edit] '{text}' for {itemGuid} is not a valid target rate; restored the saved value");
            var saved = _latestPlan.Targets.First(target => target.ItemGuid == itemGuid);
            field.SetValueWithoutNotify(EditableRate(saved.PerMinute));
        }

        private static string EditableRate(double rate) => rate.ToString("R", CultureInfo.InvariantCulture);

        private static void SyncField(GameTextField field, double perMinute)
        {
            // silent-ok: 入力中の欄（GameTextField がフォーカス中の印を付けている）は上書きしない / 欄を離れた時点で利用者の値が送られる
            if (field.ClassListContains(GameTextField.FocusedUssClassName)) return;
            field.SetValueWithoutNotify(EditableRate(perMinute));
        }

        public static LocalizedLabel Heading(LocalizationKey key)
        {
            var heading = new LocalizedLabel(new UiText(key));
            heading.AddToClassList(UiTypographyClass.TextSm);
            heading.AddToClassList(UiTypographyClass.TextBold);
            heading.AddToClassList("plan-side__heading");
            return heading;
        }
    }
}
