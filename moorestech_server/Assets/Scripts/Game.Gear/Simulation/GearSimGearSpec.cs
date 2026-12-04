namespace Game.Gear.Simulation
{
    // 歯車1つの、再構築まで変わらない形と、その時点の外部入力(要求倍率・発電の回転数とトルク)
    // One gear's shape, fixed until a rebuild, plus its external inputs at that moment (request rate, generated rpm and torque)
    public readonly struct GearSimGearSpec
    {
        public readonly int BlockInstanceId;
        public readonly bool HasTeeth;
        public readonly int TeethCount;
        public readonly bool IsGenerator;
        public readonly bool GenerateIsClockwise;
        public readonly GearSimConsumption Consumption;
        public readonly float TorqueRequestRate;
        public readonly float GenerateRpm;
        public readonly float GenerateTorque;

        public GearSimGearSpec(int blockInstanceId, bool hasTeeth, int teethCount, bool isGenerator, bool generateIsClockwise, GearSimConsumption consumption, float torqueRequestRate, float generateRpm, float generateTorque)
        {
            BlockInstanceId = blockInstanceId;
            HasTeeth = hasTeeth;
            TeethCount = teethCount;
            IsGenerator = isGenerator;
            GenerateIsClockwise = generateIsClockwise;
            Consumption = consumption;
            TorqueRequestRate = torqueRequestRate;
            GenerateRpm = generateRpm;
            GenerateTorque = generateTorque;
        }
    }
}
