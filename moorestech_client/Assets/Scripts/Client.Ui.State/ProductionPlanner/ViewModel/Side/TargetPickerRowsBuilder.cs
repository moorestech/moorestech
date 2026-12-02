using System;
using System.Collections.Generic;
using Client.Localization;
using Core.Master;
using Mooresmaster.Localization.Generated;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    public sealed class TargetPickerRow
    {
        public Guid ItemGuid { get; }
        public ItemId ItemId { get; }

        internal TargetPickerRow(Guid itemGuid, ItemId itemId)
        {
            ItemGuid = itemGuid;
            ItemId = itemId;
        }
    }

    /// <summary>
    /// 解放済みの機械・採掘品／既存目標を除外／名前の部分一致
    /// Unlocked machine or extraction products / Exclude current targets / Match names by substring.
    /// </summary>
    public static class TargetPickerRowsBuilder
    {
        public static IReadOnlyList<TargetPickerRow> Build(PlanContext context, string query)
        {
            // 既にある目標は外す。判定は ProductionPlanEditGuard と同じ CanBeTarget（押して拒否される品目を並べない）
            // Exclude existing targets; eligibility is the same CanBeTarget as ProductionPlanEditGuard (never list an item that would be refused)
            var existing = new HashSet<Guid>();
            foreach (var target in context.Plan.Targets) existing.Add(target.ItemGuid);
            var rows = new List<TargetPickerRow>();
            foreach (var itemId in MasterHolder.ItemMaster.GetItemAllIds())
            {
                var itemGuid = MasterHolder.ItemMaster.GetItemMaster(itemId).ItemGuid;
                if (existing.Contains(itemGuid) || !context.Catalog.CanBeTarget(itemGuid)) continue;
                if (!string.IsNullOrEmpty(query) && Localize.GetContent(ContentLocalizationKeys.ItemName(itemGuid)).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                rows.Add(new TargetPickerRow(itemGuid, itemId));
            }
            return rows;
        }
    }
}
