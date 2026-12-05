using Client.Tests.Ui.State.BlockInventory.PanelModel;
using Core.Master.Validator.Block.Screen;
using System;
using System.Collections.Generic;
using Client.Ui.State.BlockInventory.Logic.Common;
using Client.Ui.State.Items;
using Client.Ui.State.Train.Platform;
using Core.Master;
using Game.Block.Blocks.TrainRail;
using Mooresmaster.Model.BlocksModule;
using Client.Ui.State.BlockInventory.Common;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using static Mooresmaster.Model.BlocksModule.BlockMasterElement;

namespace Client.Tests.Ui.State.Train.Platform
{
    public class TrainPlatformDetailReaderTest
    {
        private static readonly IReadOnlyList<SlotItem> Slots = new[] { new SlotItem(new ItemId(3), 12) };
        private static readonly IReadOnlyList<BlockFluidSlotState> NoFluids = new List<BlockFluidSlotState>();
        private static readonly TrainPlatformTransferStateDetail Unload = new(TrainPlatformTransferComponent.TransferMode.UnloadToPlatform);

        [SetUp]
        public void SetUp()
        {
            // TestBlockParams がマスタのブロックを引くので、先にマスタを読む
            // TestBlockParams looks up master blocks, so load the master first
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        // 在る欄の値を取り出す（在らなければ失敗）
        // Takes the value of a present entry (fails when not present)
        private static T Present<T>(SectionContent<T> entry)
        {
            Assert.IsTrue(entry.TryGetPresent(out var value), "在る欄である");
            return value;
        }

        [Test]
        public void 駅は名前と枠とモードを持つ()
        {
            var body = TrainPlatformDetailReader.Read(TestBlockParams.Find(BlockTypeConst.TrainStation), new TrainStationNameStateDetail("北駅"), Unload, Slots, NoFluids);
            Assert.AreEqual("北駅", Present(body.StationName));
            Assert.AreSame(Slots, Present(body.ItemSlots));
            Assert.AreEqual(TrainPlatformTransferMode.UnloadToPlatform, Present(body.Mode));
        }

        [Test]
        public void 品物PFは名前を持たず枠とモードを持つ()
        {
            var body = TrainPlatformDetailReader.Read(TestBlockParams.Find(BlockTypeConst.TrainItemPlatform), null, Unload, Slots, NoFluids);
            Assert.IsFalse(body.StationName.IsPresent);
            Assert.AreSame(Slots, Present(body.ItemSlots));
        }

        [Test]
        public void 液体PFは枠を持たず液体とモードを持つ()
        {
            var fluids = new[] { BlockFluidSlotState.Empty(1000) };
            var body = TrainPlatformDetailReader.Read(TestBlockParams.Find(BlockTypeConst.TrainFluidPlatform), null, Unload, Slots, fluids);
            Assert.IsFalse(body.ItemSlots.IsPresent);
            Assert.AreSame(fluids, body.Fluids);
            Assert.AreEqual(TrainPlatformTransferMode.UnloadToPlatform, Present(body.Mode));
        }

        [Test]
        public void 移送の状態が届く前は枠もモードも出さず駅名は空()
        {
            // Web ホストは状態が無ければ詳細ごと出さない。駅名の StateDetail が無ければ空名
            // The Web host omits the detail without a state; a missing name StateDetail gives an empty name
            var body = TrainPlatformDetailReader.Read(TestBlockParams.Find(BlockTypeConst.TrainStation), null, null, Slots, NoFluids);
            Assert.AreEqual(string.Empty, Present(body.StationName));
            Assert.IsFalse(body.ItemSlots.IsPresent);
            Assert.IsFalse(body.Mode.IsPresent);
        }
        [Test]
        public void チェストの列車画面では機能不足を表示し液体があれば液体欄を使う()
        {
            var chest = BlockInventoryTestPanels.WithScreen(TestBlockParams.Find(BlockTypeConst.Chest), BlockScreenIds.TrainPlatform);
            var body = TrainPlatformDetailReader.Read(chest, null, null, Slots, NoFluids);
            Assert.AreEqual($"{chest.Name} / {chest.BlockScreen}", body.Unavailable.Params[0].Value);

            var fluids = new[] { BlockFluidSlotState.Empty(1000) };
            Assert.IsNull(TrainPlatformDetailReader.Read(chest, null, null, Slots, fluids).Unavailable);
        }

        [Test]
        public void 配管の列車画面は初回受信を待ち届いた液体欄を表示する()
        {
            var pipe = BlockInventoryTestPanels.WithScreen(TestBlockParams.Find(BlockTypeConst.FluidPipe), BlockScreenIds.TrainPlatform);
            var waiting = TrainPlatformDetailReader.Read(pipe, null, null, Slots, NoFluids);
            Assert.IsNull(waiting.Unavailable);
            Assert.IsEmpty(waiting.Fluids);

            var fluids = new[] { BlockFluidSlotState.Empty(1000) };
            var received = TrainPlatformDetailReader.Read(pipe, null, null, Slots, fluids);
            Assert.IsNull(received.Unavailable);
            Assert.AreSame(fluids, received.Fluids);
        }

        [TestCase(BlockTypeConst.TrainItemPlatform)]
        [TestCase(BlockTypeConst.TrainFluidPlatform)]
        public void 正規ホームの初回受信待ちには機能不足を表示しない(string blockType)
        {
            var body = TrainPlatformDetailReader.Read(TestBlockParams.Find(blockType), null, null, Slots, NoFluids);
            Assert.IsNull(body.Unavailable);
        }
    }

    /// <summary>
    /// テスト用 mod のブロックマスタから種類ごとの最初の BlockParam を引く
    /// Looks up the first BlockParam of each type from the test mod's block master
    /// </summary>
    internal static class TestBlockParams
    {
        public static BlockMasterElement Find(string blockType)
        {
            return Array.Find(MasterHolder.BlockMaster.Blocks.Data, b => b.BlockType == blockType);
        }
    }
}
