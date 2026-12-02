using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    public enum BeltChoiceKind
    {
        Auto,
        AutoNoBelt,
        Unlocked,
        LockedFixed,
    }

    public sealed class BeltChoiceRow
    {
        public BeltChoiceKind Kind { get; }
        public Guid BlockGuid { get; }
        public bool IsSelected { get; }

        public BeltChoiceRow(BeltChoiceKind kind, Guid blockGuid, bool isSelected)
        {
            Kind = kind;
            BlockGuid = blockGuid;
            IsSelected = isSelected;
        }
    }

    /// <summary>
    /// ベルトの種類の選択肢（先頭が自動〈解放済み最新〉、続いて解放済みのベルト、未解放に戻った固定ベルト）
    /// Belt choices (auto = newest unlocked first, then each unlocked belt, then a fixed belt that became locked)
    /// </summary>
    public static class BeltChoiceRowsBuilder
    {
        public static IReadOnlyList<BeltChoiceRow> Build(PlanContext context)
        {
            // 自動を選んだときに使うベルトを固定中も表示する
            // Show the belt auto would select, even while another belt is fixed
            var hasAutoBelt = context.Catalog.TryGetDefaultBelt(out var autoBelt);
            var fixedGuid = context.Plan.Belt is FixedBeltChoice fixedBelt ? fixedBelt.BlockGuid : Guid.Empty;
            var isAuto = context.Plan.Belt is AutoBeltChoice;
            var autoRow = hasAutoBelt ? new BeltChoiceRow(BeltChoiceKind.Auto, autoBelt.BlockGuid, isAuto) : new BeltChoiceRow(BeltChoiceKind.AutoNoBelt, Guid.Empty, isAuto);
            var rows = new List<BeltChoiceRow> { autoRow };
            var fixedIsUnlocked = false;
            foreach (var belt in context.Catalog.Belts)
            {
                var isFixed = belt.BlockGuid == fixedGuid;
                fixedIsUnlocked |= isFixed;
                rows.Add(new BeltChoiceRow(BeltChoiceKind.Unlocked, belt.BlockGuid, isFixed));
            }

            // 計画に固定が残っているのに解放から外れた: 記録を見せ、計算は自動へ落ちていることを行の文で示す
            // Fixed in the plan but no longer unlocked: show the record, and the row text says the calculation fell back to auto
            if (fixedGuid != Guid.Empty && !fixedIsUnlocked) rows.Add(new BeltChoiceRow(BeltChoiceKind.LockedFixed, fixedGuid, true));
            return rows;
        }
    }
}
