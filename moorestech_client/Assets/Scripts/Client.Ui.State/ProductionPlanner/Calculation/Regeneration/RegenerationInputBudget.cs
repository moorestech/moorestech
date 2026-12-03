using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 使用済み品は通常工程の余りから、補助原料は再生由来を優先して割り当てる
    /// Assigns spent inputs from ordinary surplus and uses regeneration supply first for auxiliary inputs.
    /// </summary>
    internal sealed class RegenerationInputBudget
    {
        private readonly Dictionary<MaterialKey, Stock> _stocks = new();
        internal bool HasOrdinarySurplus { get; }

        internal RegenerationInputBudget(DemandSolution solution, RegenerationFlows previous)
        {
            // 通常工程の正味量はこの回の間は固定。前回の再生の供給は、各素材の順番が来たときに入れ替える
            // Keep ordinary balances fixed for this round and replace previous regeneration supply at each material's turn.
            foreach (var material in solution.Materials)
            {
                var stock = StockOf(material);
                solution.ExactCredit.TryGetValue(material, out var credit);
                solution.ExactDemand.TryGetValue(material, out var demand);
                stock.RegenerationSupply = previous.SupplyOf(material);
                stock.OrdinaryBalance = credit - stock.RegenerationSupply - (demand - previous.DemandOf(material));
                if (stock.OrdinaryBalance.Sign > 0) HasOrdinarySurplus = true;
            }
        }

        internal MaterialRunRatio Available(MaterialKey material, bool spent)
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
            foreach (var (material, amount) in previous.Outputs()) StockOf(material).RegenerationSupply -= amount;
        }

        internal void Assign(RegenerationRun run, IReadOnlyCollection<MaterialKey> spent)
        {
            foreach (var (material, amount) in run.Inputs())
            {
                var stock = StockOf(material);
                if (spent.Contains(material)) stock.SpentUse += amount;
                else stock.AuxiliaryUse += amount;
            }
            foreach (var (material, amount) in run.Outputs()) StockOf(material).RegenerationSupply += amount;
        }

        private Stock StockOf(MaterialKey material)
        {
            if (_stocks.TryGetValue(material, out var stock)) return stock;
            return _stocks[material] = new Stock();
        }

        private static MaterialRunRatio Positive(MaterialRunRatio amount) => amount.Sign > 0 ? amount : default;

        private sealed class Stock
        {
            public MaterialRunRatio OrdinaryBalance;
            public MaterialRunRatio RegenerationSupply;
            public MaterialRunRatio SpentUse;
            public MaterialRunRatio AuxiliaryUse;
        }
    }
}
