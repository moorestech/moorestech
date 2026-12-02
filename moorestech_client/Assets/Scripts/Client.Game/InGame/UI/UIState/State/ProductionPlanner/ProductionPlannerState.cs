using System.Collections.Generic;
using Client.Game.InGame.Control;
using Client.Game.InGame.UI.UIState.State.CancelInput;
using Client.Input;
using Mooresmaster.Localization.Generated;

namespace Client.Game.InGame.UI.UIState.State
{
    /// <summary>
    /// 生産計画画面のステート。Esc と右短押しでインベントリへ戻る
    /// UI state of the production planner; Esc and a right short press return to the inventory
    /// </summary>
    public class ProductionPlannerState : IUIState
    {
        private readonly RightShortPressInputService _rightShortPressInputService;

        public ProductionPlannerState(RightShortPressInputService rightShortPressInputService)
        {
            _rightShortPressInputService = rightShortPressInputService;
        }

        public void OnEnter(UITransitContext context)
        {
            // 他ステート滞在中の古い押下を捨て、カーソルを出す
            // Drop stale presses from other states and show the cursor
            _rightShortPressInputService.ResetPressState();
            InputManager.MouseCursorVisible(true);
        }

        public UITransitContext GetNextUpdate()
        {
            // 画面は舞台いっぱいで「UI の外」が無いので、右短押しは UI の上でも閉じる
            // The screen covers the stage with no "outside the UI", so a right short press closes even over the UI
            var isRightShortPressed = _rightShortPressInputService.TryConsumeShortPressOutsideUi(false);
            if (InputManager.UI.CloseUI.GetKeyDown || isRightShortPressed) return new UITransitContext(UIStateEnum.PlayerInventory);
            return null;
        }

        public void OnExit()
        {
            InputManager.MouseCursorVisible(false);
        }

        public bool AllowsSprintToggle() => false;

        public bool LocksPlayerMovement() => false;

        public IReadOnlyList<KeyHint> GetKeyHints() => ProductionPlannerStateHints.Hints;
    }

    internal static class ProductionPlannerStateHints
    {
        public static readonly IReadOnlyList<KeyHint> Hints = new[]
        {
            new KeyHint(LocalizationKeys.Ui.KeyHint.Key.RightClick, LocalizationKeys.Ui.KeyHint.Text.Close),
        };
    }
}
