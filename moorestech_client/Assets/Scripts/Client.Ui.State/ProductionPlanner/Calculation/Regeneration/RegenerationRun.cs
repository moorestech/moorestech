using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 再生工程の毎分流量を導出
    /// Derives the per-minute flows for a regeneration process.
    /// </summary>
    internal sealed class RegenerationRun
    {
        private readonly IReadOnlyDictionary<MaterialKey, MaterialRunRatio> _reusedInputsPerRun;

        private readonly IReadOnlyCollection<MaterialKey> _spent;
        private readonly Dictionary<MaterialKey, MaterialRunRatio> _regeneratedInputs = new();

        public RegenerationProcessKey Key { get; }
        public RecipeProcess Process { get; }
        public ProcessModifiers Modifiers { get; }
        public MaterialRunRatio Runs { get; }

        public RegenerationRun(RegenerationProcessKey key, RecipeProcess process, ProcessModifiers modifiers, MaterialRunRatio runs,
            IReadOnlyDictionary<MaterialKey, MaterialRunRatio> reusedInputsPerRun, IReadOnlyCollection<MaterialKey> spent)
        {
            Key = key;
            Process = process;
            Modifiers = modifiers;
            Runs = runs;
            _reusedInputsPerRun = reusedInputsPerRun;
            _spent = spent;
        }

        // 1 回の加工で食う量（モジュールは入力を変えない）
        // Amount consumed per craft (modules do not change inputs)
        public static MaterialRunRatio InputPerRun(RecipeProcess process, MaterialKey input) => MaterialRunRatio.FromDouble(process.Recipe.InputPerCraft(input));

        // 1 回の加工で出る量（生産性モジュールの追加出力を含む）
        // Amount produced per craft (including the productivity module's extra output)
        public static MaterialRunRatio OutputPerRun(RecipeProcess process, ProcessModifiers modifiers, MaterialKey output)
            => MaterialRunRatio.FromDouble(process.Recipe.OutputPerCraft(output)) * MaterialRunRatio.FromDouble(modifiers.YieldOf(output));

        public IEnumerable<(MaterialKey Material, MaterialRunRatio PerMinute)> Inputs()
            => Process.Recipe.Inputs.Select(input => input.Material).Distinct().Select(material => (material, Runs * InputPerRun(Process, material)));

        public IEnumerable<(MaterialKey Material, MaterialRunRatio PerMinute)> Outputs()
            => Process.Recipe.Outputs.Select(output => output.Material).Distinct().Select(material => (material, Runs * OutputPerRun(Process, Modifiers, material)));

        internal IEnumerable<(MaterialKey Material, MaterialRunRatio PerMinute)> CreditedOutputs(ProcessTable table)
            => Outputs().Where(output => table.IsAutoChoice(output.Material));

        internal MaterialRunRatio ReusedInputOf(MaterialKey material)
            => _reusedInputsPerRun.TryGetValue(material, out var perRun) ? perRun * Runs : default;

        // 全工程が確定した時点の共有在庫を、回収原料以外の外部入力へ順に充てる
        // Draw external auxiliary inputs from the final shared regeneration supply in assignment order.
        internal void AllocateInputs(Dictionary<MaterialKey, MaterialRunRatio> available)
        {
            _regeneratedInputs.Clear();
            foreach (var (material, demand) in Inputs())
            {
                if (_spent.Contains(material) || !available.TryGetValue(material, out var supply)) continue;
                var external = demand - ReusedInputOf(material);
                var assigned = supply.CompareTo(external) < 0 ? supply : external;
                _regeneratedInputs[material] = assigned;
                available[material] -= assigned;
            }
        }

        internal MaterialRunRatio RegeneratedInputOf(MaterialKey material)
            => _regeneratedInputs.TryGetValue(material, out var amount) ? amount : default;

        internal RegenerationRun WithRuns(MaterialRunRatio amount) => new(Key, Process, Modifiers, amount, _reusedInputsPerRun, _spent);

        // 素材へ戻した量（毎分）
        // Amount returned to the material per minute
        public MaterialRunRatio Returned => Runs * OutputPerRun(Process, Modifiers, Key.Material);
    }
}
