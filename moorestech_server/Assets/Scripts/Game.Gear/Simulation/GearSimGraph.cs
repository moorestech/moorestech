using System;
using System.Collections.Generic;
using Game.Gear.Common;
using Game.Gear.Tick;

namespace Game.Gear.Simulation
{
    // ワールドを持たない歯車網の全体。歯車・接続・網を配列で持ち、サーバーとクライアントの複製が同じ型を使う
    // The whole gear world without a world reference: gears, connections and networks as arrays, the same type on the server and in the client replica
    // 歯車はBlockInstanceId昇順。再構築のたびに丸ごと作り直し、tick中に配列の長さは変わらない
    // Gears are in ascending BlockInstanceId order; the whole object is rebuilt per topology rebuild and no array changes length during ticks
    public sealed class GearSimGraph
    {
        // 歯車の形(再構築まで不変)
        // Gear shapes, fixed until a rebuild
        public readonly int[] GearBlockInstanceIds;
        public readonly bool[] GearHasTeeth;
        public readonly int[] GearTeethCounts;
        public readonly bool[] GearIsGenerator;
        public readonly bool[] GearGenerateIsClockwise;
        public readonly GearSimConsumption[] GearConsumptions;
        public readonly int[] GearNetworkIndices;

        // 外部入力(差分で書き換わる)
        // External inputs, rewritten by diffs
        public readonly float[] GearTorqueRequestRates;
        public readonly float[] GearGenerateRpms;
        public readonly float[] GearGenerateTorques;

        // 接続。歯車gの接続は ConnectionStarts[g] から ConnectionStarts[g+1] の手前まで
        // Connections; gear g owns the range from ConnectionStarts[g] up to ConnectionStarts[g+1]
        public readonly int[] ConnectionStarts;
        public readonly int[] ConnectionTargets;
        public readonly bool[] ConnectionIsReverse;

        // 網。網nの歯車は NetworkGears の NetworkGearStarts[n] から NetworkGearStarts[n+1] の手前まで(番号昇順)
        // Networks; network n owns NetworkGears from NetworkGearStarts[n] up to NetworkGearStarts[n+1], in ascending gear index
        public readonly int[] NetworkGearStarts;
        public readonly int[] NetworkGears;
        public readonly bool[] NetworkDirty;
        public readonly GearNetworkRuntimeState[] NetworkStates;

        // 回転比の探索結果。原点を持たない網(NetworkHasOrigin が false)は探索結果を持たず、NetworkOriginGears の値は意味を持たない(0)
        // Rotation traversal results; a network without an origin (NetworkHasOrigin false) holds none and its NetworkOriginGears value is meaningless (0)
        public readonly bool[] NetworkHasOrigin;
        public readonly int[] NetworkOriginGears;
        public readonly bool[] NetworkHasDirectionConflict;
        public readonly int[] NetworkConflictStarts;
        public readonly int[] NetworkConflictCounts;
        public readonly float[] RatioConflicts;
        public readonly bool[] GearHasRotation;
        public readonly float[] GearSignedRatios;

        // 探索用のスタック。毎tickの確保を避けるため網と一緒に持つ
        // Traversal stacks kept with the graph so no tick allocates
        internal readonly int[] TraversalStackGears;
        internal readonly int[] TraversalStackCursors;

        private readonly Dictionary<int, int> _gearIndexByBlockInstanceId;

        public int GearCount => GearBlockInstanceIds.Length;
        public int NetworkCount => NetworkDirty.Length;

