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
        // 浮動小数の誤差（2.0000000001 → 3）を避けて切り上げる。台数とベルト本数で共用
        // Round up while ignoring float noise (2.0000000001 must not become 3); shared by machine and belt counts
        public static double Ceiling(double value) => 0d < value ? Math.Max(1d, Math.Ceiling(value - 1e-9)) : 0d;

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
            var netPerCraft = r.Recipe.OutputPerCraft(process.Material) * modifiers.YieldOf(process.Material) - r.Recipe.InputPerCraft(process.Material);
            return perMinute / netPerCraft;
        }

        // レシピは 毎分の回数×秒×時間倍率÷60、取り方は 毎分量÷1 台の毎分量。供給・未解放は機械を数えない
        // Recipes: crafts/min × seconds × time multiplier ÷ 60; sources: amount ÷ per-machine rate; supply and locked count none
        internal static double MachineCount(ResolvedProcess process, double runRate, ProcessModifiers modifiers)
        {
            return process switch
            {
                RecipeProcess r => runRate * r.Recipe.ProcessingSeconds(modifiers.TimeMultiplier) / 60d,
                SourceProcess s => runRate / s.Source.PerMinutePerMachine,
                _ => 0d,
            };
        }

        // 出力 1 つの毎分量（追加出力はアイテムだけ）。需要の充当と矢印で共用
        // Per-minute amount of one output (extra output applies to items only); shared by crediting and arrows
        internal static double OutputPerMinute(MaterialAmount output, ProcessModifiers modifiers, double runRate) => output.Amount * modifiers.YieldOf(output.Material) * runRate;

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
                if (catalog.TryGetModule(guid, out var module) && !module.WorksOn(allowQualityModule)) guid = Guid.Empty;
                fitted[i] = guid;
                hasModule |= guid != Guid.Empty;
            }
            return hasModule ? fitted : Array.Empty<Guid>();
        }
    }
}
