namespace Core.Master.Validator.Block.Screen
{
    /// <summary>
    /// 本体のブロック画面ID。マスタの blockScreen は文字列で、mod の画面は「modId/名前」の形で足す想定
    /// Vanilla block screen IDs; master blockScreen is a free string, and mod screens are expected as "modId/name"
    /// </summary>
    public static class BlockScreenIds
    {
        public const string None = "None";
        public const string Generic = "Generic";
        public const string Chest = "Chest";
        public const string Machine = "Machine";
        public const string ElectricGenerator = "ElectricGenerator";
        public const string FuelGearGenerator = "FuelGearGenerator";
        public const string GearToElectricGenerator = "GearToElectricGenerator";
        public const string ElectricMiner = "ElectricMiner";
        public const string GearMiner = "GearMiner";
        public const string Pump = "Pump";
        public const string CleanRoomAirFilter = "CleanRoomAirFilter";
        public const string FluidPipe = "FluidPipe";
        public const string FilterSplitter = "FilterSplitter";
        public const string ElectricToGearGenerator = "ElectricToGearGenerator";
        public const string TrainPlatform = "TrainPlatform";
        public const string ElectricPole = "ElectricPole";
        public const string SpaceElevatorBase = "SpaceElevatorBase";
        public const string RocketLaunchPad = "RocketLaunchPad";
    }
}
