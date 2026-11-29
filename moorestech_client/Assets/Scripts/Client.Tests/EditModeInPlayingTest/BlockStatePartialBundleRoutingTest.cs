using System.Collections;
using System.Linq;
using Client.Game.InGame.Block;
using Client.Game.InGame.Context;
using Core.Master;
using Cysharp.Threading.Tasks;
using Game.Block.Blocks.GearChainPole;
using Game.Block.Interface;
using Mooresmaster.Model.BlocksModule;
using NUnit.Framework;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;
using UnityEngine.TestTools;
using static Client.Tests.EditModeInPlayingTest.Util.EditModeInPlayingTestUtil;

namespace Client.Tests.EditModeInPlayingTest
{
    /// <summary>
    ///     ブロック状態の束がクライアントで座標からブロックへ振り分けられることを、全員へ送り続ける項目(チェーンポールの接続)で確かめる（ADR 0091・0109）。撤去して同じ座標に置き直した後も届くことまで見る
    ///     Verifies the client routes the block-state bundle to blocks by position, using an item still broadcast to everyone (chain pole connections) (ADR 0091, 0109), including after removing and re-placing at the same position
    /// </summary>
    // shard割当はクラスと一緒に移動・改名される
    // The shard assignment travels with the class through moves and renames
    [Category("CiShardClientPlay2")]
    public class BlockStatePartialBundleRoutingTest
    {
        // 待ちの上限。約15秒（900フレーム）
        // Upper bound for each wait, about 15 seconds (900 frames)
        private const int WaitFrameLimit = 900;

        [UnityTest]
        public IEnumerator チェーンポールの状態が束で届き再設置後も届く()
        {
            EnterPlayModeUtil();

            // yield return new EnterPlayMode　は必ず[UnityTest]関数の直下で呼び出すこと。そうでないとなぜかわからないがプレイモードに入らない
            // Always call yield return new EnterPlayMode directly under the [UnityTest] function. Otherwise, for unknown reasons, it will not enter PlayMode.
            yield return new EnterPlayMode(expectDomainReload: true);

            // EnterPlayMode時のテストフレームワーク内部エラーでテストが失敗するのを防ぐ
            // Prevent test failure from test framework internal errors during EnterPlayMode.
            LogAssert.ignoreFailingMessages = true;

            yield return Body().ToCoroutine();

            yield return new ExitPlayMode();

            // テスト終了後にデバッグオブジェクト無効化フラグをクリア
            // Clear debug objects disabled flag after test.
#if UNITY_EDITOR
            SessionState.SetBool("DebugObjectsBootstrap_Disabled", false);
#endif

            #region Internal

            async UniTask Body()
            {
                // 起動用Modにチェーンポールが無いので、テスト用modの定義を足した複製で起動する
                // The boot mod has no chain pole, so boot a copy with the unit-test mod's definition added
                await LoadMainGame(BlockStatePartialBundleRoutingTestMod.Create(), null);

                var poleName = MasterHolder.BlockMaster.Blocks.Data.First(block => block.BlockParam is GearChainPoleBlockParam).Name;
                var pos = new Vector3Int(3, 0, 3);
                await PlacePoleAndAssertStateArrives(poleName, pos, "1回目");

                Assert.IsTrue(RemoveBlock(pos), "チェーンポールを撤去できるべき");
                for (var i = 0; i < WaitFrameLimit && ClientDIContext.BlockGameObjectDataStore.TryGetBlockGameObject(pos, out _); i++) await UniTask.Yield();
                Assert.IsFalse(ClientDIContext.BlockGameObjectDataStore.TryGetBlockGameObject(pos, out _), "クライアントからチェーンポールが消えるべき");
                await PlacePoleAndAssertStateArrives(poleName, pos, "再設置後");
            }

            async UniTask PlacePoleAndAssertStateArrives(string poleName, Vector3Int pos, string label)
            {
                // 新しいBlockGameObjectは項目を持たず、ApplyBlockState経由でのみ項目が入る
                // A fresh BlockGameObject holds no item; items only arrive through ApplyBlockState
                PlaceBlock(poleName, pos, BlockDirection.North);
                var view = await WaitBlockGameObjectSpawn(pos);
                for (var i = 0; i < WaitFrameLimit && !HasPoleState(view); i++) await UniTask.Yield();
                Assert.IsTrue(HasPoleState(view), $"{label} チェーンポールの接続の状態が束で届くべき");
            }

            bool HasPoleState(BlockGameObject view)
            {
                return view.GetStateDetail<GearChainPoleStateDetail>(GearChainPoleStateDetail.BlockStateDetailKey) != null;
            }

            #endregion
        }
    }
}
