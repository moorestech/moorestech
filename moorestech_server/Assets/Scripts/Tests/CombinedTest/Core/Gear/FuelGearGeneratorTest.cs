using System;
using System.Collections.Generic;
using System.Linq;
using Core.Inventory;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.Fluid;
using Game.Block.Blocks.Gear;
using Game.Block.Blocks.PowerGenerator;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Fluid;
using Game.Gear.Common;
using Mooresmaster.Model.BlocksModule;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.Util;
using UniRx;
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear
{
    public class FuelGearGeneratorTest
    {
        // 蒸気のFluidIdを取得するためのヘルパー
        public static FluidId SteamFluidId => MasterHolder.FluidMaster.GetFluidId(new("00000000-0000-0000-1234-000000000002"));

        
        // 燃料消費の確率抽選が世界共有の乱数でないと、同じスナップショットとパケット列を再生しても燃料の残りがずれる
        // If the fuel-consumption roll does not come from the shared world random, replaying the same snapshot and packets leaves a different fuel remainder
        [Test]
        public void 稼働率未満の燃料消費抽選はGameRandomを1回だけ引く()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var param = (FuelGearGeneratorBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.FuelGearGeneratorId).BlockParam;
            var inventoryService = new OpenableInventoryItemDataStoreService((slot, itemStack) => { }, ServerContext.ItemStackFactory, 1);
            var fuelService = new FuelGearGeneratorFuelService(param, inventoryService, new FuelGearGeneratorFluidComponent(100f));

            // 燃料が残っている状態にしないと消費の抽選そのものが走らない
            // Without remaining fuel the consumption roll never runs at all
            var steamGuid = MasterHolder.FluidMaster.GetFluidMaster(SteamFluidId).FluidGuid;
            fuelService.Restore(new FuelGearGeneratorSaveData
            {
                ActiveFuelType = FuelGearGeneratorFuelService.FuelType.Fluid.ToString(),
                RemainingFuelSeconds = 60d,
                CurrentFuelFluidGuidStr = steamGuid.ToString(),
            });
            Assert.Greater(fuelService.RemainingFuelTicks, 1u, "燃料が有効になっていない（テストの前提が崩れている）");

            var drawnOnce = GameRandomDrawAssert.StateAfterDraws(1);
            GameRandomDrawAssert.BeginDrawCount();
            fuelService.Update(0.5f);
            GameRandomDrawAssert.AssertDrawn(drawnOnce, "稼働率未満の燃料消費抽選が世界共有の乱数を引いていない");

            // 稼働率1は確定消費なので1回も引いてはならない
            // A full operating rate consumes deterministically, so it must not draw at all
            var untouched = GameRandomDrawAssert.StateAfterDraws(0);
            GameRandomDrawAssert.BeginDrawCount();
            fuelService.Update(1f);
            GameRandomDrawAssert.AssertDrawn(untouched, "確定消費の経路が乱数を引いている");
        }

        [Test]
        public void MaxGenerateTest()
        {
            // Maxになるまでの時間文分液体を供給し続ける
            // アップデート中、前回よりもRPM、トルクが増加していることを確認する
            // 最大になる時間になったときに、RPM、トルクが最大値になっていることを確認する
            
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var worldBlockDatastore = ServerContext.WorldBlockDatastore;
            
            var blockMaster = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.FuelGearGeneratorId);
            var steamGeneratorParam = blockMaster.BlockParam as FuelGearGeneratorBlockParam;
            
            // パラメータの取得
            var maxRpm = steamGeneratorParam.GenerateMaxRpm;
            var maxTorque = steamGeneratorParam.GenerateMaxTorque;
            var timeToMax = steamGeneratorParam.TimeToMax;
            
            // Steam Gear Generatorを設置
            worldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.FuelGearGeneratorId, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var steamGeneratorBlock);
            
            // 蒸気供給用の複数のパイプを設置（十分な供給量を確保）
            worldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.FluidPipe, new Vector3Int(0, 0, -1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var fluidPipeBlock1);
            worldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.FluidPipe, new Vector3Int(1, 0, 0), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var fluidPipeBlock2);
            worldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.FluidPipe, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var fluidPipeBlock3);
            worldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.FluidPipe, new Vector3Int(-1, 0, 0), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var fluidPipeBlock4);
            var pipes = new[] { fluidPipeBlock1, fluidPipeBlock2, fluidPipeBlock3, fluidPipeBlock4 };
            
            
            // ギアコンポーネントを取得
            var gearGeneratorComponent = steamGeneratorBlock.GetComponent<IGearGenerator>();
            
            // 初期化フェーズ：流体転送とSteamGeneratorの起動を確実に行う
            for (int i = 0; i < 4; i++)
            {
                SetSteam();
                GameUpdater.RunFrames(1);
            }

            // アップデートループ（tick数で制御）
            // Update loop (controlled by tick count)
            var maxTicks = (int)((timeToMax + 0.5) * GameUpdater.TicksPerSecond);
            var previousRpm = gearGeneratorComponent.GenerateRpm.AsPrimitive();
            var previousTorque = gearGeneratorComponent.GenerateTorque.AsPrimitive();

            for (var tick = 0; tick < maxTicks; tick++)
            {
                // すべてのパイプに蒸気を充填
                SetSteam();

                // アップデート
                GameUpdater.RunFrames(1);

                var generateRpm = gearGeneratorComponent.GenerateRpm.AsPrimitive();
                var generateTorque = gearGeneratorComponent.GenerateTorque.AsPrimitive();

                // 増加傾向があったことを確認（等しい場合も許容）
                Assert.IsTrue(previousRpm <= generateRpm && previousTorque <= generateTorque, "RPMまたはトルクが時間経過とともに減少しています");
                Debug.Log($"GenerateRpm: {generateRpm}, GenerateTorque: {generateTorque}");

                if (maxRpm <= generateRpm && maxTorque <= generateTorque)
                {
                    break;
                }

                // 両方が前回より大きい場合のみ更新
                if (previousRpm < generateRpm || previousTorque < generateTorque)
                {
                    previousRpm = generateRpm;
                    previousTorque = generateTorque;
                }
            }
            
            
            // 最大値に達していることを確認（誤差を考慮）
            Assert.AreEqual(maxRpm, gearGeneratorComponent.CurrentRpm.AsPrimitive(), maxRpm * 0.5, "RPMが最大値に達していません");
            Assert.AreEqual(maxTorque, gearGeneratorComponent.CurrentTorque.AsPrimitive(), maxTorque * 0.5, "トルクが最大値に達していません");
            // 最大値に達した時間が+-0.5秒以内になっていることを確認
            Assert.IsTrue(Math.Abs(gearGeneratorComponent.GenerateRpm.AsPrimitive() - maxRpm) < 0.5, "RPMが最大値に達している時間が+-0.5秒以内になっていません");
            
            // ------ パイプがなくなった時、徐々に速度が落ちていくことを検証する ------
            
            // 全てのパイプを削除する
            worldBlockDatastore.RemoveBlock(fluidPipeBlock1.BlockPositionInfo.OriginalPos, BlockRemoveReason.ManualRemove);
            worldBlockDatastore.RemoveBlock(fluidPipeBlock2.BlockPositionInfo.OriginalPos, BlockRemoveReason.ManualRemove);
            worldBlockDatastore.RemoveBlock(fluidPipeBlock3.BlockPositionInfo.OriginalPos, BlockRemoveReason.ManualRemove);
            worldBlockDatastore.RemoveBlock(fluidPipeBlock4.BlockPositionInfo.OriginalPos, BlockRemoveReason.ManualRemove);
            
            // まだ前回と同じ値なので1回だけアップデートしておく
            GameUpdater.RunFrames(1);

            // 減速テスト前に現在の値を記録（最大値のはず）
            previousRpm = gearGeneratorComponent.GenerateRpm.AsPrimitive();
            previousTorque = gearGeneratorComponent.GenerateTorque.AsPrimitive();

            // 減速ループ（tick数で制御）
            // Deceleration loop (controlled by tick count)
            var hasStartedDecelerating = false;
            var elapsedTicks = 0;
            for (var tick = 0; tick < maxTicks; tick++)
            {
                // アップデート
                GameUpdater.RunFrames(1);
                elapsedTicks++;

                var generateRpm = gearGeneratorComponent.GenerateRpm.AsPrimitive();
                var generateTorque = gearGeneratorComponent.GenerateTorque.AsPrimitive();
                Debug.Log($"GenerateRpm: {generateRpm}, GenerateTorque: {generateTorque}");

                // 減少傾向があったことを確認
                if (!hasStartedDecelerating && (generateRpm < previousRpm || generateTorque < previousTorque))
                {
                    hasStartedDecelerating = true;
                }

                // 減速が始まったら、常に前回以下であることを確認
                if (hasStartedDecelerating && generateTorque != 0 && generateRpm != 0)
                {
                    Assert.IsTrue(generateRpm <= previousRpm && generateTorque <= previousTorque, $"RPMまたはトルクが時間経過とともに減少していません。現在の値: {generateRpm} {generateTorque} 前回の値: {previousRpm} {previousTorque}");
                }

                // 値を更新
                previousRpm = generateRpm;
                previousTorque = generateTorque;

                // ゼロになったら終了
                if (generateRpm == 0 && generateTorque == 0)
                {
                    break;
                }
            }

            // ゼロになっていることを確認
            Assert.AreEqual(0, gearGeneratorComponent.CurrentRpm.AsPrimitive(), 0.5, "RPMが0になっていません");
            Assert.AreEqual(0, gearGeneratorComponent.CurrentTorque.AsPrimitive(), 0.5, "トルクが0になっていません");
            // ゼロに達した時間が適切であることを確認（tick数で判定）
            var elapsedSeconds = elapsedTicks * GameUpdater.SecondsPerTick;
            Assert.IsTrue(Math.Abs(gearGeneratorComponent.GenerateRpm.AsPrimitive()) < 0.5, $"RPMが0になっている時間が+-0.5秒以内になっていません。0になった秒数：{elapsedSeconds}"); 
            
            #region Internal
            
            // 蒸気をパイプに供給
            void SetSteam()
            {
                foreach (var pipeBlock in pipes)
                {
                    var pipe = pipeBlock.GetComponent<FluidPipeComponent>();
                    var steamStack = new FluidStack(10000d, SteamFluidId); // 大量の蒸気を供給
                    pipe.AddLiquid(steamStack, default);
                }
            }
            
  #endregion
        }
        
        [Test]
        public void ItemFuelGeneratesWithoutFluid()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var worldBlockDatastore = ServerContext.WorldBlockDatastore;
            
            worldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.FuelGearGeneratorId, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var steamGeneratorBlock);
            
            var generatorComponent = steamGeneratorBlock.GetComponent<FuelGearGeneratorComponent>();
            var inventory = steamGeneratorBlock.GetComponent<IOpenableBlockInventoryComponent>();
            var openableInventory = (IOpenableInventory)inventory;
            var fluidComponent = steamGeneratorBlock.GetComponent<FuelGearGeneratorFluidComponent>();
            
            var blockMaster = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.FuelGearGeneratorId);
            var param = blockMaster.BlockParam as FuelGearGeneratorBlockParam;
            var fuelItemId = MasterHolder.ItemMaster.GetItemId(new Guid("00000000-0000-0000-1234-000000000001"));
            
            openableInventory.InsertItem(fuelItemId, 80);
            var initialTotalFuel = openableInventory.InventoryItems.Sum(item => item.Count);

            // 最大出力に到達するまで燃料を供給し続ける（tick数で制御）
            // Continue feeding fuel until the generator reaches peak output (controlled by tick count)
            var accelerationTicks = (int)((param.TimeToMax + 2) * GameUpdater.TicksPerSecond);
            var reachedMax = false;
            for (var tick = 0; tick < accelerationTicks; tick++)
            {
                GameUpdater.RunFrames(1);
                if (param.GenerateMaxRpm - 0.5f <= generatorComponent.GenerateRpm.AsPrimitive() &&
                    param.GenerateMaxTorque - 0.5f <= generatorComponent.GenerateTorque.AsPrimitive())
                {
                    reachedMax = true;
                    break;
                }
            }

            Assert.IsTrue(reachedMax, "アイテム燃料のみで最大回転数に到達しませんでした");
            Assert.AreEqual(FluidMaster.EmptyFluidId, fluidComponent.SteamTank.FluidId, "液体燃料を使用していないはずです");
            var remainingFuelTotal = openableInventory.InventoryItems.Sum(item => item.Count);
            Assert.Less(remainingFuelTotal, initialTotalFuel, "燃料アイテムが消費されていません");

            // 燃料切れ後の挙動を検証するためインベントリを強制的に空にする
            // Force the inventory to empty to validate post-fuel shutdown behavior
            var emptyStack = ServerContext.ItemStackFactory.CreatEmpty();
            for (var slot = 0; slot < inventory.GetSlotSize(); slot++)
            {
                inventory.SetItem(slot, emptyStack);
            }

            var rpmBeforeDrain = generatorComponent.GenerateRpm.AsPrimitive();
            var torqueBeforeDrain = generatorComponent.GenerateTorque.AsPrimitive();

            // 負荷ゼロの状態では出力が維持されることを確認する（tick数で制御）
            // Confirm that output is maintained while operating with zero load (controlled by tick count)
            var decelerationTicks = (int)((param.TimeToMax + 2) * GameUpdater.TicksPerSecond);
            var minObservedRpm = rpmBeforeDrain;
            var minObservedTorque = torqueBeforeDrain;
            for (var tick = 0; tick < decelerationTicks; tick++)
            {
                GameUpdater.RunFrames(1);
                var currentRpm = generatorComponent.GenerateRpm.AsPrimitive();
                var currentTorque = generatorComponent.GenerateTorque.AsPrimitive();
                if (currentRpm < minObservedRpm) minObservedRpm = currentRpm;
                if (currentTorque < minObservedTorque) minObservedTorque = currentTorque;
            }

            Assert.GreaterOrEqual(minObservedRpm, rpmBeforeDrain - 0.5f, "負荷ゼロでは回転数が維持されるべきです");
            Assert.GreaterOrEqual(minObservedTorque, torqueBeforeDrain - 0.5f, "負荷ゼロではトルクが維持されるべきです");
        }

        [Test]
        public void BlockStateObservableTest()
        {
            // 蒸気投入→加速→定常→蒸気切れ→減速の一巡で、配る状態(発電機の画面用だけ)と、その中身が動いたtickにだけ通知が来ることを確かめる
            // Over one cycle of steam supply, acceleration, steady running, steam loss and deceleration, check the delivered state (generator screen only) and that notices come only on ticks its contents move
            // 回転数・トルクは歯車の複製から読まれるので、ここではコンポーネントの出力で遷移を見る
            // Rpm and torque are read from the gear replica, so transitions are observed via the component's output here
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var worldBlockDatastore = ServerContext.WorldBlockDatastore;
            var param = (FuelGearGeneratorBlockParam)MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.FuelGearGeneratorId).BlockParam;

            // 蒸気機関と、蒸気を十分に送る4本のパイプを置く
            // Place the steam engine and four pipes that feed enough steam
            worldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.FuelGearGeneratorId, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var steamGeneratorBlock);
            worldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.FluidPipe, new Vector3Int(0, 0, -1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var fluidPipeBlock1);
            worldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.FluidPipe, new Vector3Int(1, 0, 0), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var fluidPipeBlock2);
            worldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.FluidPipe, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var fluidPipeBlock3);
            worldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.FluidPipe, new Vector3Int(-1, 0, 0), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var fluidPipeBlock4);
            var pipes = new[] { fluidPipeBlock1, fluidPipeBlock2, fluidPipeBlock3, fluidPipeBlock4 };

            var generator = steamGeneratorBlock.GetComponent<FuelGearGeneratorComponent>();
            var stateObservable = steamGeneratorBlock.GetComponent<IBlockStateObservable>();
            var fluidComponent = steamGeneratorBlock.GetComponent<FuelGearGeneratorFluidComponent>();
            var stateChangeCount = 0;
            using var subscription = stateObservable.OnChangeBlockState.Subscribe(_ => stateChangeCount++);
            byte[] lastDeliveredDetail = null;

            // 初期状態: 止まっていて蒸気も無い。配るのは発電機の画面用の1項目だけ
            // Initial state: stopped with no steam; the only delivered entry is the one for the generator screen
            GameUpdater.UpdateOneTick();
            AssertOnlyPowerGeneratorDetail();
            lastDeliveredDetail = stateObservable.GetBlockStateDetails()[0].Value;
            Assert.AreEqual(0f, generator.GenerateRpm.AsPrimitive(), 0.01f);
            Assert.AreEqual(0f, generator.GenerateTorque.AsPrimitive(), 0.01f);
            Assert.AreEqual(0d, fluidComponent.SteamTank.Amount, 0.01d);
            Assert.AreEqual(FluidMaster.EmptyFluidId, fluidComponent.SteamTank.FluidId);

            // 加速: 蒸気を送り続けると回転数が上がり、燃料の燃え始めが通知される
            // Acceleration: feeding steam raises the rpm, and the start of the fuel burn is announced
            for (var i = 0; i < 40 && generator.GenerateRpm.AsPrimitive() <= 0f; i++) FeedSteamTick();
            var acceleratingRpm = generator.GenerateRpm.AsPrimitive();
            FeedSteamTick();
            Assert.Greater(acceleratingRpm, 0f, "RPMが0より大きくありません");
            Assert.Greater(generator.GenerateRpm.AsPrimitive(), acceleratingRpm, "加速中にRPMが増えていません");
            Assert.Greater(generator.GenerateTorque.AsPrimitive(), 0f, "トルクが0より大きくありません");
            Assert.Greater(fluidComponent.SteamTank.Amount, 0d, "蒸気量が0より大きくありません");
            Assert.AreEqual(SteamFluidId, fluidComponent.SteamTank.FluidId, "蒸気IDが正しくありません");
            Assert.Greater(stateChangeCount, 0, "OnChangeBlockStateが発火していません");

            // 定常: 最大回転数に達して回り続ける。回転数が動いても配る中身が動かなければ通知は来ない
            // Steady running: the rpm reaches the maximum and holds; rpm moves alone bring no notice unless the delivered contents move
            for (var i = 0; i < 600 && generator.GenerateRpm.AsPrimitive() < param.GenerateMaxRpm - 0.01f; i++) FeedSteamTick();
            Assert.AreEqual(param.GenerateMaxRpm, generator.GenerateRpm.AsPrimitive(), 0.01f, "最大回転数に達していません");
            var steadyStartCount = stateChangeCount;
            for (var i = 0; i < 30; i++) FeedSteamTick();
            Assert.AreEqual(steadyStartCount, stateChangeCount, "定常の間は配る中身が動かず通知されないはず");
            var previousCount = stateChangeCount;

            // 蒸気切れ: パイプを外すと減速が始まり、燃料が尽きたことが通知される
            // Steam loss: removing the pipes starts deceleration, and running out of fuel is announced
            foreach (var pipe in pipes) worldBlockDatastore.RemoveBlock(pipe.BlockPositionInfo.OriginalPos, BlockRemoveReason.ManualRemove);
            var runningRpm = generator.GenerateRpm.AsPrimitive();
            for (var i = 0; i < 40 && generator.GenerateRpm.AsPrimitive() >= runningRpm; i++) TickAndCheckNotice();
            Assert.Less(generator.GenerateRpm.AsPrimitive(), runningRpm, "蒸気切れ後に減速していません");

            // 停止: 減速しきって回転数が0に戻る
            // Stop: deceleration completes and the rpm returns to 0
            for (var i = 0; i < 2000 && generator.GenerateRpm.AsPrimitive() > 0f; i++) TickAndCheckNotice();
            Assert.AreEqual(0f, generator.GenerateRpm.AsPrimitive(), "Generator did not stop properly");
            Assert.Greater(stateChangeCount, previousCount, "パイプ削除後のOnChangeBlockStateが発火していません");
            AssertOnlyPowerGeneratorDetail();

            #region Internal

            void FeedSteamTick()
            {
                foreach (var pipeBlock in pipes) pipeBlock.GetComponent<FluidPipeComponent>().AddLiquid(new FluidStack(10000d, SteamFluidId), default);
                TickAndCheckNotice();
            }

            // 1tick進め、配る中身が動いたtickと通知が来たtickが一致することを確かめる
            // Advance one tick and check that notices come exactly on ticks whose delivered contents moved
            void TickAndCheckNotice()
            {
                var countBefore = stateChangeCount;
                GameUpdater.UpdateOneTick();
                var delivered = stateObservable.GetBlockStateDetails()[0].Value;
                var contentsMoved = !delivered.SequenceEqual(lastDeliveredDetail);
                lastDeliveredDetail = delivered;
                Assert.AreEqual(contentsMoved, countBefore < stateChangeCount, $"配る中身が動いたtickだけ通知されるべき(rpm={generator.GenerateRpm.AsPrimitive()})");
            }

            void AssertOnlyPowerGeneratorDetail()
            {
                var details = stateObservable.GetBlockStateDetails();
                Assert.AreEqual(1, details.Length, "回転数・トルクは歯車の複製で配るので、蒸気機関の状態は発電機の画面用だけ");
                Assert.AreEqual(PowerGeneratorStateDetail.StateDetailKey, details[0].Key);
            }

            #endregion
        }
    }
}
