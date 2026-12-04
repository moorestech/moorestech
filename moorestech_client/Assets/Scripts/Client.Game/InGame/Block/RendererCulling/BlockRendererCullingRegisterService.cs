using Client.Game.InGame.Block.DistanceCulling;
using UnityEngine;
using VContainer.Unity;

namespace Client.Game.InGame.Block.RendererCulling
{
    /// <summary>
    /// ブロックを描画の距離判定へ占有セルの範囲で登録する
    /// Registers blocks with the renderer distance culling using their occupied cells
    /// </summary>
    public sealed class BlockRendererCullingRegisterService : IStartable, IBlockDistanceCullingSource
    {
        private readonly BlockDistanceCullingRegistrar _registrar;

        public BlockRendererCullingRegisterService(BlockGameObjectDataStore dataStore, BlockRendererCullingManager manager)
        {
            _registrar = new BlockDistanceCullingRegistrar(dataStore, manager.Culling, this);
        }

        public void Start()
        {
            _registrar.Initialize();
        }

        public BlockDistanceCullingEntry CreateEntry(BlockGameObject block)
        {
            // 設置時点の描画部品を対象にする。後から子に足される線などは対象外で常に描かれる
            // Target the renderers present at placement; children added later (e.g. wires) stay always drawn
            var posInfo = block.BlockPosInfo;
            var bounds = new Bounds();
            bounds.SetMinMax(posInfo.MinPos, posInfo.MaxPos + Vector3Int.one);
            var renderers = block.GetComponentsInChildren<Renderer>(true);
            return new BlockDistanceCullingEntry(bounds, new BlockRendererCullingTarget(renderers));
        }
    }
}
