using Client.Game.InGame.DistanceCulling;
using UnityEngine;

namespace Client.Game.InGame.Block.RendererCulling
{
    /// <summary>
    /// 半径内/外の指示を描画部品の描画停止フラグへ渡す。表示切替に使われるenabledとは別のフラグなので他処理と競合しない
    /// Forwards within/outside-radius instructions to the renderers' forceRenderingOff, a flag separate from enabled so other show/hide logic is untouched
    /// </summary>
    public sealed class BlockRendererCullingTarget : IDistanceCullingTarget
    {
        private readonly Renderer[] _renderers;

        public BlockRendererCullingTarget(Renderer[] renderers)
        {
            _renderers = renderers;
        }

        public void SetWithinRange(bool withinRange)
        {
            foreach (var renderer in _renderers)
            {
                // silent-ok: 状態処理が差し替えて破棄した描画部品は描く対象が無い / 破棄はブロック側の正規処理
                if (renderer == null) continue;
                renderer.forceRenderingOff = !withinRange;
            }
        }
    }
}
