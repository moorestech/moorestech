using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.Foundation.Tooltip;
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
    /// 右の列の「工程の設定」
    /// Side column "settings of the selected process"
    /// </summary>
    public sealed class ProcessSettingsSection : IProductionPlannerSection
    {
        private readonly ProcessSettingsBuilder _settings = new();
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly IUiOsCursor _osCursor;
        private readonly VisualElement _root;
        private readonly VisualElement _body;
        private readonly CompositeDisposable _subscriptions = new();

        public ProcessSettingsSection(VisualElement side, IProductionPlannerCommands commands, ProductionMaterialPresenter materials, IUiOsCursor osCursor)
        {
            _commands = commands;
            _materials = materials;
            _osCursor = osCursor;
            _root = new VisualElement { name = "production-planner-process" };
            _root.AddToClassList("plan-side__process");
            _body = new VisualElement { name = "production-planner-process-body" };
            _root.Add(TargetListSection.Heading(LocalizationKeys.Ui.ProductionPlanner.ProcessSettings));
            _root.Add(_body);
            side.Add(_root);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            _subscriptions.Clear();
            _body.Clear();
            var shown = _settings.TryBuildStandard(context, out var settings);
            var regenerationShown = ProcessSettingsBuilder.TryBuildRegeneration(context, out var regeneration);
            UiDisplay.SetShown(_root, shown || regenerationShown);

            // 再生レシピが作り方を決めるので、素材名と札の下でモジュールだけ選べる
            // The recycling recipe fixes the route, so only modules are editable under the material and badge.
            if (regenerationShown)
            {
                _body.Add(Label(_materials.Name(MaterialRefResolver.Resolve(regeneration.Key.Material)), "plan-side__process-title"));
                var badge = Label(new UiText(LocalizationKeys.Ui.ProductionPlanner.Recycled), "plan-side__process-title");
                badge.name = "production-planner-process-recycled";
                _body.Add(badge);
                RenderModuleSlots(regeneration.Key, regeneration.ModuleSlotCount, regeneration.AllowQualityModule, regeneration.ModuleItemGuids);
                return;
            }

            // silent-ok: 工程を押していない / 区画を隠したのが見えている
            if (!shown) return;

            // 素材名と外部供給の切替
            // Show the material name and external supply toggle.
            var material = settings.Material;
            _body.Add(Label(_materials.Name(MaterialRefResolver.Resolve(material)), "plan-side__process-title"));
            var supplied = settings.Endpoint == ProcessEndpoint.Supply;
            var stopHere = new FormButton("production-planner-stop-here", new UiText(LocalizationKeys.Ui.ProductionPlanner.StopHere), supplied ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
            _subscriptions.Add(stopHere.OnClicked.Subscribe(_ => _commands.SetStandardEndpoint(material, supplied ? ProcessEndpoint.Produce : ProcessEndpoint.Supply)));
            _body.Add(stopHere);

            // 供給中も薄い候補を押せば生産に戻る
            // Selecting a dimmed option switches supply back to production.
            var candidates = new VisualElement();
            candidates.AddToClassList("plan-side__candidates");
            candidates.EnableInClassList("plan-side__candidates--dimmed", supplied);
            // 先頭は解放追従、個別選択は固定
            // The first option tracks unlocks. Individual choices stay fixed.
            var auto = new FormButton("production-planner-candidate-auto", new UiText(LocalizationKeys.Ui.ProductionPlanner.AutoChoice), settings.IsAuto && !supplied ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
            auto.Add(Label(ProductionNumberText.MachineCount(settings.AutoMachineCount, Client.Ui.State.ProductionPlanner.Calculation.ProcessMachineMath.Ceiling(settings.AutoMachineCount)), "plan-side__candidate-count"));
            auto.AddToClassList("plan-side__candidate");
            auto.AddToClassList("plan-side__candidate-detail");
            _subscriptions.Add(auto.OnClicked.Subscribe(_ => _commands.ChooseStandardAuto(material)));
            candidates.Add(auto);
            for (var i = 0; i < settings.Candidates.Count; i++)
            {
                var row = settings.Candidates[i];
                var button = new FormButton($"production-planner-candidate-{i}", UiText.Empty, row.IsSelected && !supplied ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
                button.AddToClassList("plan-side__candidate");
                button.AddToClassList("plan-side__candidate-detail");
                button.Add(ProcessCandidateButton.Content(row, _materials));
                // 替えた先の機械の枠に収めたモジュールの列を一緒に送る（枠の少ない機械へ替えたら切り詰める。裁定「5件とも直す」の③）
                // Send the module list fitted to the new machine (trimmed for fewer slots; ruling item 3)
                var candidate = row.Candidate;
                _subscriptions.Add(button.OnClicked.Subscribe(_ => _commands.ChooseStandardCandidate(material, candidate)));
                candidates.Add(button);
            }
            _body.Add(candidates);

            RenderModuleSlots(ProcessKey.Standard(material), settings.ModuleSlotCount, settings.AllowQualityModule, settings.ModuleItemGuids);

            #region Internal

            LocalizedLabel Label(UiText text, string className)
            {
                var label = new LocalizedLabel(text) { pickingMode = PickingMode.Ignore };
                label.AddToClassList(className);
                label.AddToClassList(UiTypographyClass.TextBold);
                return label;
            }

            void RenderModuleSlots(ProcessKey processKey, int slotCount, bool allowQualityModule, IReadOnlyList<Guid> modules)
            {
                if (slotCount <= 0) return; // silent-ok: 機械に枠が無い / 設定欄に枠を表示しない
                var slots = new VisualElement { pickingMode = PickingMode.Ignore };
                slots.AddToClassList("plan-side__module-slots");
                for (var slot = 0; slot < slotCount; slot++)
                {
                    // 作った計画に残っている使えないモジュールも枠で知らせる
                    // Mark a saved module in its slot when it can no longer be used.
                    var guid = PlanModuleSlots.GetOrEmpty(modules, slot);
                    var frame = new SlotFrame($"production-planner-module-{slot}");
                    var available = context.Catalog.TryGetModule(guid, out var module) && module.WorksOn(allowQualityModule);
                    frame.SetState(new SlotFrameState(false, available, false, false, false));
                    frame.AddToClassList("plan-side__module-slot");
                    if (available)
                    {
                        var content = new SlotContent();
                        content.SetIcon(_materials.ItemIcon(module.ItemId), GameIconFallback.IdText);
                        frame.Add(content);
                    }
                    else if (guid != Guid.Empty)
                    {
                        frame.Add(new LocalizedLabel(UiText.FromVerbatim("⚠")) { pickingMode = PickingMode.Ignore });
                        HoverTooltipMark.Mark(frame, UiText.FromVerbatim($"⚠ {guid}"));
                    }
                    var index = slot;
                    // 枠外で離した操作や右押しでは巡回させず、左クリックの確定を待つ
                    // Cycle only on a completed left click, preserving cancellation and right-button behavior.
                    frame.RegisterCallback<ClickEvent>(evt =>
                    {
                        if (evt.button == (int)MouseButton.LeftMouse) _commands.CycleModule(processKey, index);
                    });
                    slots.Add(frame);
                }
                _body.Add(slots);
            }

            #endregion
        }

    }
}
