using System;
using Game.Gear.Sync.Diff;
using MessagePack;

namespace Game.Gear.Sync.Message
{
    // 1tick分の外部入力の変化の通信形。差分が空でも毎tick送られ、クライアントが複製を1tick進める合図になる
    // Wire form of one tick's external input changes; sent every tick even when empty, as the client's cue to advance its replica one tick
    [MessagePackObject]
    public class GearNetworkTickDiffMessagePack
    {
        [Key(0)] public uint ServerTick { get; set; }
        [Key(1)] public uint TickSequenceId { get; set; }

        // 発電機の出力は歯車番号・回転数・トルクの3列、要求倍率は歯車番号・倍率の2列を、同じ添字で対にする
        // Generator outputs pair gear-index, rpm and torque columns by position; request rates pair gear-index and rate columns the same way
        [Key(2)] public int[] GeneratorGearIndices { get; set; }
        [Key(3)] public float[] GeneratorRpms { get; set; }
        [Key(4)] public float[] GeneratorTorques { get; set; }
        [Key(5)] public int[] TorqueRequestRateGearIndices { get; set; }
        [Key(6)] public float[] TorqueRequestRates { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public GearNetworkTickDiffMessagePack() { }

        public GearNetworkTickDiffMessagePack(uint serverTick, uint tickSequenceId, GearTickDiff diff)
        {
            ServerTick = serverTick;
            TickSequenceId = tickSequenceId;

            // 差分の列は使い回しで余りを持つので、件数ぶんだけ写す
            // The diff's columns are reused and carry slack, so only the counted part is copied
            GeneratorGearIndices = new int[diff.GeneratorOutputCount];
            GeneratorRpms = new float[diff.GeneratorOutputCount];
            GeneratorTorques = new float[diff.GeneratorOutputCount];
            Array.Copy(diff.GeneratorGearIndices, GeneratorGearIndices, diff.GeneratorOutputCount);
            Array.Copy(diff.GeneratorRpms, GeneratorRpms, diff.GeneratorOutputCount);
            Array.Copy(diff.GeneratorTorques, GeneratorTorques, diff.GeneratorOutputCount);
            TorqueRequestRateGearIndices = new int[diff.TorqueRequestRateCount];
            TorqueRequestRates = new float[diff.TorqueRequestRateCount];
            Array.Copy(diff.TorqueRequestRateGearIndices, TorqueRequestRateGearIndices, diff.TorqueRequestRateCount);
            Array.Copy(diff.TorqueRequestRates, TorqueRequestRates, diff.TorqueRequestRateCount);
        }

        public GearTickDiff ToDiff()
        {
            var diff = new GearTickDiff();
            for (var i = 0; i < GeneratorGearIndices.Length; i++) diff.AddGeneratorOutput(GeneratorGearIndices[i], GeneratorRpms[i], GeneratorTorques[i]);
            for (var i = 0; i < TorqueRequestRateGearIndices.Length; i++) diff.AddTorqueRequestRate(TorqueRequestRateGearIndices[i], TorqueRequestRates[i]);
            return diff;
        }
    }
}
