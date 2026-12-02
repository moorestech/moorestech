namespace Game.SpaceElevator
{
    /// <summary>
    ///     次の1基の接続に要るケーブル本数。1基目の本数に、接続済みの数だけ倍率を掛ける（ADR 0110）
    ///     Cables needed to connect the next base: the first count multiplied once per connected base (ADR 0110)
    /// </summary>
    public class SpaceElevatorCableCost
    {
        private readonly int _firstElevatorCableCount;
        private readonly int _multiplierPerConnectedElevator;

        public SpaceElevatorCableCost(int firstElevatorCableCount, int multiplierPerConnectedElevator)
        {
            _firstElevatorCableCount = firstElevatorCableCount;
            _multiplierPerConnectedElevator = multiplierPerConnectedElevator;
        }

        public long ForConnectedCount(int connectedCount)
        {
            // long を超える本数はプール（int）で満たせないので頭打ちにする
            // A cost beyond long can never be met by the int pool, so saturate it
            long required = _firstElevatorCableCount;
            for (var i = 0; i < connectedCount; i++)
            {
                if (long.MaxValue / _multiplierPerConnectedElevator < required) return long.MaxValue;
                required *= _multiplierPerConnectedElevator;
            }
            return required;
        }
    }
}
