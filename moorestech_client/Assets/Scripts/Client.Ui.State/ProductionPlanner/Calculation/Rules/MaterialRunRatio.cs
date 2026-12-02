using System;
using System.Numerics;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    internal readonly struct MaterialRunRatio
    {
        private readonly BigInteger _numerator;
        private readonly BigInteger _denominator;
        private BigInteger Denominator => _denominator.IsZero ? BigInteger.One : _denominator;

        private MaterialRunRatio(BigInteger numerator, BigInteger denominator)
        {
            var common = BigInteger.GreatestCommonDivisor(numerator, denominator) * denominator.Sign;
            _numerator = numerator / common;
            _denominator = denominator / common;
        }

        internal static MaterialRunRatio FromDouble(double value)
        {
            // doubleを二進分数へそのまま写し、計画の目標と係数の値を保持する
            // Preserve the exact binary inputs for targets and coefficients.
            var bits = BitConverter.DoubleToInt64Bits(value);
            var exponent = (int)((bits >> 52) & 0x7ff);
            var fraction = bits & 0x000fffffffffffffL;
            var magnitude = new BigInteger(exponent == 0 ? fraction : fraction | (1L << 52));
            var shift = exponent == 0 ? -1074 : exponent - 1075;
            return new MaterialRunRatio((bits < 0 ? -magnitude : magnitude) << Math.Max(0, shift), BigInteger.One << Math.Max(0, -shift));
        }

        internal int Sign => _numerator.Sign;
        internal double Runs => Sign * Rounded(BigInteger.Abs(_numerator), Denominator);

        internal int CompareTo(MaterialRunRatio other) => (_numerator * other.Denominator).CompareTo(other._numerator * Denominator);

        public static MaterialRunRatio operator +(MaterialRunRatio a, MaterialRunRatio b)
            => new(a._numerator * b.Denominator + b._numerator * a.Denominator, a.Denominator * b.Denominator);

        public static MaterialRunRatio operator -(MaterialRunRatio a, MaterialRunRatio b)
            => new(a._numerator * b.Denominator - b._numerator * a.Denominator, a.Denominator * b.Denominator);

        public static MaterialRunRatio operator *(MaterialRunRatio a, MaterialRunRatio b)
            => new(a._numerator * b._numerator, a.Denominator * b.Denominator);

        public static MaterialRunRatio operator /(MaterialRunRatio a, MaterialRunRatio b)
            => new(a._numerator * b.Denominator, a.Denominator * b._numerator);

        internal double MachineCount(double cycleTicks)
            => (this * FromDouble(cycleTicks) / FromDouble(60d * Core.Update.GameUpdater.TicksPerSecond)).EquipmentCount();

        internal double EquipmentCount()
        {
            var count = Runs;
            if (!double.IsFinite(count) || count != Math.Floor(count) || _numerator <= new BigInteger(count) * Denominator) return count;
            return BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(count) + 1);
        }

        internal double EquipmentCountForCapacity(double numerator, double divisor)
        {
            var rate = FromDouble(numerator) / FromDouble(divisor);
            var count = (this / rate).EquipmentCount();
            return KeepRepresentableCapacity(count, rate);
        }

        internal double MachineCount(double cycleTicks, MaterialRunRatio amount, MaterialRunRatio unitsPerCraft)
        {
            var rate = unitsPerCraft * FromDouble(60d * Core.Update.GameUpdater.TicksPerSecond) / FromDouble(cycleTicks);
            return amount.KeepRepresentableCapacity(MachineCount(cycleTicks), rate);
        }

        private double KeepRepresentableCapacity(double count, MaterialRunRatio capacity)
        {
            var integer = Math.Round(count);
            if (integer < 1d || !double.IsFinite(integer)) return count;
            // ピッタリの能力を手入力する際の表現可能な最近接値も定格として扱う
            // The nearest representable material amount is also a valid input for exact equipment capacity.
            var nominal = (FromDouble(integer) * capacity).Runs;
            return double.IsFinite(nominal) && CompareTo(FromDouble(nominal)) == 0 ? integer : count;
        }

        private static double Rounded(BigInteger numerator, BigInteger denominator)
        {
            if (numerator.IsZero) return 0d;
            // 商を最近接偶数へ丸め、正のアンダーフローでは最小値を保持する
            // Round the quotient to nearest-even and preserve positive underflow.
            var exponent = 8 * (numerator.ToByteArray().Length - denominator.ToByteArray().Length) + 8;
            while (numerator << Math.Max(0, -exponent) < denominator << Math.Max(0, exponent)) exponent--;
            var shift = Math.Max(-1074, exponent - 52);
            var divisor = denominator << Math.Max(0, shift);
            var quotient = BigInteger.DivRem(numerator << Math.Max(0, -shift), divisor, out var remainder);
            if (divisor < remainder * 2 || (divisor == remainder * 2 && !quotient.IsEven)) quotient++;
            return Math.Max(double.Epsilon, (double)quotient * Math.Pow(2d, shift));
        }
    }
}
