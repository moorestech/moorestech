using System;

namespace Core.Item.Interface
{
    // スタック上限を超える個数でItemStackを作ろうとしたことを表す
    // Signals an attempt to build an ItemStack whose count exceeds the max stack
    public class ItemStackCountExceedsMaxStackException : ArgumentOutOfRangeException
    {
        public ItemStackCountExceedsMaxStackException(string message) : base(null, message)
        {
        }
    }
}