        internal GearSimGraph(GearSimGearSpec[] gears, int[] connectionStarts, int[] connectionTargets, bool[] connectionIsReverse, int[] gearNetworkIndices, int[] networkGearStarts, int[] networkGears, int[] networkConflictStarts)
        {
            var gearCount = gears.Length;
            var networkCount = networkGearStarts.Length - 1;
            GearBlockInstanceIds = new int[gearCount];
            GearHasTeeth = new bool[gearCount];
            GearTeethCounts = new int[gearCount];
            GearIsGenerator = new bool[gearCount];
            GearGenerateIsClockwise = new bool[gearCount];
            GearConsumptions = new GearSimConsumption[gearCount];
            GearTorqueRequestRates = new float[gearCount];
            GearGenerateRpms = new float[gearCount];
            GearGenerateTorques = new float[gearCount];
            GearHasRotation = new bool[gearCount];
            GearSignedRatios = new float[gearCount];
            TraversalStackGears = new int[gearCount];
            TraversalStackCursors = new int[gearCount];
            _gearIndexByBlockInstanceId = new Dictionary<int, int>(gearCount);
            for (var i = 0; i < gearCount; i++)
            {
                GearBlockInstanceIds[i] = gears[i].BlockInstanceId;
                GearHasTeeth[i] = gears[i].HasTeeth;
                GearTeethCounts[i] = gears[i].TeethCount;
                GearIsGenerator[i] = gears[i].IsGenerator;
                GearGenerateIsClockwise[i] = gears[i].GenerateIsClockwise;
                GearConsumptions[i] = gears[i].Consumption;
                GearTorqueRequestRates[i] = gears[i].TorqueRequestRate;
                GearGenerateRpms[i] = gears[i].GenerateRpm;
                GearGenerateTorques[i] = gears[i].GenerateTorque;
                _gearIndexByBlockInstanceId.Add(gears[i].BlockInstanceId, i);
            }

            ConnectionStarts = connectionStarts;
            ConnectionTargets = connectionTargets;
            ConnectionIsReverse = connectionIsReverse;
            GearNetworkIndices = gearNetworkIndices;
            NetworkGearStarts = networkGearStarts;
            NetworkGears = networkGears;
            NetworkConflictStarts = networkConflictStarts;
            NetworkConflictCounts = new int[networkCount];
            RatioConflicts = new float[connectionTargets.Length];
            NetworkStates = new GearNetworkRuntimeState[networkCount];
            NetworkHasDirectionConflict = new bool[networkCount];
            NetworkDirty = new bool[networkCount];
            NetworkHasOrigin = new bool[networkCount];
            NetworkOriginGears = new int[networkCount];

            // 作りたての網は全て「未計算・原点なし」。最初のStepが全部を計算する
            // A fresh graph has every network uncomputed with no origin; the first Step computes them all
            for (var n = 0; n < networkCount; n++) NetworkDirty[n] = true;
        }

        public static GearSimGraph CreateEmpty()
        {
            return GearSimGraphBuilder.Build(Array.Empty<GearSimGearSpec>(), new[] { 0 }, Array.Empty<int>(), Array.Empty<bool>());
        }

        public bool TryGetGearIndex(int blockInstanceId, out int gearIndex)
        {
            return _gearIndexByBlockInstanceId.TryGetValue(blockInstanceId, out gearIndex);
        }

        // 符号付きの回転比と、Stepで確定した原点の回転数から、歯車の回転数と向きを出す。停止中は回転数0(向きは保つ)
        // Derives a gear's rpm and direction from its signed ratio and the origin rpm settled at Step; rpm is 0 while stopped (direction kept)
        // 未計算・原点なし・探索が届かなかった歯車は false(回転数0・時計回り)
        // Returns false (rpm 0, clockwise) for an uncomputed network, a network without an origin, or a gear the traversal never reached
        public bool TryResolveRotation(int gearIndex, out float rpm, out bool isClockwise)
        {
            rpm = 0f;
            isClockwise = true;
            var networkIndex = GearNetworkIndices[gearIndex];
            if (!NetworkHasOrigin[networkIndex]) return false;
            if (!GearHasRotation[gearIndex]) return false;

            var ratio = GearSignedRatios[gearIndex];
            var originClockwise = GearGenerateIsClockwise[NetworkOriginGears[networkIndex]];
            isClockwise = ratio >= 0f ? originClockwise : !originClockwise;
            var state = NetworkStates[networkIndex];
            rpm = state.IsStopped ? 0f : Math.Abs(ratio) * state.OriginRpm;
            return true;
        }

        // 回転数・向き・トルク・役割をまとめて読む。発電機は発電トルク、消費側は今の回転数での要求トルク(倍率込み)
        // Reads rpm, direction, torque and role together: a generator reports generated torque, a consumer the required torque at its rpm including the request rate
        public GearRotationReading ReadGear(int gearIndex)
        {
            var role = GearIsGenerator[gearIndex] ? GearRole.Generator : GearRole.Consumer;
            if (!TryResolveRotation(gearIndex, out var rpm, out var isClockwise)) return new GearRotationReading(isClockwise, 0f, 0f, role);
            if (rpm <= 0f) return new GearRotationReading(isClockwise, rpm, 0f, role);

            var torque = GearIsGenerator[gearIndex]
                ? GearGenerateTorques[gearIndex]
                : GearSimTorqueFormula.CalcConsumerTorque(GearConsumptions[gearIndex], rpm, GearTorqueRequestRates[gearIndex]);
            return new GearRotationReading(isClockwise, rpm, torque, role);
        }

        // 網の集計(需要・供給・負荷率・停止理由)。サーバーの網の読み口とクライアントのUIが同じ組み立てを使う
        // The network aggregate (demand, supply, load rate, stop reason); the server's network view and the client UI share this assembly
        public GearNetworkInfo ReadNetworkInfo(int networkIndex)
        {
            var state = NetworkStates[networkIndex];
            return new GearNetworkInfo(state.DemandPower, state.AvailablePower, state.NetworkLoadRate, state.StopReason);
        }
    }
}
