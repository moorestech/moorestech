using Client.Game.InGame.DistanceCulling;
using Client.Game.InGame.Player;
using VContainer.Unity;

namespace Client.Game.InGame.ColliderStreaming
{
    /// <summary>
    /// - コライダーの有効状態を制御
    /// - プレイヤー周囲80mが基準
    /// - Control collider activation
    /// - Use an 80m radius around the player
    /// </summary>
    public sealed class ColliderDistanceCullingManager : ITickable
    {
        // ブロックは64mより外を描かないため、有効半径は描画半径(64m)+カメラ最大距離(10m)+再評価移動量(4m)を包含する。区画を細かくして1回の切替量を小さくし、高速移動中の1フレームの山を抑える
        // Blocks beyond 64m are not drawn, so the radius covers draw radius (64m) + max camera boom (10m) + re-eval move (4m); smaller chunks keep each toggle batch small during fast travel
        private const float ChunkSize = 16f;
        private const float ActiveRadius = 80f;
        private const float ReevalMoveDistance = 4f;

        internal readonly PlayerCenteredDistanceCulling Culling;

        public ColliderDistanceCullingManager(PlayerSystemContainer playerSystemContainer)
        {
            Culling = new PlayerCenteredDistanceCulling("Collider", playerSystemContainer, ChunkSize, ActiveRadius, ReevalMoveDistance);
        }

        public void Tick()
        {
            Culling.Tick();
        }
    }
}
