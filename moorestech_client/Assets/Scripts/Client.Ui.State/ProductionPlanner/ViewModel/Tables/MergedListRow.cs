using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    public sealed class MergedListRow
    {
        public ProcessResult Process { get; }
        public double ReceivedByproductPerMinute { get; }
        public double RegeneratedPerMinute { get; }
        public double AvailablePerMinute { get; }
        public MaterialKey Material => Process.Process.Material;

        internal MergedListRow(ProcessResult process, double receivedByproductPerMinute, double regeneratedPerMinute, double availablePerMinute)
        {
            Process = process;
            ReceivedByproductPerMinute = receivedByproductPerMinute;
            RegeneratedPerMinute = regeneratedPerMinute;
            AvailablePerMinute = availablePerMinute;
        }
    }
}
