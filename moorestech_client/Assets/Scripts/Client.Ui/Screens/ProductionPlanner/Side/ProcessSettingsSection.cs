using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Input.OsCursor;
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
    /// 右の列の「押した工程の設定」
    /// Side column "settings of the selected process"
    /// </summary>
    public sealed class ProcessSettingsSection : IProductionPlannerSection
    {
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
            var shown = ProcessSettingsBuilder.TryBuild(context, out var settings);
            UiDisplay.SetShown(_root, shown);
            // silent-ok: 工程を押していない / 区画を隠したのが見えている
            if (!shown) return;

            // 素材の名前と、ここで止める（別ラインから供給）の切り替え
            // Material name and the "stop here (supplied by another line)" toggle
            var material = settings.Material;
            _body.Add(Label(_materials.Name(MaterialRefResolver.Resolve(material)), "plan-side__process-title"));
            var supplied = settings.Endpoint == ProcessEndpoint.Supply;
            var stopHere = new FormButton("production-planner-stop-here", new UiText(LocalizationKeys.Ui.ProductionPlanner.StopHere), supplied ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
            _subscriptions.Add(stopHere.OnClicked.Subscribe(_ => _commands.SetEndpoint(material, supplied ? ProcessEndpoint.Produce : ProcessEndpoint.Supply)));
            _body.Add(stopHere);

            // 候補（供給にしている間は薄く出し、押せば作る側へ戻して選ぶ）
            // Candidates (dimmed while supplied; picking one switches back to producing)
            var candidates = new VisualElement();
            candidates.AddToClassList("plan-side__candidates");
            candidates.EnableInClassList("plan-side__candidates--dimmed", supplied);
            // 先頭は「自動」の行（解放が進むと付け替わる）。候補を押すとその候補に手動で固定する
            // The first row is "Auto" (follows new unlocks); pressing a candidate pins it manually
            var auto = new FormButton("production-planner-candidate-auto", new UiText(LocalizationKeys.Ui.ProductionPlanner.AutoChoice), settings.IsAuto && !supplied ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
            auto.Add(Label(ProductionNumberText.MachineCount(settings.AutoMachineCount, Client.Ui.State.ProductionPlanner.Calculation.ProcessMachineMath.Ceiling(settings.AutoMachineCount)), "plan-side__candidate-count"));
            auto.AddToClassList("plan-side__candidate");
            _subscriptions.Add(auto.OnClicked.Subscribe(_ => _commands.ChooseAuto(material, settings.AutoFittedModules)));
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
                var fitted = row.FittedModules;
                _subscriptions.Add(button.OnClicked.Subscribe(_ => _commands.ChooseCandidate(material, candidate, fitted)));
                candidates.Add(button);
            }
            _body.Add(candidates);

            // モジュールの枠（押すたびに 空→モジュール→…→空）
            // Module slots (each press cycles empty → modules → empty)
            if (0 < settings.ModuleSlotCount) _body.Add(ModuleSlots());

            #region Internal

            VisualElement ModuleSlots()
            {
                var slots = new VisualElement();
                slots.AddToClassList("plan-side__module-slots");
                for (var slot = 0; slot < settings.ModuleSlotCount; slot++)
                {
                    var guid = slot < settings.ModuleItemGuids.Count ? settings.ModuleItemGuids[slot] : System.Guid.Empty;
                    var button = new FormButton($"production-planner-module-{slot}", UiText.Empty, FormButtonVariant.Subtle);
                    button.AddToClassList("plan-side__module-slot");
                    if (context.Catalog.TryGetModule(guid, out var module) && module.WorksOn(settings.AllowQualityModule))
                    {
                        var icon = new GameIcon { pickingMode = PickingMode.Ignore };
                        icon.AddToClassList("plan-side__icon");
                        icon.SetIcon(_materials.ItemIcon(module.ItemId), GameIconFallback.IdText);
                        button.Add(icon);
                    }
                    else if (guid != System.Guid.Empty)
                    {
                        button.SetLabel(UiText.FromVerbatim($"⚠ {guid}"));
                    }
                    var index = slot;
                    _subscriptions.Add(button.OnClicked.Subscribe(_ => _commands.SetModules(settings.EquipmentOwner, ModuleSlotCycle.Next(settings.ModuleItemGuids, index, settings.ModuleSlotCount, settings.AllowQualityModule, context.Catalog.Modules).ToArray())));
                    slots.Add(button);
                }
                return slots;
            }

            LocalizedLabel Label(UiText text, string className)
            {
                var label = new LocalizedLabel(text);
                label.AddToClassList(className);
                label.AddToClassList(UiTypographyClass.TextBold);
                return label;
            }

            #endregion
        }

    }
}
