namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 2026-11-29 時点の本番コード(要求トルクの累乗が Mathf.Pow のとき)が出した記録。累乗の置き換えと計算の載せ替え後も同じ記録になることを確かめる正解
    // The record produced by the production code as of 2026-11-29 (required-torque power still Mathf.Pow); the reference the power replacement and the rewritten computation must reproduce
    public static class GearCharacterizationRpmRangeGolden
    {
        public static readonly string[] GeneratorRpmSweep = {
            "x0.25_0.machine|2.5|0.00125000009|cw|0.00312500028|0.5|0.00625000056|None",
            "x0.25_0.generator|2.5|0.2|cw|0.00312500028|0.5|0.00625000056|None",
            "x0.25_1.machine|2.5|0.00125000009|cw|0.00312500028|0.5|0.00625000056|None",
            "x0.25_1.generator|2.5|0.2|cw|0.00312500028|0.5|0.00625000056|None",
            "x0.5_0.machine|5|0.00500000035|cw|0.0250000022|1|0.0250000022|None",
            "x0.5_0.generator|5|0.2|cw|0.0250000022|1|0.0250000022|None",
            "x0.5_1.machine|5|0.00500000035|cw|0.0250000022|1|0.0250000022|None",
            "x0.5_1.generator|5|0.2|cw|0.0250000022|1|0.0250000022|None",
            "x1.5_0.machine|15|0.03803073|cw|0.5704609|3|0.190153643|None",
            "x1.5_0.generator|15|0.2|cw|0.5704609|3|0.190153643|None",
            "x1.5_1.machine|15|0.03803073|cw|0.5704609|3|0.190153643|None",
            "x1.5_1.generator|15|0.2|cw|0.5704609|3|0.190153643|None",
            "x2.5_0.machine|25|0.08546041|cw|2.13651013|5|0.427302033|None",
            "x2.5_0.generator|25|0.2|cw|2.13651013|5|0.427302033|None",
            "x2.5_1.machine|25|0.08546041|cw|2.13651013|5|0.427302033|None",
            "x2.5_1.generator|25|0.2|cw|2.13651013|5|0.427302033|None",
        };
        public static readonly string[] OverloadRecovery = {
            "overloaded0.machine|0|0|cw|1|0.6|0|OverRequirePower",
            "overloaded0.generator|0|0|cw|1|0.6|0|OverRequirePower",
            "overloaded1.machine|0|0|cw|1|0.6|0|OverRequirePower",
            "overloaded1.generator|0|0|cw|1|0.6|0|OverRequirePower",
            "recovered0.machine|10|0.1|cw|1|2|0.5|None",
            "recovered0.generator|10|0.2|cw|1|2|0.5|None",
            "recovered1.machine|10|0.1|cw|1|2|0.5|None",
            "recovered1.generator|10|0.2|cw|1|2|0.5|None",
        };
        public static readonly string[] RequiredTorqueFormula = {
            "standard@0|0|0",
            "standard@1|0|0",
            "standard@1.999|0|0",
            "standard@2|0.004|0.1",
            "standard@2.5|0.00625|0.125",
            "standard@5|0.025|0.25",
            "standard@7.5|0.0562500022|0.375",
            "standard@9.99|0.099800095|0.499499977",
            "standard@10|0.1|0.5",
            "standard@10.01|0.10015855|0.5005",
            "standard@12.5|0.142430291|0.625",
            "standard@15|0.190153643|0.75",
            "standard@25|0.427302033|1.25",
            "standard@40|0.9000468|2",
            "standard@100|3.84591842|5",
            "fractional@0|0|0",
            "fractional@1|0|0",
            "fractional@1.999|0|0",
            "fractional@2|0.370220363|0.1",
            "fractional@2.5|0.494815469|0.125",
            "fractional@5|1.21837854|0.25",
            "fractional@7.5|2.06395817|0.375",
            "fractional@9.99|2.99610043|0.499499977",
            "fractional@10|3|0.5",
            "fractional@10.01|3.00810742|0.5005",
            "fractional@12.5|5.47997141|0.625",
            "fractional@15|8.965359|0.75",
            "fractional@25|35.608963|1.25",
            "fractional@40|126.67276|2",
            "fractional@100|1503.56189|5",
        };
    }
}
