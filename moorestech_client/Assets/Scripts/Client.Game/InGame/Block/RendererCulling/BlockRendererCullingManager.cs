using Client.Game.InGame.DistanceCulling;
using Client.Game.InGame.Player;
using VContainer.Unity;

namespace Client.Game.InGame.Block.RendererCulling
{
    /// <summary>
    /// - ブロックの描画範囲を制御
    /// - プレイヤー周囲64mより外は描画しない
    /// - Control which blocks are drawn
    /// - Blocks beyond 64m from the player are not drawn
    /// </summary>
    public sealed class BlockRendererCullingManager : ITickable
    {
        // 約30万の描画部品を毎フレーム描くとカリングと描画だけで数十msかかるため、実ワールドの計測で30fpsを保てた半径に絞る
        // Drawing ~300k block renderers every frame costs tens of ms in culling and rendering, so limit to the radius that kept 30fps in the real-world measurement
        private const float ChunkSize = 8f;
        private const float ActiveRadius = 64f;
        private const float ReevalMoveDistance = 4f;

        internal readonly PlayerCenteredDistanceCulling Culling;

        public BlockRendererCullingManager(PlayerSystemContainer playerSystemContainer)
        {
            Culling = new PlayerCenteredDistanceCulling("BlockRenderer", playerSystemContainer, ChunkSize, ActiveRadius, ReevalMoveDistance);
        }

        public void Tick()
        {
            Culling.Tick();
        }
    }
}
