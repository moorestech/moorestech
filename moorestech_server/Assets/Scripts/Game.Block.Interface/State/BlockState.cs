using System.Collections.Generic;
using Game.Block.Interface.Component;

namespace Game.Block.Interface.State
{
    /// <summary>
    ///     変化したステートを通知するクラスです
    ///     <see cref="CurrentState" />や<see cref="PreviousState" />がStringなのは、ブロックの種類によって表現したいステートが異なり、
    ///     それらをパケットで取り扱う必要があるからです
    /// </summary>
    public class BlockState
    {
        public readonly Dictionary<string, byte[]> CurrentStateDetails;

        // CurrentStateDetails のうち、画面を開いているプレイヤーにだけ送る項目の名前
        // The names of the items in CurrentStateDetails that go only to players who have the block's screen open
        public readonly HashSet<string> OpenScreenOnlyKeys;

        public BlockState(Dictionary<string, byte[]> currentStateDetails, HashSet<string> openScreenOnlyKeys)
        {
            CurrentStateDetails = currentStateDetails;
            OpenScreenOnlyKeys = openScreenOnlyKeys;
        }
    }
}