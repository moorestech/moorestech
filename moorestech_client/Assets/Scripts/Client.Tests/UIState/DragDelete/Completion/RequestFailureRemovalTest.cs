using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.Block;
using Client.Game.InGame.BlockSystem.StateProcessor.ConnectionLine;
using Client.Game.InGame.BlockSystem.StateProcessor.ElectricWire;
using Client.Game.InGame.BlockSystem.StateProcessor.GearPole;
using Client.Game.InGame.Context;
using Client.Game.InGame.Entity.Removal;
using Client.Game.InGame.Train.RailGraph;
using Client.Game.InGame.Train.Unit;
using Client.Game.InGame.UI.UIState.State.DragDelete.Completion;
using Client.Network.API;
using Client.Tests.Common;
using Client.Tests.PlaceSystem.TrainCostIntegration;
using Cysharp.Threading.Tasks;
using Game.Block.Interface;
using Game.Train.SaveLoad;
using Game.Train.Unit;
using MessagePack;
using Mooresmaster.Localization.Generated;
using NUnit.Framework;
using Server.Boot;
using Server.Protocol.RequestFailure;
using Tests.Module.TestMod;
using UniRx;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Client.Tests.UIState.DragDelete.Completion
{
    public class RequestFailureRemovalTest
    {
        private VanillaApi _previousApi;
        private PlacementPacketCapture _capture;
        private GameObject _target;

        [SetUp]
        public void SetUp()
        {
            // 撤去コードは共有通信APIを参照するため、テスト用に差し替えて終了時に戻す
            // Removal code uses the shared network API, so substitute it for the test and restore it afterward
            _previousApi = ClientContext.VanillaApi;
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _capture = new PlacementPacketCapture();
            TestReflection.SetStaticProperty(typeof(ClientContext), nameof(ClientContext.VanillaApi), _capture.Api);
        }

        [TearDown]
        public void TearDown()
        {
            TestReflection.SetStaticProperty(typeof(ClientContext), nameof(ClientContext.VanillaApi), _previousApi);
            if (_target) Object.DestroyImmediate(_target);
            _capture?.Dispose();
        }

        [TestCase(RequestFailureKind.ItemStackCountExceedsMaxStack)]
        [TestCase(RequestFailureKind.Unknown)]
        public void BlockRemovalIsRejectedWithTheServerFailureReason(RequestFailureKind failureKind)
        {
            _target = new GameObject("Block deletion target");
            var block = _target.AddComponent<BlockGameObject>();
            TestReflection.SetField(block, "<BlockPosInfo>k__BackingField", new BlockPositionInfo(Vector3Int.zero, BlockDirection.North, Vector3Int.one));
            TestReflection.SetField(block, "<BlockInstanceId>k__BackingField", new BlockInstanceId(1));
            var target = _target.AddComponent<BlockGameObjectChild>();
            target.Init(block);

            var results = new List<DeleteCompletion>();
            using var subscription = target.OnDeleteCompleted.Subscribe(results.Add);
            target.Delete();
            Assert.IsEmpty(results);
            DeliverFailure(failureKind);
            AssertRejected(results.Single(), target.GetDeleteTargetKey(), failureKind);
            Assert.IsFalse(target.IsRemovable(out var reason));
            Assert.AreEqual(results[0].DenyReason, reason);
        }

        [TestCase(RequestFailureKind.ItemStackCountExceedsMaxStack)]
        [TestCase(RequestFailureKind.Unknown)]
        public void RailRemovalIsRejectedWithTheServerFailureReason(RequestFailureKind failureKind)
        {
            var cache = RailGraphClientCache.CreateForEditorTest();
            cache.UpsertNode(0, Guid.NewGuid(), Vector3.zero, new ConnectionDestination(Vector3Int.zero, 0, true), Vector3.forward, Vector3.back);
            cache.UpsertNode(2, Guid.NewGuid(), Vector3.one, new ConnectionDestination(Vector3Int.one, 0, true), Vector3.one + Vector3.forward, Vector3.one + Vector3.back);
            _target = new GameObject("Rail deletion target");
            _target.AddComponent<RailObjectIdCarrier>().SetRailObjectId(RailObjectIdCodec.ComputeRailObjectId(0, 2));
            var target = _target.AddComponent<DeleteTargetRail>();
            target.SetRailGraphCache(cache);

            var results = new List<DeleteCompletion>();
            using var subscription = target.OnDeleteCompleted.Subscribe(results.Add);
            target.Delete();
            Assert.IsEmpty(results);
            DeliverFailure(failureKind);
            AssertRejected(results.Single(), target.GetDeleteTargetKey(), failureKind);
        }

        [TestCase(ConnectionLineKind.ElectricWire, RequestFailureKind.ItemStackCountExceedsMaxStack)]
        [TestCase(ConnectionLineKind.ElectricWire, RequestFailureKind.Unknown)]
        [TestCase(ConnectionLineKind.GearChain, RequestFailureKind.ItemStackCountExceedsMaxStack)]
        [TestCase(ConnectionLineKind.GearChain, RequestFailureKind.Unknown)]
        public void LineRemovalIsRejectedWithTheServerFailureReason(ConnectionLineKind lineKind, RequestFailureKind failureKind)
        {
            IConnectionLineCommands commands = lineKind == ConnectionLineKind.ElectricWire ? new ElectricWireLineCommands() : new GearChainLineCommands();
            var key = new object();
            var result = commands.Disconnect(key, Vector3Int.zero, Vector3Int.one);
            Assert.AreEqual(UniTaskStatus.Pending, result.Status);
            DeliverFailure(failureKind);
            Assert.AreEqual(UniTaskStatus.Succeeded, result.Status);
            AssertRejected(result.GetAwaiter().GetResult(), key, failureKind);
        }

        [TestCase(RequestFailureKind.ItemStackCountExceedsMaxStack)]
        [TestCase(RequestFailureKind.Unknown)]
        public void TrainCarRemovalIsRejectedWithTheServerFailureReason(RequestFailureKind failureKind)
        {
            var carId = new TrainCarInstanceId(100);
            var cache = new TrainUnitClientCache(RailGraphClientCache.CreateForEditorTest());
            var cars = new List<TrainCarSnapshot> { new(carId, Guid.Empty, true, 1) };
            cache.Upsert(new TrainUnitSnapshotBundle(new TrainSimulationSnapshot(new TrainUnitInstanceId(Guid.NewGuid()), 0, 0, 0, 0, cars), null));
            var requests = new TrainCarRemovalRequests(cache, _capture.Api.Response.Removal);
            var key = new object();
            var results = new List<DeleteCompletion>();
            using var subscription = requests.Remove(carId, key).Subscribe(results.Add);

            Assert.AreEqual(DeleteCompletionKind.Pending, results.Single().Kind);
            DeliverFailure(failureKind);
            Assert.AreEqual(2, results.Count);
            AssertRejected(results[1], key, failureKind);
        }

        private void DeliverFailure(RequestFailureKind failureKind)
        {
            // 実要求に対応する失敗パケットを、本番受信ループと同じ振り分けへ渡す
            // Pass the matching failure packet through the same dispatch as the production receive loop
            var sequence = ProtocolPacketHeader.Read(_capture.ReadRequest()).SequenceId;
            Assert.IsTrue(_capture.Waiters.ContainsKey(sequence));
            var data = MessagePackSerializer.Serialize(new RequestFailureResponseMessagePack(failureKind, sequence));
            _capture.DispatchReceivedPacket(data);
            Assert.IsEmpty(_capture.Waiters);
        }

        private static void AssertRejected(DeleteCompletion completion, object key, RequestFailureKind failureKind)
        {
            var reason = failureKind == RequestFailureKind.ItemStackCountExceedsMaxStack
                ? LocalizationKeys.Ui.Delete.ItemStackLimitExceeded
                : LocalizationKeys.Ui.Delete.UnknownError;
            Assert.AreEqual(key, completion.TargetKey);
            Assert.AreEqual(DeleteCompletionKind.Rejected, completion.Kind);
            Assert.AreEqual(reason, completion.DenyReason);
        }
    }
}
