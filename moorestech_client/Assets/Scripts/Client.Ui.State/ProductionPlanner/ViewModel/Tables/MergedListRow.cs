using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    public sealed class MergedListRow
    {
        public ProcessResult Process { get; }
        public double ReceivedByproductPerMinute { get; }
        public double AvailablePerMinute { get; }
        public MaterialKey Material => Process.Process.Material;
        public IReadOnlyList<MaterialKey> SpentInputs { get; }

        internal MergedListRow(ProcessResult process, double receivedByproductPerMinute, double availablePerMinute)
        {
            Process = process;
            ReceivedByproductPerMinute = receivedByproductPerMinute;
            AvailablePerMinute = availablePerMinute;
            SpentInputs = process.Regeneration is {} run ? run.SpentInputs.ToArray() : Array.Empty<MaterialKey>();
        }
    }
}
