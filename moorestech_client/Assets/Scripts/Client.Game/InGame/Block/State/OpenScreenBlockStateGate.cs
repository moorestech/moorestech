using Client.Game.InGame.UI.UIState.State.SubInventory;
using UnityEngine;

namespace Client.Game.InGame.Block
{
    // ブロックの画面用の状態を「今どのブロックが受け取ってよいか」を持つ。購読を送る場所で Open、解除を送る場所で Close を呼ぶ
    // Tracks which block may currently accept open-screen block state; Open is called where the subscription is sent, Close where the unsubscription is sent
    public sealed class OpenScreenBlockStateGate
    {
        private BlockGameObject _openBlock;

        public void Open(BlockGameObjectDataStore blockGameObjectDataStore, ISubInventorySource source)
        {
            Close();

            // silent-ok: 列車など、ブロックでない発生元には画面用のブロック状態が無い / 列車の画面の録画シナリオ
            if (source is not BlockSubInventorySource blockSource) return;
            if (!blockGameObjectDataStore.TryGetBlockGameObject(blockSource.BlockPosition, out var block))
            {
                Debug.LogWarning($"[BlockState] 座標{blockSource.BlockPosition}にブロックの表示物が無いため、画面用の状態を受け取れません");
                return;
            }
            _openBlock = block;
            block.BeginOpenScreenState();
        }

        public void Close()
        {
            // 撤去済みの個体はUnityのnull判定で外れる(消す対象の保持ごと無くなっている)
            // A destroyed instance drops out through Unity's null check (its held state is gone with it)
            if (_openBlock != null) _openBlock.EndOpenScreenState();
            _openBlock = null;
        }
    }
}
