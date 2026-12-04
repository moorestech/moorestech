using System;
using Game.Block.Interface.Component;
using MessagePack;

namespace Game.Block.Blocks.TrainRail
{
    // 貨物プラットフォームのロード/アンロード状態。読み手はその画面だけなので、画面を開いている人にだけ送る
    // The load/unload transfer mode of a train platform; only its screen reads it, so it goes only to players with that screen open
    [MessagePackObject]
    public class TrainPlatformTransferStateDetail
    {
        public const string BlockStateDetailKey = "TrainPlatformTransfer";

        [Key(0)] public TrainPlatformTransferComponent.TransferMode Mode { get; set; }

        public TrainPlatformTransferStateDetail(TrainPlatformTransferComponent.TransferMode mode)
        {
            Mode = mode;
        }

        public static BlockStateDetail CreateState(TrainPlatformTransferComponent.TransferMode mode)
        {
            var stateDetail = new TrainPlatformTransferStateDetail(mode);
            return new BlockStateDetail(BlockStateDetailKey, MessagePackSerializer.Serialize(stateDetail), BlockStateDelivery.OpenScreenOnly);
        }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public TrainPlatformTransferStateDetail() { }
    }
}
