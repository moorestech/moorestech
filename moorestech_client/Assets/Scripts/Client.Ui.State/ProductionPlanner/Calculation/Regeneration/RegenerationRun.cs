using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 再生工程1つ（工程キー・再生レシピ・モジュール倍率・毎分の加工回数）と、その流量の導出
    /// One regeneration process (key, recycling recipe, module multipliers, crafts per minute) and the derivation of its flows
    /// </summary>
    internal sealed class RegenerationRun
    {
        private readonly IReadOnlyDictionary<MaterialKey, MaterialRunRatio> _reusedInputsPerRun;

        public RegenerationProcessKey Key { get; }
        public RecipeProcess Process { get; }
        public ProcessModifiers Modifiers { get; }
        public MaterialRunRatio Runs { get; }

        public RegenerationRun(RegenerationProcessKey key, RecipeProcess process, ProcessModifiers modifiers, MaterialRunRatio runs,
            IReadOnlyDictionary<MaterialKey, MaterialRunRatio> reusedInputsPerRun)
        {
            Key = key;
            Process = process;
            Modifiers = modifiers;
            Runs = runs;
            _reusedInputsPerRun = reusedInputsPerRun;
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

        // 素材へ戻した量（毎分）
        // Amount returned to the material per minute
        public MaterialRunRatio Returned => Runs * OutputPerRun(Process, Modifiers, Key.Material);
    }
}
