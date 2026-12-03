using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Text;
using Client.Ui.Foundation.Tooltip;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.Text;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Side
{
    /// <summary>
    /// 工程のモジュールの枠の列。押すたび空と各モジュールを巡回する（通常・再生の工程の設定が共有）
    /// Module slot row of a process; each press cycles empty and each module (shared by standard and regeneration settings)
    /// </summary>
    internal static class ProcessModuleSlots
    {
        internal static VisualElement Create(ProcessKey processKey, int slotCount, bool allowQualityModule, IReadOnlyList<Guid> modules, ProductionCatalog catalog, ProductionMaterialPresenter materials, IProductionPlannerCommands commands)
        {
            var slots = new VisualElement { pickingMode = PickingMode.Ignore };
            slots.AddToClassList("plan-side__module-slots");
            for (var slot = 0; slot < slotCount; slot++)
            {
                // 作った計画に残っている使えないモジュールも枠で知らせる
                // Mark a saved module in its slot when it can no longer be used.
                var guid = slot < modules.Count ? modules[slot] : Guid.Empty;
                var frame = new SlotFrame($"production-planner-module-{slot}");
                var available = catalog.TryGetModule(guid, out var module) && module.WorksOn(allowQualityModule);
                frame.SetState(new SlotFrameState(false, available, false, false, false));
                frame.AddToClassList("plan-side__module-slot");
                if (available)
                {
                    var content = new SlotContent();
                    content.SetIcon(materials.ItemIcon(module.ItemId), GameIconFallback.IdText);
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
                    if (evt.button == (int)MouseButton.LeftMouse) commands.CycleModule(processKey, index);
                });
                slots.Add(frame);
            }
            return slots;
        }
    }
}
