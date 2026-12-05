using Mooresmaster.Model.BlocksModule;

namespace Core.Master.Validator.Block.Screen
{
    /// <summary>
    /// ブロック画面IDから「開けるか」を判定する。画面名が登録済みかはクライアントの起動時に照合する
    /// Decides "is openable" from the block screen ID; whether the name is registered is checked at client startup
    /// </summary>
    public static class BlockScreens
    {
        public static bool IsOpenable(BlockMasterElement block)
        {
            return block.BlockScreen != BlockScreenIds.None;
        }
    }
}
