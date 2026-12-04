using System;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Game.Gear.Sync.State;
using Game.Gear.Tick;
using MessagePack;

namespace Game.Gear.Sync.Message
{
    // 歯車網の全量の通信形。再構築tickの送信では連番を消費し、途中参加の送信では発行済み最新の連番をウォーターマークとして載せる
    // Wire form of the gear full state; a rebuild-tick send consumes a sequence id, a join-time send carries the latest issued id as a watermark
    // 歯車・接続・網をそれぞれ項目ごとの列で持ち、同じ添字で対にする
    // Gears, connections and networks are carried as per-field columns paired by position
    [MessagePackObject]
    public class GearNetworkFullStateMessagePack
    {
        [Key(0)] public uint ServerTick { get; set; }
        [Key(1)] public uint TickSequenceId { get; set; }

        [Key(2)] public int[] GearBlockInstanceIds { get; set; }
        [Key(3)] public bool[] GearHasTeeth { get; set; }
        [Key(4)] public int[] GearTeethCounts { get; set; }
        [Key(5)] public bool[] GearIsGenerator { get; set; }
        [Key(6)] public bool[] GearGenerateIsClockwise { get; set; }
        [Key(7)] public bool[] GearConsumptionEnabled { get; set; }
        [Key(8)] public float[] GearBaseRpms { get; set; }
        [Key(9)] public float[] GearMinimumRpms { get; set; }
        [Key(10)] public float[] GearBaseTorques { get; set; }
        [Key(11)] public float[] GearTorqueExponentsUnder { get; set; }
        [Key(12)] public float[] GearTorqueExponentsOver { get; set; }
        [Key(13)] public float[] GearTorqueRequestRates { get; set; }
        [Key(14)] public float[] GearGenerateRpms { get; set; }
        [Key(15)] public float[] GearGenerateTorques { get; set; }

        [Key(16)] public int[] ConnectionStarts { get; set; }
        [Key(17)] public int[] ConnectionTargets { get; set; }
        [Key(18)] public bool[] ConnectionIsReverse { get; set; }

