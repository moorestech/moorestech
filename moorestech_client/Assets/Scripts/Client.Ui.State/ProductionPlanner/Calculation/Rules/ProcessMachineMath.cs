using System;
using System.Collections.Generic;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 工程の機械・台数・切り上げ・モジュールの収まりを決める式の 1 か所
    /// Single home of the rules for a process's machine, count, round-up and module fit
    /// </summary>
    public static class ProcessMachineMath
    {
        public static double Ceiling(double value) => Math.Ceiling(value);

        // 正の流れを除算・乗算のアンダーフローで消さない
        // Preserve positive flows when division or multiplication underflows
        internal static double DivideFlow(double amount, double divisor) => amount > 0d ? Math.Max(double.Epsilon, amount / divisor) : amount / divisor;

        internal static double MultiplyFlow(double amount, double multiplier) => amount > 0d && multiplier > 0d
            ? Math.Max(double.Epsilon, amount * multiplier) : amount * multiplier;

        internal static double CapacityRatio(double amount, double capacity)
        {
            // 整数台分の能力を元の流量と比較し、割り算が整数境界を丸める場合だけ補正する
            // Compare with integer-unit capacity in flow units to correct division at the integer boundary
            var ratio = DivideFlow(amount, capacity);
            var nearest = Math.Round(ratio);
            if (nearest < 1d || double.IsInfinity(nearest)) return ratio;
            var atCapacity = nearest * capacity;
            if (amount == atCapacity) return nearest;
            return amount > atCapacity && ratio == nearest
                ? BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(nearest) + 1)
                : ratio;
        }

        public static bool TryGetMachine(ResolvedProcess process, out ProductionMachine machine)
        {
            machine = process switch
            {
                RecipeProcess r => r.Recipe.Machine,
                SourceProcess s => s.Source.Machine,
                _ => null,
            };
            return machine != null;
        }

        // レシピは同じ素材の再投入を除いた毎分量から加工回数を出す
        // Derive crafts per minute from net output after feeding the same material back in
        internal static double RunRateFor(ResolvedProcess process, double perMinute, ProcessModifiers modifiers)
        {
            if (process is not RecipeProcess r) return perMinute;
            return DivideFlow(perMinute, NetPerCraft(r, modifiers));
        }

        internal static double CountForDemand(RecipeProcess process, double perMinute, ProcessModifiers modifiers)
            => CapacityRatio(perMinute, process.Recipe.CapacityPerMinute(NetPerCraft(process, modifiers), modifiers.TimeMultiplier));

        private static double NetPerCraft(RecipeProcess process, ProcessModifiers modifiers)
            => process.Recipe.OutputPerCraft(process.Material) * modifiers.YieldOf(process.Material) - process.Recipe.InputPerCraft(process.Material);

        // レシピは 毎分の回数×秒×時間倍率÷60、取り方は 毎分量÷1 台の毎分量。供給・未解放は機械を数えない
        // Recipes: crafts/min × seconds × time multiplier ÷ 60; sources: amount ÷ per-machine rate; supply and locked count none
        internal static double MachineCount(ResolvedProcess process, double runRate, ProcessModifiers modifiers)
        {
            return process switch
            {
                RecipeProcess r => CapacityRatio(runRate, r.Recipe.CapacityPerMinute(1d, modifiers.TimeMultiplier)),
                SourceProcess s => CapacityRatio(runRate, s.Source.PerMinutePerMachine),
                _ => 0d,
            };
        }

        // 出力 1 つの毎分量（追加出力はアイテムだけ）。需要の充当と矢印で共用
        // Per-minute amount of one output (extra output applies to items only); shared by crediting and arrows
        internal static double OutputPerMinute(MaterialAmount output, ProcessModifiers modifiers, double runRate) => MultiplyFlow(runRate, output.Amount * modifiers.YieldOf(output.Material));

        // 呼び手が渡す枠の数に収める。超えた分は切り、効かない品質は空の枠、全部空なら空の列（既定）
        // Fit to the caller's slot count: cut the excess, empty ineffective quality slots, and all empty becomes the empty list (default)
        public static IReadOnlyList<Guid> FitModules(IReadOnlyList<Guid> moduleItemGuids, int slotCount, bool allowQualityModule, ProductionCatalog catalog)
        {
            var count = Math.Min(moduleItemGuids.Count, slotCount);
            var fitted = new Guid[count];
            var hasModule = false;
            for (var i = 0; i < count; i++)
            {
                var guid = moduleItemGuids[i];
                if (!catalog.TryGetModule(guid, out var module) || !module.WorksOn(allowQualityModule)) guid = Guid.Empty;
                fitted[i] = guid;
                hasModule |= guid != Guid.Empty;
            }
            return hasModule ? fitted : Array.Empty<Guid>();
        }
    }
}
