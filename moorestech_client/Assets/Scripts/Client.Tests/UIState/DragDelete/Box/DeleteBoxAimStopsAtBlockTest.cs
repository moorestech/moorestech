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
    ///     箱選択の照準がブロック面で止まる
    ///     The box-select aim stops at block faces
    /// </summary>
    public class DeleteBoxAimStopsAtBlockTest : UIStateTestFixtureBase
    {
        [Test]
        public void DeleteModeCursorCellLandsOnTopOfBlockUnderAim()
        {
            // 既存シーンから離れた遠方で、真上から見下ろすカメラの下に1マスのブロックを置く（地面は無い）
            // Far from the opened scene, put a one-cell block below a camera looking straight down (no ground)
            var blockStore = CreateObject("DeleteAimBlockStore", true).AddComponent<BlockGameObjectDataStore>();
            blockStore.OccupiedCells.Register(new BlockPositionInfo(new Vector3Int(10000, 0, 10000), BlockDirection.North, Vector3Int.one));
            var camera = CreateObject("DeleteAimCamera", true).AddComponent<Camera>();
            camera.pixelRect = new Rect(0, 0, Screen.width, Screen.height);
            camera.transform.SetPositionAndRotation(new Vector3(10000.5f, 10f, 10000.5f), Quaternion.Euler(90f, 0f, 0f));
            var heightOffset = new PlacementHeightOffset();
            var state = CreateDeleteState(camera, heightOffset, blockStore);
            // EditMode では Awake が走らないので、置き場の起動時登録を再現する
            // Awake does not run in EditMode, so reproduce the store's startup registration
            PlacementAimTargetCells.Enable(blockStore.OccupiedCells);

            // 削除モード中はブロック上面の外側セルになる（BPコピーと同じ）
            // In delete mode the cell is outside the block's top face, same as blueprint copy
            state.OnEnter(new UITransitContext(UIStateEnum.DeleteBar));
            // 入場でマウス照準になるので、レイを画面中央へ固定する
            // Entering switches to mouse aim, so pin the ray to screen center
            AimPointProvider.SetThirdPersonAimSource(ThirdPersonAimSource.ScreenCenter);
            Assert.IsTrue(PlacementUnitCellResolver.TryGetCursorCell(camera, heightOffset.Value, out var cell));
            Assert.AreEqual(new Vector3Int(10000, 1, 10000), cell);

            // モードの出入りで照準の走査対象は外れない
            // Leaving the mode does not drop the aim traversal target
            state.OnExit();
            // 退出でカーソル照準へ戻るので、レイを画面中央へ固定し直す
            // Exiting returns to cursor aim, so pin the ray to screen center again
            AimPointProvider.SetThirdPersonAimSource(ThirdPersonAimSource.ScreenCenter);
            Assert.IsTrue(PlacementUnitCellResolver.TryGetCursorCell(camera, heightOffset.Value, out var cellAfterExit));
            Assert.AreEqual(new Vector3Int(10000, 1, 10000), cellAfterExit);
        }

        private DeleteObjectState CreateDeleteState(Camera camera, PlacementHeightOffset heightOffset, BlockGameObjectDataStore blockStore)
        {
            var buildOperationHistory = new BuildOperationHistory();
            var rightShortPressInputService = new RightShortPressInputService(new RightShortPressInput());
            return new DeleteObjectState(new FakeRemovalRestoreSender(), CreateCameraPolicy(new FakePlayerCameraInteractionApplier()), buildOperationHistory, new BuildUndoService(buildOperationHistory, null), new PlacementTargetPickService(null, null), rightShortPressInputService, new MouseCursorTooltipState(), new ProgressBarState(), camera, heightOffset, blockStore, null);
        }
    }
}
