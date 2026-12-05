using System.Collections;
using System.Collections.Generic;
using Client.Common;
using Client.Game.InGame.Block;
using Client.Game.InGame.ColliderStreaming.Block;
using Client.Game.InGame.Context;
using Client.Game.InGame.DistanceCulling;
using Client.Game.InGame.Train.RailGraph;
using Client.Tests.Common;
using Client.Tests.PlaceSystem.TrainCostIntegration;
using Core.Master;
using Cysharp.Threading.Tasks;
using Game.Block.Interface;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using UniRx;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.VFX;
using Object = UnityEngine.Object;
using static Client.Tests.EditModeInPlayingTest.Util.EditModeInPlayingTestUtil;

namespace Client.Tests.Block
{
    [Category("CiShardClientPlay3")]
    public class BlockPlaceAnimationLifetimeTest
    {
        private readonly List<string> _missingReferenceLogs = new();
        [UnityTest]
        public IEnumerator RemovingReplacingOrDestroyingBlock_CancelsPlacement()
        {
            EnterPlayModeUtil();
            yield return new EnterPlayMode(expectDomainReload: true);
            Application.logMessageReceived += RecordMissingReference;
            yield return ExerciseBlockLifetimes().ToCoroutine();
        }

        [UnityTest]
        public IEnumerator RailPlacement_CompletesNormallyOrCancelsWhenRemovalStarts()
        {
            EnterPlayModeUtil();
            yield return new EnterPlayMode(expectDomainReload: true);
            yield return ExerciseRailAnimations().ToCoroutine();
        }

        [UnityTearDown]
        public IEnumerator RestoreEditMode()
        {
            Application.logMessageReceived -= RecordMissingReference;
            if (Application.isPlaying) yield return new ExitPlayMode();
            SessionState.SetBool("DebugObjectsBootstrap_Disabled", false);
        }

        private async UniTask ExerciseBlockLifetimes()
        {
            // ワールドは起動せず、API が参照するテスト用サーバー DI を先に組む
            // Build the test server DI required by the API without starting a world
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            using var packets = new PlacementPacketCapture();
            using var subscriptions = new CompositeDisposable();
            var prefab = CreateBlockTemplate();
            var originalMaterial = prefab.GetComponent<Renderer>().sharedMaterial;
            var originalId = ForUnitTestModBlockId.BlockId;
            var replacementId = ForUnitTestModBlockId.TransformedBlock;
            var prefabs = new Dictionary<BlockId, BlockPrefabInfo>();
            foreach (var id in new[] { originalId, replacementId })
                prefabs.Add(id, new BlockPrefabInfo(id, prefab, MasterHolder.BlockMaster.GetBlockMaster(id)));
            var previousApi = ClientContext.VanillaApi;
            var previousPrefabs = ClientContext.BlockGameObjectPrefabContainer;
            using var context = Disposable.Create(() => SetBlockContext(previousApi, previousPrefabs));
            SetBlockContext(packets.Api, new BlockGameObjectPrefabContainer(null, prefabs));

            // 旧個体の購読を残したまま、同じ実行で4つの寿命を試す
            // Keep listening to the old instances while exercising four lifetimes in one run
            var store = new GameObject("Block animation store").AddComponent<BlockGameObjectDataStore>();
            var parent = new GameObject("Parent to destroy").AddComponent<BlockGameObjectDataStore>();
            var completed = new List<BlockInstanceId>();
            var immediate = Place(store, Vector3Int.zero, 1);
            var late = Place(store, Vector3Int.right * 4, 2);
            var replaced = Place(store, Vector3Int.right * 8, 3);
            var destroyedWithParent = Place(parent, Vector3Int.right * 16, 4);
            var control = Place(store, Vector3Int.right * 12, 5);
            store.RemoveBlock(immediate.BlockPosInfo.OriginalPos);
            Assert.IsFalse(immediate.IsPlayingPlaceAnimation);
            var replacedPosition = replaced.BlockPosInfo.OriginalPos;
            store.PlaceBlock(replacedPosition, replacementId, BlockDirection.North, new BlockInstanceId(6), false);
            Assert.IsFalse(replaced.IsPlayingPlaceAnimation);
            Object.Destroy(parent.gameObject);

            // 距離カリングだけを受ける対照個体は設置完了まで生きる
            // The control receives only distance culling and survives to complete placement
            var collider = control.GetComponent<Collider>();
            var chunks = new DistanceCullingChunkTable(4f);
            using var registration = chunks.Add(collider.bounds, new BlockColliderCullingTarget(new[] { collider }));
            chunks.UpdateForCenter(Vector3.zero, 20f);
            Assert.IsTrue(collider.enabled);
            chunks.UpdateForCenter(Vector3.left * 40f, 20f);
            Assert.IsFalse(collider.enabled);

            await UniTask.Delay(2100);
            Assert.IsTrue(late.IsPlayingPlaceAnimation);
            var lateVfx = late.GetComponentInChildren<VisualEffect>(true).gameObject;
            var lateRenderer = late.GetComponent<Renderer>();
            store.RemoveBlock(late.BlockPosInfo.OriginalPos);
            Assert.IsFalse(late.IsPlayingPlaceAnimation);
            var removalMaterial = lateRenderer.sharedMaterial;
            Assert.AreNotSame(originalMaterial, removalMaterial);
            var removalStartedAt = Time.time;

            // 旧設置の完了時刻をまたいでも材質・VFXを復帰させない
            // Crossing the old completion time must not restore materials or VFX
            var removalDeadline = Time.realtimeSinceStartup + 2f;
            while (late != null && Time.realtimeSinceStartup < removalDeadline)
            {
                Assert.IsFalse(lateVfx.activeSelf);
                Assert.AreSame(removalMaterial, lateRenderer.sharedMaterial);
                if (Time.time - removalStartedAt < 0.2f) Assert.AreEqual(1f, removalMaterial.GetFloat("_DevolveRate"), 0.001f);
                await UniTask.Yield();
            }
            Assert.IsTrue(late == null, "Late removal did not destroy the block");
            await UniTask.Delay(350);

            Assert.IsTrue(immediate == null && replaced == null && destroyedWithParent == null);
            var replacement = store.GetBlockGameObject(replacedPosition);
            Assert.IsTrue(replacement != null);
            Assert.AreEqual(replacementId, replacement.BlockId);
            Assert.IsTrue(control != null && !control.IsPlayingPlaceAnimation);
            Assert.IsTrue(control.GetComponentInChildren<VisualEffect>(true).gameObject.activeSelf);
            Assert.AreSame(originalMaterial, control.GetComponent<Renderer>().sharedMaterial);
            CollectionAssert.AreEqual(new[] { control.BlockInstanceId }, completed);
            Assert.IsEmpty(_missingReferenceLogs);

            #region Internal
            BlockGameObject Place(BlockGameObjectDataStore targetStore, Vector3Int position, int instanceId)
            {
                targetStore.PlaceBlock(position, originalId, BlockDirection.North, new BlockInstanceId(instanceId), true);
                var block = targetStore.GetBlockGameObject(position);
                Assert.IsTrue(block.IsPlayingPlaceAnimation);
                Assert.IsFalse(block.GetComponentInChildren<VisualEffect>(true).gameObject.activeSelf);
                block.OnFinishedPlaceAnimation.Subscribe(value => completed.Add(value.BlockInstanceId)).AddTo(subscriptions);
                return block;
            }
            #endregion
        }

