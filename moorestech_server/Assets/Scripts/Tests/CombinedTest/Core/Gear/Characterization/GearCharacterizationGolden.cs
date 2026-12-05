namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 2026-11-29 時点の本番コード(歯車網の計算を作り直す前)が出した記録。計算の載せ替え後も同じ記録になることを確かめる正解
    // The record produced by the production code as of 2026-11-29 (before the gear computation rewrite); the reference the rewritten computation must reproduce
    public static class GearCharacterizationGolden
    {
        public static readonly string[] GeneratorStartStop = {
            "run0.machine|10|0.0200000014|cw|0.200000018|2|0.100000009|None",
            "run0.generator|10|0.2|cw|0.200000018|2|0.100000009|None",
            "run1.machine|10|0.0200000014|cw|0.200000018|2|0.100000009|None",
            "run1.generator|10|0.2|cw|0.200000018|2|0.100000009|None",
            "run2.machine|10|0.0200000014|cw|0.200000018|2|0.100000009|None",
            "run2.generator|10|0.2|cw|0.200000018|2|0.100000009|None",
            "stop0.machine|0|0|cw|0|0|0|NoGeneration",
            "stop0.generator|0|0|cw|0|0|0|NoGeneration",
            "stop1.machine|0|0|cw|0|0|0|NoGeneration",
            "stop1.generator|0|0|cw|0|0|0|NoGeneration",
            "restart0.machine|10|0.0200000014|cw|0.200000018|2|0.100000009|None",
            "restart0.generator|10|0.2|cw|0.200000018|2|0.100000009|None",
            "restart1.machine|10|0.0200000014|cw|0.200000018|2|0.100000009|None",
            "restart1.generator|10|0.2|cw|0.200000018|2|0.100000009|None",
        };
        public static readonly string[] ConsumerDemandChange = {
            "idle0.machine|10|0.0200000014|cw|0.200000018|0.6|0.333333343|None",
            "idle0.generator|10|0.0600000024|cw|0.200000018|0.6|0.333333343|None",
            "idle1.machine|10|0.0200000014|cw|0.200000018|0.6|0.333333343|None",
            "idle1.generator|10|0.0600000024|cw|0.200000018|0.6|0.333333343|None",
            "processing0.machine|0|0|cw|1|0.6|0|OverRequirePower",
            "processing0.generator|0|0|cw|1|0.6|0|OverRequirePower",
            "processing1.machine|0|0|cw|1|0.6|0|OverRequirePower",
            "processing1.generator|0|0|cw|1|0.6|0|OverRequirePower",
            "processing2.machine|0|0|cw|1|0.6|0|OverRequirePower",
            "processing2.generator|0|0|cw|1|0.6|0|OverRequirePower",
            "processing3.machine|0|0|cw|1|0.6|0|OverRequirePower",
            "processing3.generator|0|0|cw|1|0.6|0|OverRequirePower",
        };
        public static readonly string[] RebuildOnRemoveAndAdd = {
            "connected0.generator|10|1000000|cw|181.009369|1E+07|1.81009364E-05|None",
            "connected0.bigGear|10|0|cw|181.009369|1E+07|1.81009364E-05|None",
            "connected0.smallGear|20|9.000468|ccw|181.009369|1E+07|1.81009364E-05|None",
            "connected1.generator|10|1000000|cw|181.009369|1E+07|1.81009364E-05|None",
            "connected1.bigGear|10|0|cw|181.009369|1E+07|1.81009364E-05|None",
            "connected1.smallGear|20|9.000468|ccw|181.009369|1E+07|1.81009364E-05|None",
            "removed0.generator|10|1000000|cw|0|1E+07|0|None",
            "removed0.bigGear|0|0|cw|0|0|0|NoGenerator",
            "removed0.smallGear|0|0|cw|0|0|0|NoGenerator",
            "removed1.generator|10|1000000|cw|0|1E+07|0|None",
            "removed1.bigGear|0|0|cw|0|0|0|NoGenerator",
            "removed1.smallGear|0|0|cw|0|0|0|NoGenerator",
            "readded0.generator|10|1000000|cw|181.009369|1E+07|1.81009364E-05|None",
            "readded0.bigGear|10|0|cw|181.009369|1E+07|1.81009364E-05|None",
            "readded0.smallGear|20|9.000468|ccw|181.009369|1E+07|1.81009364E-05|None",
            "readded1.generator|10|1000000|cw|181.009369|1E+07|1.81009364E-05|None",
            "readded1.bigGear|10|0|cw|181.009369|1E+07|1.81009364E-05|None",
            "readded1.smallGear|20|9.000468|ccw|181.009369|1E+07|1.81009364E-05|None",
        };
        public static readonly string[] LockedByRatioConflict = {
            "free.smallGear|20|9.000468|ccw|181.009369|1E+07|1.81009364E-05|None",
            "locked0.generator|0|0|cw|0|0|0|Rocked",
            "locked0.bigGear|0|0|cw|0|0|0|Rocked",
            "locked0.smallGear|0|0|ccw|0|0|0|Rocked",
            "locked1.generator|0|0|cw|0|0|0|Rocked",
            "locked1.bigGear|0|0|cw|0|0|0|Rocked",
            "locked1.smallGear|0|0|ccw|0|0|0|Rocked",
        };
    }
}
