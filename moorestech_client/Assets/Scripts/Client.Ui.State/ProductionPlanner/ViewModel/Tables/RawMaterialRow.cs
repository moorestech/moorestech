using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    public sealed class RawMaterialRow
    {
        public MaterialKey Material { get; }
        public ProcessResult Process { get; }
        public double PerMinute { get; }

        public RawMaterialRow(MaterialKey material, ProcessResult process, double perMinute)
        {
            Material = material;
            Process = process;
            PerMinute = perMinute;
        }
    }
}
