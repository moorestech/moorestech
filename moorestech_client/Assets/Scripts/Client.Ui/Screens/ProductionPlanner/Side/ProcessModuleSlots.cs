using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.Text;
using UniRx;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Side
{
    /// <summary>
    /// 工程のモジュールの枠の列。押すたび空と各モジュールを巡回する（通常・再生の工程の設定が共有）
    /// Module slot row of a process; each press cycles empty and each module (shared by standard and regeneration settings)
    /// </summary>
    internal static class ProcessModuleSlots
    {
        internal static VisualElement Create(ProcessKey processKey, int slotCount, bool allowQualityModule, IReadOnlyList<Guid> modules, ProductionCatalog catalog, ProductionMaterialPresenter materials, IProductionPlannerCommands commands, CompositeDisposable subscriptions)
        {
            var slots = new VisualElement { pickingMode = PickingMode.Ignore };
            slots.AddToClassList("plan-side__module-slots");
            for (var slot = 0; slot < slotCount; slot++)
            {
                // 作った計画に残っている使えないモジュールも枠で知らせる
                // Mark a saved module in its slot when it can no longer be used.
                var guid = slot < modules.Count ? modules[slot] : Guid.Empty;
                var button = new FormButton($"production-planner-module-{slot}", UiText.Empty, FormButtonVariant.Subtle);
                button.AddToClassList("plan-side__module-slot");
                if (catalog.TryGetModule(guid, out var module) && module.WorksOn(allowQualityModule))
                {
                    var icon = new GameIcon { pickingMode = PickingMode.Ignore };
                    icon.AddToClassList("plan-side__icon");
                    icon.SetIcon(materials.ItemIcon(module.ItemId), GameIconFallback.IdText);
                    button.Add(icon);
                }
                else if (guid != Guid.Empty)
                {
                    button.SetLabel(UiText.FromVerbatim($"⚠ {guid}"));
                }
                var index = slot;
                subscriptions.Add(button.OnClicked.Subscribe(_ => commands.CycleModule(processKey, index)));
                slots.Add(button);
            }
            return slots;
        }
    }
}
