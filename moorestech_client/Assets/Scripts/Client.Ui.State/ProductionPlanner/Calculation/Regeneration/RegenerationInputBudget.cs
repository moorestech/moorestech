using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 使用済み品は通常工程の余りから、補助原料は再生由来を優先して割り当てる
    /// Assigns spent inputs from ordinary surplus and uses regeneration supply first for auxiliary inputs.
    /// </summary>
    internal sealed class RegenerationInputBudget
    {
        private readonly ProcessTable _table;
        private readonly Dictionary<MaterialKey, Stock> _stocks = new();
        internal bool HasOrdinarySurplus { get; }

        internal RegenerationInputBudget(DemandSolution solution, RegenerationFlows previous, ProcessTable table)
        {
            _table = table;
            // 通常工程の正味量はこの回の間は固定。前回の再生の供給は、各素材の順番が来たときに入れ替える
            // Keep ordinary balances fixed for this round and replace previous regeneration supply at each material's turn.
            foreach (var material in solution.Materials)
            {
                var stock = StockOf(material);
                solution.ExactCredit.TryGetValue(material, out var credit);
                solution.ExactDemand.TryGetValue(material, out var demand);
                stock.RegenerationSupply = previous.CreditedSupplyOf(material, table);
                stock.OrdinaryBalance = credit - stock.RegenerationSupply - (demand - previous.DemandOf(material));
                if (0 < stock.OrdinaryBalance.Sign) HasOrdinarySurplus = true;
            }
        }

        private MaterialRunRatio Available(MaterialKey material, bool spent)
        {
            var stock = StockOf(material);
            if (!spent) return Positive(stock.OrdinaryBalance + stock.RegenerationSupply - stock.SpentUse - stock.AuxiliaryUse);

            // 再生由来で補助原料を賄った残りだけを通常由来から引く。再生工程が入れ替われば充当し直す
            // Charge only auxiliary use beyond regeneration supply to ordinary stock, updating the split when a producing run changes.
            var ordinaryUsedAsAuxiliary = Positive(stock.AuxiliaryUse - stock.RegenerationSupply);
            return Positive(stock.OrdinaryBalance - stock.SpentUse - ordinaryUsedAsAuxiliary);
        }

        internal void RemovePreviousSupply(RegenerationRun previous)
        {
            // この回の消費量はゼロから積むため、前回の工程からは供給だけを取り消す
            // Consumption is rebuilt from zero in this round, so only undo the old run's supply.
            foreach (var (material, amount) in previous.CreditedOutputs(_table)) StockOf(material).RegenerationSupply -= amount;
        }

        internal bool TryAssign(RegenerationProcessKey key, RecipeProcess recipe, ProcessModifiers modifiers, MaterialRunRatio shortage,
            IReadOnlyCollection<MaterialKey> spent, IReadOnlyCollection<MaterialKey> constrainedAuxiliaries, out RegenerationRun run)
        {
            run = null;
            var returnedPerRun = RegenerationRun.OutputPerRun(recipe, modifiers, key.Material);
            if (!(0 < returnedPerRun.Sign))
            {
                Debug.LogWarning($"[RegenerationInputBudget] recipe {recipe.Recipe.RecipeGuid} returns {returnedPerRun.Runs} of {key.Material} per craft; skipped");
                return false;
            }

            var amount = shortage / returnedPerRun;
            var auxiliaryReturns = new Dictionary<MaterialKey, MaterialRunRatio>();
            foreach (var input in recipe.Recipe.Inputs.Select(entry => entry.Material).Distinct())
            {
                var consumed = RegenerationRun.InputPerRun(recipe, input);
                if (!(0 < consumed.Sign))
                {
                    Debug.LogWarning($"[RegenerationInputBudget] recipe {recipe.Recipe.RecipeGuid} consumes {consumed.Runs} of {input} per craft; skipped");
                    return false;
                }

                // 回収原料は通常の在庫から全量を取り、補助原料は同じ加工で戻る分を差し引く
                // Charge the full spent input to ordinary stock and deduct same-craft returns from auxiliary use.
                var isSpent = spent.Contains(input);
                var constrained = constrainedAuxiliaries.Contains(input);
                if (constrained && _table.IsAutoChoice(input))
                {
                    var reused = RegenerationRun.OutputPerRun(recipe, modifiers, input);
                    if (0 < reused.CompareTo(consumed)) reused = consumed;
                    auxiliaryReturns.Add(input, reused);
                    consumed -= reused;
                }
                if ((!isSpent && !constrained) || consumed.Sign == 0) continue;
                var limit = Available(input, isSpent) / consumed;
                if (0 < amount.CompareTo(limit)) amount = limit;
            }
            // silent-ok: 在庫が無いため割り当てない / 通常の工程と余剰の表示から確認できる
            if (!(0 < amount.Sign)) return false;

            // 再投入量を入出力の記帳から同じだけ引く。計算と表示へは実際の入出力を渡す
            // Deduct the same reused amount from both stock entries; keep physical flows for calculation and display.
            run = new RegenerationRun(key, recipe, modifiers, amount);
            foreach (var (material, perMinute) in run.Inputs())
            {
                var stock = StockOf(material);
                if (spent.Contains(material)) stock.SpentUse += perMinute;
                else stock.AuxiliaryUse += perMinute - Reused(material);
            }
            foreach (var (material, perMinute) in run.CreditedOutputs(_table)) StockOf(material).RegenerationSupply += perMinute - Reused(material);
            return true;

            #region Internal

            MaterialRunRatio Reused(MaterialKey material)
                => auxiliaryReturns.TryGetValue(material, out var perRun) ? perRun * amount : default;

            #endregion
        }

        private Stock StockOf(MaterialKey material)
        {
            if (_stocks.TryGetValue(material, out var stock)) return stock;
            return _stocks[material] = new Stock();
        }

        private static MaterialRunRatio Positive(MaterialRunRatio amount) => 0 < amount.Sign ? amount : default;

        private sealed class Stock
        {
            public MaterialRunRatio OrdinaryBalance;
            public MaterialRunRatio RegenerationSupply;
            public MaterialRunRatio SpentUse;
            public MaterialRunRatio AuxiliaryUse;
        }
    }
}
