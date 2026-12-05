namespace Game.Block.Interface.Component
{
    // プール残量・次の本数・接続可否の組
    // Pool amount, next cost and connectability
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