        private static async UniTask ExerciseRailAnimations()
        {
            var normal = GameObject.CreatePrimitive(PrimitiveType.Cube).AddComponent<BezierRailChain>();
            var interrupted = GameObject.CreatePrimitive(PrimitiveType.Cube).AddComponent<BezierRailChain>();
            var renderer = normal.GetComponent<Renderer>();
            var original = renderer.sharedMaterial;
            var normalPlacement = normal.PlaceAnimation();
            var interruptedPlacement = interrupted.PlaceAnimation().SuppressCancellationThrow();
            // レール呼び出し側にも中断が伝わり、後続の材質再取得は実行されない
            // Cancellation reaches the rail caller and skips its material recapture
            await interrupted.RemoveAnimation();
            Assert.IsTrue(await interruptedPlacement);
            await normalPlacement;
            Assert.AreSame(original, renderer.sharedMaterial);
            LogAssert.NoUnexpectedReceived();
        }

        private static GameObject CreateBlockTemplate()
        {
            var prefab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            prefab.layer = LayerConst.BlockLayer;
            var vfxRoot = new GameObject("VFX");
            vfxRoot.transform.SetParent(prefab.transform, false);
            var smoke = new GameObject("Smoke");
            smoke.transform.SetParent(vfxRoot.transform, false);
            smoke.AddComponent<VisualEffect>();
            prefab.SetActive(false);
            return prefab;
        }

        private static void SetBlockContext(Client.Network.API.VanillaApi api, BlockGameObjectPrefabContainer prefabs)
        {
            TestReflection.SetStaticProperty(typeof(ClientContext), nameof(ClientContext.VanillaApi), api);
            TestReflection.SetStaticProperty(typeof(ClientContext), nameof(ClientContext.BlockGameObjectPrefabContainer), prefabs);
        }
        private void RecordMissingReference(string message, string stackTrace, LogType type)
        {
            if (message.Contains(nameof(MissingReferenceException))) _missingReferenceLogs.Add(message);
        }
    }
}
