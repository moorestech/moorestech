using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    public sealed class RawMaterialRow
    {
        public MaterialKey Material => Process.Process.Material;
        public ProcessResult Process { get; }
        public double PerMinute => Process.ProducedPerMinute;

        internal RawMaterialRow(ProcessResult process)
        {
            Process = process;
        }
    }
}
