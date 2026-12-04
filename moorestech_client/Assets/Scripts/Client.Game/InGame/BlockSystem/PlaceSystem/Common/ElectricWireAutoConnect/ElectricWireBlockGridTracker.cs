using Client.Game.InGame.Block;
using VContainer.Unity;

namespace Client.Game.InGame.BlockSystem.PlaceSystem.Common.ElectricWireAutoConnect
{
    // ワールド読み込み中の設置通知から電線索引を育て、設置モード初入場時の全件走査を無くす
    // Grows the wire index from placement notices while the world loads, so the first build-mode entry never scans every block
    public class ElectricWireBlockGridTracker : IInitializable
    {
        private readonly BlockGameObjectDataStore _blockGameObjectDataStore;

        public ElectricWireBlockGridTracker(BlockGameObjectDataStore blockGameObjectDataStore)
        {
            _blockGameObjectDataStore = blockGameObjectDataStore;
        }

        public void Initialize()
        {
            ElectricWireBlockGrid.Track(_blockGameObjectDataStore);
        }
    }
}
