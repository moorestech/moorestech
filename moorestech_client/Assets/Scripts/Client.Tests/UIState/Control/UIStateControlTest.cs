using Client.Game.InGame.UI.UIState.State.DragDelete.Selection;
using System.Collections.Generic;
using System.Reflection;
using Client.Game.InGame.BlockSystem.PlaceSystem.Undo;
using Client.Game.InGame.UI.Tooltip;
using Client.Tests.BuildUndo;
using Client.Game.InGame.UI.UIState;
using Client.Game.InGame.UI.UIState.State;
using Client.Game.InGame.UI.UIState.State.DragDelete;
using UnityEngine.TestTools;
using Client.Tests.UIState.Fakes;
using NUnit.Framework;
using UnityEngine;
namespace Client.Tests.UIState
{
    public class UIStateControlTest
    {
        private GameObject _controlObject;
        [SetUp]
        public void SetUp()
        {
            _controlObject = new GameObject("UIStateControl");
        }
        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_controlObject);
        }
        [Test]
        public void TransitionDoesNotRequirePlayerViewController()
        {
            var firstState = new StubUIState(UIStateEnum.BuildMenu, false, true);
            var secondState = new StubUIState(null, false, false);
            var dictionary = CreateDictionary(firstState, secondState);
            var control = _controlObject.AddComponent<UIStateControl>();
            control.Construct(dictionary, new FakePlayerObjectController());
            control.Initialize(UIStateEnum.GameScreen, new UITransitContext(UIStateEnum.GameScreen));
            InvokeUpdate(control);
            Assert.AreEqual(UIStateEnum.BuildMenu, control.CurrentState);
            Assert.AreEqual(1, firstState.ExitCount);
            Assert.AreEqual(1, secondState.EnterCount);
        }
        [Test]
        public void 画面の宣言どおりに自機の移動を止めて戻す()
        {
            var worldState = new StubUIState(UIStateEnum.BuildMenu, false, true);
            var menuState = new StubUIState(UIStateEnum.GameScreen, true, false);
            var player = new FakePlayerObjectController();
            var control = _controlObject.AddComponent<UIStateControl>();
            control.Construct(CreateDictionary(worldState, menuState), player);

            // 初期画面にも宣言を適用する
            // The initial screen's declaration is applied as well
            control.Initialize(UIStateEnum.GameScreen, new UITransitContext(UIStateEnum.GameScreen));
            Assert.AreEqual(false, player.LastUiLock);
            Assert.IsTrue(player.LastSprintToggleAllowed);

            InvokeUpdate(control);
            Assert.AreEqual(UIStateEnum.BuildMenu, control.CurrentState);
            Assert.IsFalse(player.LastSprintToggleAllowed);
            Assert.AreEqual(true, player.LastUiLock, "メニュー画面へ入っても移動が止まらない");

            InvokeUpdate(control);
            Assert.AreEqual(UIStateEnum.GameScreen, control.CurrentState);
            Assert.AreEqual(false, player.LastUiLock, "メニューを閉じても移動が止まったまま");
        }
        [Test]
        public void 選択とホバーの復元が失敗しても次の要求で抜けられる()
        {
            var service = new DeleteObjectService(new BuildOperationHistory(), new MouseCursorTooltipState(), new FakeRemovalRestoreSender(), new Client.Game.InGame.UI.ProgressBar.ProgressBarState(), null, new Client.Game.InGame.BlockSystem.PlaceSystem.Common.PlacementHeightOffset(), new Client.Game.InGame.UI.UIState.State.DragDelete.Box.DeleteBoxTargetResolver(null, null));
            var selection = (DeleteSelection)typeof(DeleteObjectService).GetField("_selection", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(service);
            var hover = (SingleHoverDeletePreview)typeof(DeleteSelection).GetField("_hoverPreview", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(selection);
            var first = new FakeDeleteTarget { Removable = true, ThrowOnReset = true };
            var second = new FakeDeleteTarget { Removable = true, ThrowOnReset = true };
            var hovered = new FakeDeleteTarget { ThrowOnReset = true };
            selection.BeginStroke(DeleteSelectionIntent.Add);
            Assert.IsTrue(selection.TryAddTarget(first).IsAdded);
            Assert.IsTrue(selection.TryAddTarget(second).IsAdded);
            hover.Hover(hovered);
            var deleteLikeState = new StubUIState(UIStateEnum.BuildMenu, false, true) { DeleteService = service };
            var nextState = new StubUIState(null, false, false);
            var control = _controlObject.AddComponent<UIStateControl>();
            control.Construct(CreateDictionary(deleteLikeState, nextState), new FakePlayerObjectController());
            control.Initialize(UIStateEnum.GameScreen, new UITransitContext(UIStateEnum.GameScreen));
            // 投げたフレームは遷移しない
            // The frame that throws does not transition
            Assert.Throws<TargetInvocationException>(() => InvokeUpdate(control));
            Assert.AreEqual(UIStateEnum.GameScreen, control.CurrentState);
            foreach (var target in new[] { first, second, hovered }) Assert.AreEqual(1, target.ResetCount);
            // 次の要求で抜けられる
            // The next request leaves the state
            InvokeUpdate(control);
            Assert.AreEqual(UIStateEnum.BuildMenu, control.CurrentState);
            Assert.AreEqual(1, nextState.EnterCount);
            foreach (var target in new[] { first, second, hovered }) Assert.AreEqual(1, target.ResetCount);
        }
        [Test]
        public void 離脱失敗後に入力なしで同じ対象をホバーしても次の要求で抜けられる()
        {
            var preview = new SingleHoverDeletePreview(new DeletePreviewResetRecovery());
            var broken = new FakeDeleteTarget { ThrowOnReset = true };
            var deleteState = new StubUIState(UIStateEnum.BuildMenu, false, true)
            {
                HoverPreview = preview,
                HoverTarget = broken
            };
            var nextState = new StubUIState(null, false, false);
            var control = _controlObject.AddComponent<UIStateControl>();
            control.Construct(CreateDictionary(deleteState, nextState), new FakePlayerObjectController());
            control.Initialize(UIStateEnum.GameScreen, new UITransitContext(UIStateEnum.GameScreen));
            preview.Hover(broken);
            Assert.Throws<TargetInvocationException>(() => InvokeUpdate(control));
            Assert.AreEqual(UIStateEnum.GameScreen, control.CurrentState);

            // 入力なし更新で同対象を再照準した後にGを押す
            // Aim at the same target on an idle update before pressing G again
            deleteState.HoldTransition = true;
            LogAssert.Expect(LogType.Warning, "[DragDelete] delete preview suppressed because the target's previous reset did not complete");
            InvokeUpdate(control);
            Assert.IsNull(preview.Current);
            deleteState.HoldTransition = false;
            InvokeUpdate(control);
            Assert.AreEqual(UIStateEnum.BuildMenu, control.CurrentState);
            Assert.AreEqual(1, broken.ResetCount);
            Assert.AreEqual(1, nextState.EnterCount);
        }

        private static UIStateDictionary CreateDictionary(IUIState gameScreen, IUIState buildMenu)
        {
            var result = new UIStateDictionary(null, null, null, null, null, null, null, null, null, null, null, null, null);
            var field = typeof(UIStateDictionary).GetField("_stateDictionary", BindingFlags.Instance | BindingFlags.NonPublic);
            var states = (Dictionary<UIStateEnum, IUIState>)field.GetValue(result);
            states[UIStateEnum.GameScreen] = gameScreen;
            states[UIStateEnum.BuildMenu] = buildMenu;
            return result;
        }

        private static void InvokeUpdate(UIStateControl target)
        {
            var method = typeof(UIStateControl).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
            method.Invoke(target, null);
        }

        private class StubUIState : IUIState
        {
            private readonly UIStateEnum? _nextState;
            private readonly bool _locksPlayerMovement;
            private readonly bool _allowsSprintToggle;
            public int EnterCount { get; private set; }
            public int ExitCount { get; private set; }

            public DeleteObjectService DeleteService;
            public bool HoldTransition;
            public SingleHoverDeletePreview HoverPreview;
            public FakeDeleteTarget HoverTarget;

            public StubUIState(UIStateEnum? nextState, bool locksPlayerMovement, bool allowsSprintToggle)
            {
                _nextState = nextState;
                _locksPlayerMovement = locksPlayerMovement;
                _allowsSprintToggle = allowsSprintToggle;
            }

            public void OnEnter(UITransitContext context)
            {
                EnterCount++;
            }

            public UITransitContext GetNextUpdate()
            {
                if (HoldTransition)
                {
                    HoverPreview.Hover(HoverTarget);
                    return null;
                }
                return _nextState.HasValue ? new UITransitContext(_nextState.Value) : null;
            }

            public void OnExit()
            {
                ExitCount++;
                HoverPreview?.Release();
                DeleteService?.ClearAll();
            }

            public bool AllowsSprintToggle() => _allowsSprintToggle;

            public bool LocksPlayerMovement()
            {
                return _locksPlayerMovement;
            }

            public IReadOnlyList<KeyHint> GetKeyHints()
            {
                return System.Array.Empty<KeyHint>();
            }
        }
    }
}