        [Key(19)] public bool[] NetworkDirty { get; set; }
        [Key(20)] public bool[] NetworkHasOrigin { get; set; }
        [Key(21)] public int[] NetworkOriginGearIndices { get; set; }
        [Key(22)] public bool[] NetworkIsStopped { get; set; }
        [Key(23)] public GearNetworkStopReason[] NetworkStopReasons { get; set; }
        [Key(24)] public float[] NetworkDemandPowers { get; set; }
        [Key(25)] public float[] NetworkAvailablePowers { get; set; }
        [Key(26)] public float[] NetworkLoadRates { get; set; }
        [Key(27)] public float[] NetworkOriginRpms { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public GearNetworkFullStateMessagePack() { }

        public GearNetworkFullStateMessagePack(uint serverTick, uint tickSequenceId, GearNetworkFullState fullState)
        {
            ServerTick = serverTick;
            TickSequenceId = tickSequenceId;

            var gearCount = fullState.Gears.Length;
            GearBlockInstanceIds = new int[gearCount];
            GearHasTeeth = new bool[gearCount];
            GearTeethCounts = new int[gearCount];
            GearIsGenerator = new bool[gearCount];
            GearGenerateIsClockwise = new bool[gearCount];
            GearConsumptionEnabled = new bool[gearCount];
            GearBaseRpms = new float[gearCount];
            GearMinimumRpms = new float[gearCount];
            GearBaseTorques = new float[gearCount];
            GearTorqueExponentsUnder = new float[gearCount];
            GearTorqueExponentsOver = new float[gearCount];
            GearTorqueRequestRates = new float[gearCount];
            GearGenerateRpms = new float[gearCount];
            GearGenerateTorques = new float[gearCount];
            for (var i = 0; i < gearCount; i++)
            {
                var gear = fullState.Gears[i];
                GearBlockInstanceIds[i] = gear.BlockInstanceId;
                GearHasTeeth[i] = gear.HasTeeth;
                GearTeethCounts[i] = gear.TeethCount;
                GearIsGenerator[i] = gear.IsGenerator;
                GearGenerateIsClockwise[i] = gear.GenerateIsClockwise;
                GearConsumptionEnabled[i] = gear.Consumption.IsEnabled;
                GearBaseRpms[i] = gear.Consumption.BaseRpm;
                GearMinimumRpms[i] = gear.Consumption.MinimumRpm;
                GearBaseTorques[i] = gear.Consumption.BaseTorque;
                GearTorqueExponentsUnder[i] = gear.Consumption.TorqueExponentUnder;
                GearTorqueExponentsOver[i] = gear.Consumption.TorqueExponentOver;
                GearTorqueRequestRates[i] = gear.TorqueRequestRate;
                GearGenerateRpms[i] = gear.GenerateRpm;
                GearGenerateTorques[i] = gear.GenerateTorque;
            }

            ConnectionStarts = fullState.ConnectionStarts;
            ConnectionTargets = fullState.ConnectionTargets;
            ConnectionIsReverse = fullState.ConnectionIsReverse;

            var networkCount = fullState.Networks.Length;
            NetworkDirty = new bool[networkCount];
            NetworkHasOrigin = new bool[networkCount];
            NetworkOriginGearIndices = new int[networkCount];
            NetworkIsStopped = new bool[networkCount];
            NetworkStopReasons = new GearNetworkStopReason[networkCount];
            NetworkDemandPowers = new float[networkCount];
            NetworkAvailablePowers = new float[networkCount];
            NetworkLoadRates = new float[networkCount];
            NetworkOriginRpms = new float[networkCount];
            for (var n = 0; n < networkCount; n++)
            {
                var network = fullState.Networks[n];
                NetworkDirty[n] = network.IsDirty;
                NetworkHasOrigin[n] = network.HasOrigin;
                NetworkOriginGearIndices[n] = network.OriginGearIndex;
                NetworkIsStopped[n] = network.State.IsStopped;
                NetworkStopReasons[n] = network.State.StopReason;
                NetworkDemandPowers[n] = network.State.DemandPower;
                NetworkAvailablePowers[n] = network.State.AvailablePower;
                NetworkLoadRates[n] = network.State.NetworkLoadRate;
                NetworkOriginRpms[n] = network.State.OriginRpm;
            }
        }

        public GearNetworkFullState ToFullState()
        {
            var gears = new GearSimGearSpec[GearBlockInstanceIds.Length];
            for (var i = 0; i < gears.Length; i++)
            {
                var consumption = new GearSimConsumption(GearConsumptionEnabled[i], GearBaseRpms[i], GearMinimumRpms[i], GearBaseTorques[i], GearTorqueExponentsUnder[i], GearTorqueExponentsOver[i]);
                gears[i] = new GearSimGearSpec(GearBlockInstanceIds[i], GearHasTeeth[i], GearTeethCounts[i], GearIsGenerator[i], GearGenerateIsClockwise[i], consumption, GearTorqueRequestRates[i], GearGenerateRpms[i], GearGenerateTorques[i]);
            }

            var networks = new GearNetworkSnapshot[NetworkDirty.Length];
            for (var n = 0; n < networks.Length; n++)
            {
                var state = new GearNetworkRuntimeState(NetworkIsStopped[n], NetworkStopReasons[n], NetworkDemandPowers[n], NetworkAvailablePowers[n], NetworkLoadRates[n], NetworkOriginRpms[n]);
                networks[n] = new GearNetworkSnapshot(NetworkDirty[n], NetworkHasOrigin[n], NetworkOriginGearIndices[n], state);
            }
            return new GearNetworkFullState(gears, ConnectionStarts, ConnectionTargets, ConnectionIsReverse, networks);
        }
    }
}
