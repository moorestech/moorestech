using System;

namespace Game.Gear.Sync.Diff
{
    // 1tick分の外部入力の変化。発電機の出力(回転数・トルク)と、消費側の要求トルク倍率を、歯車番号と値の列で持つ
    // One tick's external input changes: generator outputs (rpm, torque) and consumer torque request rates, as columns of gear index and value
    // 記録器が同じ入れ物を使い回すので、毎tickの記録と取り出しは確保しない(列は足りなくなったときだけ倍に伸びる)
    // The recorder reuses the same instance, so per-tick recording and taking allocate nothing (columns only double when they run out)
    public sealed class GearTickDiff
    {
        private const int InitialCapacity = 16;

        public int GeneratorOutputCount { get; private set; }
        public int[] GeneratorGearIndices { get; private set; } = new int[InitialCapacity];
        public float[] GeneratorRpms { get; private set; } = new float[InitialCapacity];
        public float[] GeneratorTorques { get; private set; } = new float[InitialCapacity];

        public int TorqueRequestRateCount { get; private set; }
        public int[] TorqueRequestRateGearIndices { get; private set; } = new int[InitialCapacity];
        public float[] TorqueRequestRates { get; private set; } = new float[InitialCapacity];

        public bool IsEmpty => GeneratorOutputCount == 0 && TorqueRequestRateCount == 0;

        public void AddGeneratorOutput(int gearIndex, float rpm, float torque)
        {
            if (GeneratorOutputCount == GeneratorGearIndices.Length) GrowGeneratorColumns();
            GeneratorGearIndices[GeneratorOutputCount] = gearIndex;
            GeneratorRpms[GeneratorOutputCount] = rpm;
            GeneratorTorques[GeneratorOutputCount] = torque;
            GeneratorOutputCount++;
        }

        public void AddTorqueRequestRate(int gearIndex, float rate)
        {
            if (TorqueRequestRateCount == TorqueRequestRateGearIndices.Length) GrowTorqueRequestRateColumns();
            TorqueRequestRateGearIndices[TorqueRequestRateCount] = gearIndex;
            TorqueRequestRates[TorqueRequestRateCount] = rate;
            TorqueRequestRateCount++;
        }

        public void Clear()
        {
            GeneratorOutputCount = 0;
            TorqueRequestRateCount = 0;
        }

        private void GrowGeneratorColumns()
        {
            var capacity = GeneratorGearIndices.Length * 2;
            var indices = new int[capacity];
            var rpms = new float[capacity];
            var torques = new float[capacity];
            Array.Copy(GeneratorGearIndices, indices, GeneratorOutputCount);
            Array.Copy(GeneratorRpms, rpms, GeneratorOutputCount);
            Array.Copy(GeneratorTorques, torques, GeneratorOutputCount);
            GeneratorGearIndices = indices;
            GeneratorRpms = rpms;
            GeneratorTorques = torques;
        }

        private void GrowTorqueRequestRateColumns()
        {
            var capacity = TorqueRequestRateGearIndices.Length * 2;
            var indices = new int[capacity];
            var rates = new float[capacity];
            Array.Copy(TorqueRequestRateGearIndices, indices, TorqueRequestRateCount);
            Array.Copy(TorqueRequestRates, rates, TorqueRequestRateCount);
            TorqueRequestRateGearIndices = indices;
            TorqueRequestRates = rates;
        }
    }
}
