using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    public sealed class MergedListRow
    {
        public ProcessResult Process { get; }
        public MaterialKey Material => Process.Process.Material;

        public MergedListRow(ProcessResult process)
        {
            Process = process;
        }
    }
}
