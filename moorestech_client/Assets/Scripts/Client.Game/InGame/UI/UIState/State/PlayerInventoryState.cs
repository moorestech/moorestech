using Client.Game.InGame.Control;
using System.Collections.Generic;
using Mooresmaster.Localization.Generated;
using System.Threading;
using Client.Game.InGame.Context;
using Client.Game.InGame.UI.Inventory;
using Client.Game.InGame.UI.Inventory.Equipment;
using Client.Game.InGame.UI.Inventory.Main;
using Client.Game.InGame.UI.UIState.State.CancelInput;
using Client.Input;
using Client.Network.API;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Client.Game.InGame.UI.UIState.State
{
    public class PlayerInventoryState : IUIState
    {
        private readonly LocalPlayerInventoryController _localPlayerInventoryController;
        private readonly LocalPlayerEquipment _localPlayerEquipment;
        private readonly RightShortPressInputService _rightShortPressInputService;

        private CancellationTokenSource _cancellationTokenSource;

        public PlayerInventoryState(LocalPlayerInventoryController localPlayerInventoryController, LocalPlayerEquipment localPlayerEquipment, InitialHandshakeResponse handshakeResponse, RightShortPressInputService rightShortPressInputService)
        {
            _localPlayerInventoryController = localPlayerInventoryController;
            _localPlayerEquipment = localPlayerEquipment;
            _rightShortPressInputService = rightShortPressInputService;

            //インベントリの初期設定
            ApplyInventoryResponse(handshakeResponse.Inventory);
        }
        
        public UITransitContext GetNextUpdate()
        {
            var isPointerOverUi = UiPointerHitTest.IsPointerOverAnyUi();
            // 毎フレーム押下を追跡するため先に評価する（短絡で押下開始を取りこぼさない）
            // Evaluate first so the press is tracked every frame (short-circuiting would miss the press start)
            var isRightShortPressed = _rightShortPressInputService.TryConsumeShortPressOutsideUi(isPointerOverUi);

            // Rでリサーチツリーへ、Tab/ESC/パネル外の右短押しでゲーム画面へ戻る
            // Go to research tree with R, or back to game screen with Tab/ESC/right short press outside UI
            if (HybridInput.GetKeyDown(KeyCode.R)) return new UITransitContext(UIStateEnum.ResearchTree);
            if (InputManager.UI.CloseUI.GetKeyDown || InputManager.UI.OpenInventory.GetKeyDown || isRightShortPressed) return new UITransitContext(UIStateEnum.GameScreen);

            return null;
        }

        public void OnEnter(UITransitContext context)
        {
            // 他UIState滞在中は右短押しがpollされないため、復帰直後の古い押下状態を破棄する
            // Right short press isn't polled while another UIState is active, so discard any stale press state on return
            _rightShortPressInputService.ResetPressState();

            _localPlayerInventoryController.SetSubInventory(new EmptySubInventory());

            _cancellationTokenSource = new CancellationTokenSource();
            UpdatePlayerInventory(_cancellationTokenSource.Token).Forget();

            InputManager.MouseCursorVisible(true);
        }
        
        public void OnExit()
        {
            _cancellationTokenSource.Cancel();
            _cancellationTokenSource = null;
        }
        
        /// <summary>
        ///     基本的にプレイヤーのインベントリはイベントによって逐次更新データが送られてくるため、これをする必要がない
        ///     ただ、更新データが何らかの原因で送られてこなかったり、適用できなかった時のために、バックアップとしてインベントリが開いた際は更新をかけるようにしている
        /// </summary>
        private async UniTask UpdatePlayerInventory(CancellationToken ct)
        {
            var invResponse = await ClientContext.VanillaApi.Response.Inventory.GetMyPlayerInventory(ct);

            // 通信失敗時は同期済みの在庫を保ち、画面へ理由を通知する
            // Keep the synchronized inventory and notify the player when refresh fails
            if (invResponse == null)
            {
                ClientDIContext.ClientLocalNotificationSource.Notify(Server.Event.Notification.NotificationMessagePack.CreateOperationDenied("denied.inventoryOpenFailed", new Dictionary<string, string>()));
                return;
            }
            ApplyInventoryResponse(invResponse);
        }

        // 装備も同じ応答に同梱されるため、初期適用とバックアップ更新の両方で一緒に反映する
        // Equipment rides on the same response, so it is applied together on both the initial and the backup update
        private void ApplyInventoryResponse(PlayerInventoryResponse response)
        {
            _localPlayerInventoryController.SetMainInventory(response.MainInventory);
            _localPlayerInventoryController.SetGrabItem(response.GrabItem);
            _localPlayerEquipment.Initialize(response.Equipment, response.SelectedEquipmentIndex);
        }

        public bool AllowsSprintToggle() => false;

        public bool LocksPlayerMovement()
        {
            return false;
        }

        public IReadOnlyList<KeyHint> GetKeyHints()
        {
            return PlayerInventoryStateHints.Hints;
        }
    }

    internal static class PlayerInventoryStateHints
    {
        public static readonly IReadOnlyList<KeyHint> Hints = new[]
        {
            new KeyHint(LocalizationKeys.Ui.KeyHint.Key.Tab, LocalizationKeys.Ui.KeyHint.Text.CloseInventory),
            new KeyHint(LocalizationKeys.Ui.KeyHint.Key.R, LocalizationKeys.Ui.KeyHint.Text.ResearchTree),
            new KeyHint(LocalizationKeys.Ui.KeyHint.Key.ShiftLeftClick, LocalizationKeys.Ui.KeyHint.Text.BulkMove),
            new KeyHint(LocalizationKeys.Ui.KeyHint.Key.RightClick, LocalizationKeys.Ui.KeyHint.Text.HalveOrPlaceOne),
            new KeyHint(LocalizationKeys.Ui.KeyHint.Key.LeftDrag, LocalizationKeys.Ui.KeyHint.Text.DistributeEvenly),
            new KeyHint(LocalizationKeys.Ui.KeyHint.Key.DoubleClick, LocalizationKeys.Ui.KeyHint.Text.GatherSameItem),
        };
    }
}
