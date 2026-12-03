using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    public sealed class MergedListRow
    {
        public ProcessResult Process { get; }
        public double ReceivedByproductPerMinute { get; }
        public MaterialKey Material => Process.Process.Material;

        internal MergedListRow(ProcessResult process, double receivedByproductPerMinute)
        {
            Process = process;
            ReceivedByproductPerMinute = receivedByproductPerMinute;
        }
    }
}
