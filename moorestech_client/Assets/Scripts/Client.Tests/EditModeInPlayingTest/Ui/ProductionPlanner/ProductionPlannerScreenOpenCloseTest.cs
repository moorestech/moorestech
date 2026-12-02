using System.Collections;
using System.Linq;
using Client.Game.InGame.Context;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Game.InGame.UI.UIState;
using Client.Playtest.Operations;
using Client.Playtest.Operations.Ui;
using Client.Ui.Foundation.Root;
using Client.Playtest.Input;
using UnityEngine.InputSystem;
using Core.Master;
using Cysharp.Threading.Tasks;
using Game.UnlockState;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.TestTools;
using VContainer;
using static Client.Tests.EditModeInPlayingTest.Util.EditModeInPlayingTestUtil;
using static Client.Tests.EditModeInPlayingTest.Ui.UiStateTransitionWait;
using UnityEngine.UIElements;

namespace Client.Tests.EditModeInPlayingTest.Ui.ProductionPlanner
{
    [Category("CiShardClientPlay1")]
    public class ProductionPlannerScreenOpenCloseTest
    {
        [UnityTest]
        public IEnumerator レシピビューアの入口で計画ができて画面が開きインベントリへ戻れる()
        {
            EnterPlayModeUtil();

            // yield return new EnterPlayMode は必ず[UnityTest]関数の直下で呼び出すこと
            // Always call yield return new EnterPlayMode directly under the [UnityTest] function
            yield return new EnterPlayMode(expectDomainReload: true);
            LogAssert.ignoreFailingMessages = true;
            yield return TestBody().ToCoroutine();
            yield return new ExitPlayMode();
            SessionState.SetBool("DebugObjectsBootstrap_Disabled", false);

            #region Internal

            async UniTask TestBody()
            {
                await LoadMainGame();
                await UniTask.DelayFrame(5);
                var resolver = ClientDIContext.DIContainer.DIContainerResolver;
                var uiStateControl = resolver.Resolve<UIStateControl>();
                var root = GameUiRoot.Instance.GetRootElement();
                await PlaytestSetup.CreateFlatGroundAndWarp();
                await PlaytestSkitOps.SkipOpeningSkitIfPlaying(5f);

                // 解放済みキャンプファイアレシピの出力をサーバーで解放し、クライアントへの反映を待つ
                // Unlock the campfire recipe output on the server and await its appearance in the client catalog
                var guid = new System.Guid("00000000-0000-0000-e0de-000000000021");
                var unlocked = MasterHolder.ItemMaster.GetItemId(guid);
                var otherGuid = new System.Guid("dfd0ae76-ae7d-46cd-8abc-0c69407645a2");
                var otherItem = MasterHolder.ItemMaster.GetItemId(otherGuid);
                await new UnlockTargets(unlocked, otherItem).ExecuteAsync();
                var catalog = resolver.Resolve<Client.Ui.State.ProductionPlanner.Catalog.IProductionCatalogLookup>();
                await UniTask.WaitUntil(() => catalog.GetCurrent().CanBeTarget(guid) && catalog.GetCurrent().CanBeTarget(otherGuid)).Timeout(System.TimeSpan.FromSeconds(10));
                using var backgroundInput = EditorBackgroundInputScope.Open();
                await TransitionTo(uiStateControl, UIStateEnum.PlayerInventory);
                await OpenFromRecipe(unlocked, uiStateControl);
                await UniTask.WaitUntil(() => IsShown(root, "production-planner-panel")).Timeout(System.TimeSpan.FromSeconds(5));

                // 計画がサーバーから戻り、画面に出ている
                // The plan came back from the server and the screen shows it
                var store = resolver.Resolve<ClientProductionPlanStore>();
                await UniTask.WaitUntil(() => store.Plans.Value.Count == 1).Timeout(System.TimeSpan.FromSeconds(10));
                Assert.AreEqual(MasterHolder.ItemMaster.GetItemGuid(unlocked), store.Plans.Value[0].Targets.Single().ItemGuid);
                Assert.IsFalse(IsShown(root, "inventory-panel"), "持ち物は出ない");

                // 新規参加時の全量取得と、接続済み画面の全量放送の両方で同じ2件を受ける
                // Compare both plans through an initial fetch and through the live full-list broadcast
                var first = store.Plans.Value.Single();
                var second = new ProductionPlanSnapshot(System.Guid.NewGuid(), "別の計画", new[] { new PlanTarget(otherGuid, 23) }, first.Belt, first.Processes, first.NodePositions);
                var token = System.Threading.CancellationToken.None;
                Assert.AreEqual(ProductionPlanEditOutcome.Success, await resolver.Resolve<IProductionPlanEditSender>().Create(second, token));
                await UniTask.WaitUntil(() => store.Plans.Value.Count == 2).Timeout(System.TimeSpan.FromSeconds(10));
                var joining = new ClientProductionPlanStore();
                Assert.IsTrue(await joining.EnsureComplete(token));
                foreach (var received in new[] { store.Plans.Value, joining.Plans.Value })
                {
                    CollectionAssert.AreEqual(new[] { first.PlanGuid, second.PlanGuid }, received.Select(plan => plan.PlanGuid));
                    CollectionAssert.AreEqual(new[] { guid, otherGuid }, received.Select(plan => plan.Targets.Single().ItemGuid));
                    CollectionAssert.AreEqual(new[] { 10d, 23d }, received.Select(plan => plan.Targets.Single().PerMinute));
                }

                // 画面にカーソルを重ねた右短押しとEscを実入力で確認する
                // Exercise both right tap over the screen and Escape via the input path
                await PlaytestUiElementOps.HoverUi("production-planner-viewport");
                SemanticInput.MouseButtonDown(1);
                await UniTask.DelayFrame(2);
                SemanticInput.MouseButtonUp(1);
                await UniTask.WaitUntil(() => uiStateControl.CurrentState == UIStateEnum.PlayerInventory).Timeout(System.TimeSpan.FromSeconds(5));
                await OpenFromRecipe(otherItem, uiStateControl);
                var reopened = store.Plans.Value.Single(plan => plan.PlanGuid == first.PlanGuid);
                CollectionAssert.AreEqual(new[] { guid, otherGuid }, reopened.Targets.Select(target => target.ItemGuid));
                CollectionAssert.AreEqual(new[] { 10d, 10d }, reopened.Targets.Select(target => target.PerMinute));
                await SemanticInput.TapKey(Key.Escape);
                await UniTask.WaitUntil(() => !IsShown(root, "production-planner-panel") && IsShown(root, "inventory-panel")).Timeout(System.TimeSpan.FromSeconds(5));
            }

            async UniTask OpenFromRecipe(ItemId unlocked, UIStateControl uiStateControl)
            {
                await PlaytestUiElementOps.ClickUi($"item-list-cell-{unlocked.AsPrimitive()}");
                await PlaytestUiElementOps.ClickUi("recipe-viewer-add-to-plan");
                await UniTask.WaitUntil(() => uiStateControl.CurrentState == UIStateEnum.ProductionPlanner).Timeout(System.TimeSpan.FromSeconds(10));
            }

            // 祖先まで display が Flex で、幅がある
            // Display is Flex up the ancestors and the element has width
            bool IsShown(VisualElement root, string testid)
            {
                var element = root.Q(testid);
                if (element == null || element.worldBound.width <= 0f) return false;
                for (var current = element; current != null; current = current.parent)
                {
                    if (current.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None) return false;
                }
                return true;
            }

            #endregion
        }
        private sealed class UnlockTargets : Client.Tests.EditModeInPlayingTest.Util.ServerTestAction
        {
            private readonly ItemId _item;

            private readonly ItemId _otherItem;

            public UnlockTargets(ItemId item, ItemId otherItem)
            {
                _item = item;
                _otherItem = otherItem;
            }

            protected override void ExecuteOnServer()
            {
                var unlock = global::Game.Context.ServerContext.GetService<IGameUnlockStateDataController>();
                unlock.UnlockBlock(new System.Guid("95932dae-27c5-48b1-a4fe-dd5b08f32945"));
                unlock.UnlockItem(_item);
                unlock.UnlockItem(_otherItem);
            }
        }
    }
}
