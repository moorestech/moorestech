namespace Client.Game.InGame.Train.Network
{
    // サーバーが1つの連番位置に載せた列車・レール・ベルト・流体・歯車のハッシュ。間引きtickは5つともダミー
    // The train, rail, belt, fluid and gear hashes the server put at one sequence position; a skipped tick carries the dummy for all five
    public readonly struct TrainTickHashState
    {
        public readonly uint UnitsHash;
        public readonly uint RailGraphHash;
        public readonly uint BeltTransportHash;
        public readonly uint FluidNetworkHash;
        public readonly uint GearNetworkHash;
        public readonly uint ServerTick;
        public readonly uint TickSequenceId;

        public TrainTickHashState(uint unitsHash, uint railGraphHash, uint beltTransportHash, uint fluidNetworkHash, uint gearNetworkHash, uint serverTick, uint tickSequenceId)
        {
            UnitsHash = unitsHash;
            RailGraphHash = railGraphHash;
            BeltTransportHash = beltTransportHash;
            FluidNetworkHash = fluidNetworkHash;
            GearNetworkHash = gearNetworkHash;
            ServerTick = serverTick;
            TickSequenceId = tickSequenceId;
        }

        public bool IsDummy =>
            UnitsHash == TrainUnitFutureMessageBuffer.DummyHash &&
            RailGraphHash == TrainUnitFutureMessageBuffer.DummyHash &&
            BeltTransportHash == TrainUnitFutureMessageBuffer.DummyHash &&
            FluidNetworkHash == TrainUnitFutureMessageBuffer.DummyHash &&
            GearNetworkHash == TrainUnitFutureMessageBuffer.DummyHash;
    }
}
