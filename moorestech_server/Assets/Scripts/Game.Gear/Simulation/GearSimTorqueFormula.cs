using ClassLibrary;

namespace Game.Gear.Simulation
{
    // 回転数から要求トルクを出す式。サーバーの歯車コンポーネントとクライアントの複製が同じ関数を呼ぶ
    // The formula from rpm to required torque; the server's gear components and the client replica call this same function
    public static class GearSimTorqueFormula
    {
        // 要求倍率は掛けない素の要求トルク。倍率は呼び手が掛ける
        // The bare required torque without the request rate; the caller multiplies the rate
        public static float CalcRequiredTorque(in GearSimConsumption consumption, float rpm)
        {
            if (!consumption.IsEnabled) return 0f;
            if (rpm < consumption.MinimumRpm) return 0f;
            if (consumption.BaseRpm <= 0f) return 0f;

            var x = rpm / consumption.BaseRpm;
            var exp = x <= 1f ? consumption.TorqueExponentUnder : consumption.TorqueExponentOver;
            // 累乗は実行環境の数学ライブラリでなく自作の関数で出す(サーバーとクライアントで同じビット列にするため)
            // The power comes from the hand-built function, not the platform math library, so server and client get the same bits
            return consumption.BaseTorque * DeterministicMath.Pow(x, exp);
        }

        // 消費側の歯車が今の回転数で要求するトルク(要求倍率込み)。網の計算・歯車の読み出し・サーバーの歯車コンポーネントが共通で呼ぶ
        // The torque a consumer gear requires at its rpm, including the request rate; shared by the network computation, the gear readout and the server's gear components
        public static float CalcConsumerTorque(in GearSimConsumption consumption, float rpm, float torqueRequestRate)
        {
            return CalcRequiredTorque(consumption, rpm) * torqueRequestRate;
        }
    }
}
