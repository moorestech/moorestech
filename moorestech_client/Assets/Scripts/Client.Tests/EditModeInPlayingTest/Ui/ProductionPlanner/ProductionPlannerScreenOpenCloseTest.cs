using System.Collections;
using System.Linq;
using Client.Game.InGame.Context;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.UI.UIState;
using Client.Playtest.Operations;
using Client.Playtest.Operations.Ui;
using Client.Ui.Foundation.Root;
using Client.Ui.State.ProductionPlanner.Commands;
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
                await new UnlockTarget(unlocked).ExecuteAsync();
                var catalog = resolver.Resolve<Client.Ui.State.ProductionPlanner.Catalog.IProductionCatalogLookup>();
                await UniTask.WaitUntil(() => catalog.GetCurrent().CanBeTarget(guid)).Timeout(System.TimeSpan.FromSeconds(10));
                await TransitionTo(uiStateControl, UIStateEnum.PlayerInventory);
                resolver.Resolve<IProductionPlannerEntryCommands>().AddTargetAndOpen(unlocked);
                await UniTask.WaitUntil(() => uiStateControl.CurrentState == UIStateEnum.ProductionPlanner).Timeout(System.TimeSpan.FromSeconds(10));
                await UniTask.WaitUntil(() => IsShown("production-planner-panel")).Timeout(System.TimeSpan.FromSeconds(5));

                // 計画がサーバーから戻り、画面に出ている
                // The plan came back from the server and the screen shows it
                var store = resolver.Resolve<ClientProductionPlanStore>();
                await UniTask.WaitUntil(() => store.Plans.Value.Count == 1).Timeout(System.TimeSpan.FromSeconds(10));
                Assert.AreEqual(MasterHolder.ItemMaster.GetItemGuid(unlocked), store.Plans.Value[0].Targets.Single().ItemGuid);
                Assert.IsFalse(IsShown("inventory-panel"), "持ち物は出ない");

                // インベントリへ戻る
                // Return to the inventory
                await TransitionTo(uiStateControl, UIStateEnum.PlayerInventory);
                await UniTask.WaitUntil(() => !IsShown("production-planner-panel") && IsShown("inventory-panel")).Timeout(System.TimeSpan.FromSeconds(5));

                #region Internal

                // 祖先まで display が Flex で、幅がある
                // Display is Flex up the ancestors and the element has width
                bool IsShown(string testid)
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

            #endregion
        }
        private sealed class UnlockTarget : Client.Tests.EditModeInPlayingTest.Util.ServerTestAction
        {
            private readonly ItemId _item;

            public UnlockTarget(ItemId item) => _item = item;

            protected override void ExecuteOnServer()
            {
                global::Game.Context.ServerContext.GetService<IGameUnlockStateDataController>().UnlockItem(_item);
            }
        }
    }
}
