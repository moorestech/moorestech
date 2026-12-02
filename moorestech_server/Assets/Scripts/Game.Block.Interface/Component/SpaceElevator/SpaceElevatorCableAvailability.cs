namespace Game.Block.Interface.Component
{
    // 接続サービスが拠点へ押す、プール残量・次の1基に要る本数・接続できるか（プールが判定）の組
    // What the connection service pushes to a base: pool amount, cables needed for the next base, and connectability judged by the pool
    public readonly struct SpaceElevatorCableAvailability
    {
        public int PoolAmount { get; }
        public long RequiredCableCount { get; }
        public bool HasEnoughCable { get; }

        public SpaceElevatorCableAvailability(int poolAmount, long requiredCableCount, bool hasEnoughCable)
        {
            PoolAmount = poolAmount;
            RequiredCableCount = requiredCableCount;
            HasEnoughCable = hasEnoughCable;
        }
    }
}
