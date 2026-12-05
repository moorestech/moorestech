using System;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Game.Block.Interface.Extension;
using Tests.Util.Rocket;
using UnityEngine;
using UnityEngine.TestTools;
using Core.Item.Interface;
using Game.Block.Blocks.RocketLaunchPad;
using Game.Block.Blocks.RocketLaunchPad.Stage;
using Game.Block.Interface.State;
using Game.Context;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;

namespace Tests.UnitTest.Game.RocketLaunchPad
{
    public class RocketLaunchPadStageTest
    {
        [SetUp]
        public void Setup()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [Test]
        public void 空の積荷では積載段階を作れない()
        {
            var empty = new RocketCargo(ServerContext.ItemStackFactory.CreatEmpty(), Array.Empty<IItemStack>());

            // 積荷を持つ全段階で同じ不変条件を保証する
            // Every loaded stage enforces the same invariant
            Assert.Throws<ArgumentException>(() => new BuildingStage(empty, 10));
            Assert.Throws<ArgumentException>(() => new AwaitingLaunchCommandStage(empty));
            Assert.Throws<ArgumentException>(() => new ReadyToLaunchStage(empty));
        }

        [Test]
        public void 残りゼロの建造段階は作れず打ち上げ中の残りゼロは到着待ちとして作れる()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new BuildingStage(CreateCargo(), 0));
            // 打ち上げ中の残り0は上昇し終えた到着待ち（宇宙エレベーター昇降機の頂上待ちと同じ）
            // Zero remaining while launching is the post-ascent arrival wait (as the climber waits at the top)
            Assert.AreEqual(0u, new LaunchingStage(ServerContext.ItemStackFactory.Create(ForUnitTestItemId.SatellitePayloadId, 1), 0).RemainingTicks);
        }

        [Test]
        public void 積荷の無い打ち上げ中段階は作れない()
        {
            Assert.Throws<ArgumentException>(() => new LaunchingStage(ServerContext.ItemStackFactory.CreatEmpty(), 1));
        }

        [Test]
        public void 積荷と進行時間は該当する段階だけが持つ()
        {
            var cargo = CreateCargo();
            RocketLaunchPadStage building = new BuildingStage(cargo, 10);
            RocketLaunchPadStage awaitingLaunch = new AwaitingLaunchCommandStage(cargo);
            RocketLaunchPadStage ready = new ReadyToLaunchStage(cargo);
            RocketLaunchPadStage launching = new LaunchingStage(ServerContext.ItemStackFactory.Create(ForUnitTestItemId.SatellitePayloadId, 1), 20);

            // 撤去返却と時間進行は段階の型から判別する
            // Removal refunds and time progression are determined from stage types
            Assert.IsInstanceOf<LoadedRocketStage>(building);
            Assert.IsInstanceOf<LoadedRocketStage>(awaitingLaunch);
            Assert.IsInstanceOf<LoadedRocketStage>(ready);
            Assert.IsNotInstanceOf<LoadedRocketStage>(IdleStage.Instance);
            Assert.IsNotInstanceOf<LoadedRocketStage>(AwaitingBuildCommandStage.Instance);
            Assert.IsNotInstanceOf<LoadedRocketStage>(launching);
            Assert.AreSame(cargo, ((LoadedRocketStage)building).Cargo);
            Assert.AreSame(cargo, ((LoadedRocketStage)awaitingLaunch).Cargo);
            Assert.AreSame(cargo, ((LoadedRocketStage)ready).Cargo);

            Assert.IsInstanceOf<IProgressingStage>(building);
            Assert.IsInstanceOf<IProgressingStage>(launching);
            Assert.IsNotInstanceOf<IProgressingStage>(ready);
            Assert.IsNotInstanceOf<IProgressingStage>(awaitingLaunch);
            Assert.IsNotInstanceOf<IProgressingStage>(IdleStage.Instance);
            Assert.IsNotInstanceOf<IProgressingStage>(AwaitingBuildCommandStage.Instance);
            Assert.AreEqual(10u, ((IProgressingStage)building).RemainingTicks);
            Assert.AreEqual(20u, ((IProgressingStage)launching).RemainingTicks);
        }

        [Test]
        public void 各段階は持つ積荷を返す()
        {
            var cargo = CreateCargo();
            var payload = ServerContext.ItemStackFactory.Create(ForUnitTestItemId.SatellitePayloadId, 1);

            // 打ち上げ前は積荷と資材、打ち上げ中は積荷だけ、それ以外は空
            // Payload and materials before launch, payload only during ascent, empty otherwise
            CollectionAssert.AreEqual(cargo.AllItems(), new BuildingStage(cargo, 1).CargoOnBoard().AllItems());
            CollectionAssert.AreEqual(cargo.AllItems(), new AwaitingLaunchCommandStage(cargo).CargoOnBoard().AllItems());
            CollectionAssert.AreEqual(cargo.AllItems(), new ReadyToLaunchStage(cargo).CargoOnBoard().AllItems());
            CollectionAssert.AreEqual(new[] { payload }, new LaunchingStage(payload, 1).CargoOnBoard().AllItems());
            Assert.IsEmpty(IdleStage.Instance.CargoOnBoard().AllItems());
            Assert.IsEmpty(AwaitingBuildCommandStage.Instance.CargoOnBoard().AllItems());
        }

        [Test]
        public void 各段階は固定した通信とセーブの段階値を返す()
        {
            var cargo = CreateCargo();
            RocketLaunchPadStage[] stages =
            {
                IdleStage.Instance, AwaitingBuildCommandStage.Instance, new BuildingStage(cargo, 1),
                new AwaitingLaunchCommandStage(cargo), new ReadyToLaunchStage(cargo), new LaunchingStage(ServerContext.ItemStackFactory.Create(ForUnitTestItemId.SatellitePayloadId, 1), 1),
            };

            // セーブ済みの整数値と型の対応を固定する
            // Pin the mapping between stage types and persisted integer values
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4, 5 }, stages.Select(stage => (int)stage.Phase));
            Assert.AreEqual(RocketLaunchPadPhase.ReadyToLaunch, stages[4].Phase);
        }

        [Test]
        public void 撤去返却は積荷と空でない資材を含む()
        {
            var payload = ServerContext.ItemStackFactory.Create(ForUnitTestItemId.SatellitePayloadId, 1);
            var material = ServerContext.ItemStackFactory.Create(ForUnitTestItemId.RocketCaseId, 2);
            var cargo = new RocketCargo(payload, new[] { material, ServerContext.ItemStackFactory.CreatEmpty() });

            // 欠損マスタで空になった資材は返却品から除外する
            // Exclude materials emptied by missing-master pruning from the refund
            Assert.IsTrue(cargo.IsLoaded);
            CollectionAssert.AreEqual(new[] { payload, material }, cargo.AllItems());
        }

        [Test]
        public void 全段階に進行と操作と表示の実装が必須である()
        {
            // 新段階の追加時に省略できない抽象契約を検査する
            // Check abstract contracts that a new stage cannot omit
            var operations = new[] { "Advance", "RequestBuild", "RequestLaunch", "OnFirstLaunch", "GetRequestPower", "CalculateProgress" };
            var baseType = typeof(RocketLaunchPadStage);
            var stageTypes = baseType.Assembly.GetTypes().Where(type => baseType.IsAssignableFrom(type) && !type.IsAbstract).ToArray();
            Assert.AreEqual(6, stageTypes.Length);
            foreach (var operation in operations)
            {
                Assert.IsTrue(baseType.GetMethod(operation, BindingFlags.NonPublic | BindingFlags.Instance).IsAbstract);
                foreach (var type in stageTypes)
                {
                    var method = type.GetMethod(operation, BindingFlags.NonPublic | BindingFlags.Instance);
                    Assert.IsFalse(method.IsAbstract);
                    Assert.AreEqual(type, method.DeclaringType);
                }
            }

            // 積荷の所在は中間基底が継承してよいため、抽象契約と非抽象の実装だけを確かめる
            // Cargo location may be inherited from an intermediate base, so check only abstract contract and concrete implementation
            Assert.IsTrue(baseType.GetMethod("CargoOnBoard", BindingFlags.NonPublic | BindingFlags.Instance).IsAbstract);
            foreach (var type in stageTypes)
            {
                var method = type.GetMethod("CargoOnBoard", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.IsFalse(method.IsAbstract);
                Assert.AreNotEqual(baseType, method.DeclaringType);
            }
        }

        private static RocketCargo CreateCargo()
        {
            return new RocketCargo(ServerContext.ItemStackFactory.Create(ForUnitTestItemId.SatellitePayloadId, 1), Array.Empty<IItemStack>());
        }
    }
}
