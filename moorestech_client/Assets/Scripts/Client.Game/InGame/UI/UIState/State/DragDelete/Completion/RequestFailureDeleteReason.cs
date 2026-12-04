using Mooresmaster.Localization.Generated;
using Server.Protocol.RequestFailure;

namespace Client.Game.InGame.UI.UIState.State.DragDelete.Completion
{
    // サーバーの失敗の種類を削除ツールの拒否理由へ写す。種類を足したら翻訳キーも足す
    // Map the server failure kind to the delete tool's denial reason; add a key whenever a kind is added
    internal static class RequestFailureDeleteReason
    {
        internal static LocalizationKey ToLocalizationKey(RequestFailureKind kind)
        {
            return kind switch
            {
                RequestFailureKind.ItemStackCountExceedsMaxStack => LocalizationKeys.Ui.Delete.ItemStackLimitExceeded,
                _ => LocalizationKeys.Ui.Delete.UnknownError,
            };
        }
    }
}
