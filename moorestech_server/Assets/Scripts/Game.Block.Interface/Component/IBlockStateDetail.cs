namespace Game.Block.Interface.Component
{
    // 返す項目は常に画面専用で、全員向け項目の変更は別途通知される
    // Every reported item is open-screen-only, and changes to broadcast items are notified separately
    public interface IOpenScreenOnlyBlockStateDetail : IBlockStateDetail
    {
    }

    public interface IBlockStateDetail : IBlockComponent 
    {
        /// <summary>
        /// ブロックの状態詳細を取得します。
        /// BlockStateDetail[]は複数のコンポーネントからデータを収集することを目的としているため、
        /// 各コンポーネントは自身の状態を表す単一のBlockStateDetailを含む配列を返す必要があります。
        /// 
        /// 抽象クラスを返すのではなく具体的なクラスを返す理由は、MessagePackの変換が抽象クラスだと上手くいかないため
        /// TODO Convert.ChangeTypeを使っても良いかもしれない、、要検討
        /// 
        /// Gets the block state details.
        /// Since BlockStateDetail[] is intended to collect data from multiple components,
        /// each component should return an array containing a single BlockStateDetail representing its own state.
        /// 
        /// The reason for returning a concrete class instead of an abstract class is that MessagePack conversions do not work with abstract classes.
        /// TODO It may be better to use Convert.ChangeType.
        /// </summary>
        /// <returns>単一のBlockStateDetailを含む配列 / An array containing a single BlockStateDetail</returns>
        public BlockStateDetail[] GetBlockStateDetails();
    }
    
    // ブロック状態の項目1つの配り先。状態を出すコンポーネントが、その項目の読み手に合わせて宣言する
    // The delivery target of one block-state item, declared by the component that reports it according to who reads the item
    public enum BlockStateDelivery
    {
        // ワールド上の表示など、画面を開いていなくても読まれる項目。全員へ送る
        // Read even without the screen open (world visuals etc.); sent to everyone
        Everyone,

        // そのブロックの画面だけが読む項目。画面を開いているプレイヤーにだけ送る
        // Read only by the block's screen; sent only to players who have that screen open
        OpenScreenOnly,
    }

    public struct BlockStateDetail
    {
        public string Key { get; }
        public byte[] Value { get; }
        public BlockStateDelivery Delivery { get; }

        public BlockStateDetail(string key, byte[] value, BlockStateDelivery delivery)
        {
            Key = key;
            Value = value;
            Delivery = delivery;
        }
    }
}
