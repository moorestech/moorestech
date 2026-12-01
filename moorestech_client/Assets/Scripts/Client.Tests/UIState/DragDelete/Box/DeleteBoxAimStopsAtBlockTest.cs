using Client.Game.InGame.Block;
using Client.Game.InGame.BlockSystem.PlaceSystem.Common;
using Client.Game.InGame.BlockSystem.PlaceSystem.Undo;
using Client.Game.InGame.BlockSystem.PlaceSystem.Util;
using Client.Game.InGame.Control.ViewMode;
using Client.Game.InGame.UI.ProgressBar;
using Client.Game.InGame.UI.Tooltip;
using Client.Game.InGame.UI.UIState;
using Client.Game.InGame.UI.UIState.State;
using Client.Game.InGame.UI.UIState.State.CancelInput;
using Client.Game.InGame.UI.UIState.State.PlacementPick;
using Client.Tests.BuildUndo;
using Client.Tests.UIState.Fakes;
using Game.Block.Interface;
using NUnit.Framework;
using UnityEngine;

namespace Client.Tests.UIState
{
    /// <summary>
    ///     削除モードの箱選択の照準セルが、BPコピーと同じくブロックの面で止まり素通りしないこと
    ///     The delete-mode box-select cursor cell stops at block faces like blueprint copy instead of passing through
    /// </summary>
    public class DeleteBoxAimStopsAtBlockTest : UIStateTestFixtureBase
    {
        [Test]
        public void DeleteModeCursorCellLandsOnTopOfBlockUnderAim()
        {
            // 真上から見下ろすカメラの下に1マスのブロックを置く（地面は無い）
            // Put a one-cell block below a camera looking straight down (no ground)
            var blockStore = CreateObject("DeleteAimBlockStore", true).AddComponent<BlockGameObjectDataStore>();
            blockStore.OccupiedCells.Register(new BlockPositionInfo(Vector3Int.zero, BlockDirection.North, Vector3Int.one));
            var camera = CreateObject("DeleteAimCamera", true).AddComponent<Camera>();
            camera.pixelRect = new Rect(0, 0, Screen.width, Screen.height);
            camera.transform.SetPositionAndRotation(new Vector3(0.5f, 10f, 0.5f), Quaternion.Euler(90f, 0f, 0f));
            var heightOffset = new PlacementHeightOffset();
            var state = CreateDeleteState(camera, heightOffset, blockStore);

            // モード外は素通りし、地面も無いので照準セルが無い
            // Outside the mode the aim passes through and, with no ground, finds no cell
            Assert.IsFalse(PlacementUnitCellResolver.TryGetCursorCell(camera, heightOffset.Value, out _));

            // 削除モード中はブロック上面の外側セルになる（BPコピーの範囲選択と同じ）
            // In delete mode the cell is the one outside the block's top face, same as blueprint copy
            state.OnEnter(new UITransitContext(UIStateEnum.DeleteBar));
            // 入場でマウス照準になるので、レイを画面中央へ固定する
            // Entering switches to mouse aim, so pin the ray to screen center
            AimPointProvider.SetThirdPersonAimSource(ThirdPersonAimSource.ScreenCenter);
            Assert.IsTrue(PlacementUnitCellResolver.TryGetCursorCell(camera, heightOffset.Value, out var cell));
            Assert.AreEqual(new Vector3Int(0, 1, 0), cell);

            // モードを出たら素通りへ戻る
            // Leaving the mode restores the pass-through
            state.OnExit();
            Assert.IsFalse(PlacementUnitCellResolver.TryGetCursorCell(camera, heightOffset.Value, out _));
        }

        private DeleteObjectState CreateDeleteState(Camera camera, PlacementHeightOffset heightOffset, BlockGameObjectDataStore blockStore)
        {
            var buildOperationHistory = new BuildOperationHistory();
            var rightShortPressInputService = new RightShortPressInputService(new RightShortPressInput());
            return new DeleteObjectState(new FakeRemovalRestoreSender(), CreateCameraPolicy(new FakePlayerCameraInteractionApplier()), buildOperationHistory, new BuildUndoService(buildOperationHistory, null), new PlacementTargetPickService(null, null), rightShortPressInputService, new MouseCursorTooltipState(), new ProgressBarState(), camera, heightOffset, blockStore, null);
        }
    }
}
