using System.Collections.Generic;
using Client.Game.InGame.Control;
using Client.Game.InGame.UI.UIState.State.CancelInput;
using Client.Input;

namespace Client.Game.InGame.UI.UIState.State
{
    /// <summary>
    /// Escと右短押しで所持品画面へ戻る
    /// Escape or a right tap returns to inventory.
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
            // インベントリへカーソル位置を引き継ぐ
            // Keep the pointer at its current position when returning to inventory.
        }

        public bool AllowsSprintToggle() => false;

        public bool LocksPlayerMovement() => false;

        public IReadOnlyList<KeyHint> GetKeyHints() => ProductionPlannerStateHints.Hints;
    }

    internal static class ProductionPlannerStateHints
    {
        // 閉じる案内は上の帯に集約し、下の動力表示を空ける
        // Keep close controls in the top bar and the power totals unobstructed
        public static readonly IReadOnlyList<KeyHint> Hints = System.Array.Empty<KeyHint>();
    }
}
