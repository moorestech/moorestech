using System;
using Game.EnergySystem;
using MessagePack;

namespace Game.Block.Blocks.ElectricToGear
{
    // 回転生成機の画面が読む充電と出力モードの状態。回転数・トルクは歯車の複製から読むので載せない
    // The charge and output-mode state read by the rotation generator screen; rpm and torque are read from the gear replica and are not carried
    [Serializable]
    [MessagePackObject]
    public class ElectricToGearGeneratorBlockStateDetail
    {
        public const string BlockStateDetailKey = "ElectricToGearGenerator";

        [Key(7)] public int SelectedIndex { get; set; }

        // 直近の電力tickで充電した直後の比率（ロード・モード変更時はクランプ後の残量 / 容量）
        // Charge rate right after the latest electric tick (clamped remainder / capacity on load or mode change)
        [Key(8)] public float ElectricFulfillmentRate { get; set; }

        // 直近の電力tickで充電に消費した電力
        // Power consumed for charging on the latest electric tick
        [Key(9)] public float ConsumedElectricPower { get; set; }

        [Key(10)] public float BatteryRemaining { get; set; }

        public ElectricToGearGeneratorBlockStateDetail(int selectedIndex, float chargeRate, ElectricPower consumedPower, float batteryRemaining)
        {
            SelectedIndex = selectedIndex;
            ElectricFulfillmentRate = chargeRate;
            ConsumedElectricPower = consumedPower.AsPrimitive();
            BatteryRemaining = batteryRemaining;
        }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ElectricToGearGeneratorBlockStateDetail()
        {
        }
    }
}
