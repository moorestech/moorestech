using System;
using Core.Item.Interface;

namespace Server.Protocol.RequestFailure
{
    // 例外の型から失敗の種類を決める。想定外はUnknown
    // Decide the failure kind from the exception type; anything unexpected is Unknown
    public static class RequestFailureClassifier
    {
        public static RequestFailureKind Classify(Exception exception)
        {
            return exception switch
            {
                ItemStackCountExceedsMaxStackException => RequestFailureKind.ItemStackCountExceedsMaxStack,
                _ => RequestFailureKind.Unknown,
            };
        }
    }
}
