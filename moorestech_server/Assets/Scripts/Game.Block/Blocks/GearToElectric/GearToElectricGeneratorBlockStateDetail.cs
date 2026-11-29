using System;
using Game.EnergySystem;
using MessagePack;

namespace Game.Block.Blocks.GearToElectric
{
    // 回転発電機の画面が読む発電の状態。回転数・トルクは歯車の複製から読むので載せない
    // The generation state read by the rotary generator screen; rpm and torque are read from the gear replica and are not carried
    [Serializable]
    [MessagePackObject]
    public class GearToElectricGeneratorBlockStateDetail
    {
        public const string GearGeneratorBlockStateDetailKey = "GearToElectricGenerator";

        // 直近の電力tickで網へ渡した電力
        // Power handed to the network on the latest electric tick
        [Key(8)] public float GeneratedElectricPower { get; set; }

        [Key(10)] public GearToElectricGenerationState GenerationState { get; set; }

        public GearToElectricGeneratorBlockStateDetail(ElectricPower suppliedPower, GearToElectricGenerationState generationState)
        {
            GeneratedElectricPower = suppliedPower.AsPrimitive();
            GenerationState = generationState;
        }

        [Obsolete("Deserialize only")]
        public GearToElectricGeneratorBlockStateDetail()
        {
        }
    }
}
