using System;

namespace Core.Item.Interface
{
    // スタック生成時に送出
    // Raised during stack creation.
    public class ItemStackCountExceedsMaxStackException : ArgumentOutOfRangeException
    {
        public ItemStackCountExceedsMaxStackException(string message) : base(null, message)
        {
        }
    }
}
