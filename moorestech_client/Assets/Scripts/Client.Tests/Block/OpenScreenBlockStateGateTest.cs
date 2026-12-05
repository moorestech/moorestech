using System.Collections.Generic;
using System.Reflection;
using Client.Game.InGame.Block;
using Client.Game.InGame.Interact;
using Client.Game.InGame.UI.Inventory;
using Client.Game.InGame.UI.UIState.State.SubInventory;
using Client.Network.API;
using NUnit.Framework;
using Server.Event.EventReceive;
using Server.Util.MessagePack;
using UnityEngine;

namespace Client.Tests.Block
{
    // 画面用の状態の受け取りが「購読を送った時点」に始まり「解除を送った時点」に終わることを確かめる(ADR 0109)
    // Verifies acceptance of open-screen state starts when the subscription is sent and ends when the unsubscription is sent (ADR 0109)
    public class OpenScreenBlockStateGateTest
    {
        private static readonly Vector3Int Pos = new(4, 0, 4);
        private readonly List<GameObject> _created = new();
        private BlockGameObjectDataStore _store;
        private BlockGameObject _block;
        private BlockSubInventorySource _source;

        [SetUp]
        public void SetUp()
        {
            var storeObject = new GameObject("store");
            _created.Add(storeObject);
            _store = storeObject.AddComponent<BlockGameObjectDataStore>();
            var blockObject = new GameObject("machine block");
            _created.Add(blockObject);
            _block = blockObject.AddComponent<BlockGameObject>();

            // 表示物の登録は本番では設置イベント経由。テストは非公開の辞書へ直接足す
            // In production block objects are registered through placement events; the test adds straight to the private dictionary
            var field = typeof(BlockGameObjectDataStore).GetField("_blockObjectsDictionary", BindingFlags.Instance | BindingFlags.NonPublic);
            ((Dictionary<Vector3Int, BlockGameObject>)field.GetValue(_store)).Add(Pos, _block);
            _source = new BlockSubInventorySource(_store, Pos);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var created in _created) Object.DestroyImmediate(created);
            _created.Clear();
        }

        private void Apply(BlockStateMessageKind kind, string key, byte value)
        {
            var message = new BlockStateMessagePack(new Dictionary<string, byte[]> { [key] = new[] { value } }, Pos, kind);
            typeof(BlockGameObject).GetMethod("ApplyBlockState", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_block, new object[] { message });
        }

        private bool Holds(string key)
        {
            var held = (HeldBlockState)typeof(BlockGameObject).GetField("_heldBlockState", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_block);
            return held.State.CurrentStateDetail.ContainsKey(key);
        }

        [Test]
        public void 購読を送った直後に届いた現在値はインベントリの応答を待たずに保持される()
        {
            var gate = new OpenScreenBlockStateGate();

            // OnEnter: 購読を送る場所で Open。この時点でインベントリの応答(ApplyInventory)はまだ来ていない
            // OnEnter: Open where the subscription is sent; the inventory response (ApplyInventory) has not arrived yet
            gate.Open(_store, _source);
            Apply(BlockStateMessageKind.OpenScreen, "MachineItem", 7);

            Assert.IsTrue(Holds("MachineItem"), "the current value sent right after the subscription is kept");
        }

        [Test]
        public void 解除を送った後に届いた分は捨て保持していた分も消える()
        {
            var gate = new OpenScreenBlockStateGate();
            gate.Open(_store, _source);
            Apply(BlockStateMessageKind.OpenScreen, "MachineItem", 7);

            gate.Close();
            Assert.IsFalse(Holds("MachineItem"), "open-screen items are dropped on close");

            Apply(BlockStateMessageKind.OpenScreen, "MachineItem", 8);
            Assert.IsFalse(Holds("MachineItem"), "a late arrival after the close is discarded");
        }

        [Test]
        public void 素早く開いて閉じて開き直しても開き直した後の現在値が保持される()
        {
            var gate = new OpenScreenBlockStateGate();
            gate.Open(_store, _source);
            gate.Close();
            gate.Open(_store, _source);

            // 1回目の購読に対する現在値が、開き直した後に届く(開き直した時点より後にサーバーが送った値ではないが、解除より前の「今の値」なので古い値ではない)。続いて2回目の現在値が届いて上書きされる
            // The current value for the first subscription arrives after the reopen (sent before the reopen, yet it was current at send time, not a stale one); the second one then arrives and overwrites it
            Apply(BlockStateMessageKind.OpenScreen, "MachineItem", 7);
            Apply(BlockStateMessageKind.OpenScreen, "MachineItem", 8);

            Assert.IsTrue(Holds("MachineItem"));
            gate.Close();
            Assert.IsFalse(Holds("MachineItem"));
        }

        [Test]
        public void ブロックでない発生元を開くと前のブロックの受け取りをやめ警告も出さない()
        {
            var gate = new OpenScreenBlockStateGate();
            gate.Open(_store, _source);
            Apply(BlockStateMessageKind.OpenScreen, "MachineItem", 7);

            // 列車など、ブロックでない発生元。警告のログは出ない(出れば LogAssert が失敗させる)
            // A non-block source such as a train; no warning is logged (LogAssert would fail the test otherwise)
            gate.Open(_store, new NonBlockSubInventorySource());
            Assert.IsFalse(Holds("MachineItem"), "the previous block stops accepting and drops its items");
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();

            // 受け取り中でないブロック宛てを捨てた記録は、開発者向けの通常ログとして出る
            // Discarding items for a block not accepting them is logged as a normal developer log
            UnityEngine.TestTools.LogAssert.Expect(LogType.Log, new System.Text.RegularExpressions.Regex("画面用の状態 1 項目を捨てました"));
            Apply(BlockStateMessageKind.OpenScreen, "MachineItem", 8);
            Assert.IsFalse(Holds("MachineItem"), "nothing is accepted while a non-block source is open");
        }

        [Test]
        public void 表示物の無い座標のブロックを開くと警告を出し何も受け取り可にしない()
        {
            var gate = new OpenScreenBlockStateGate();

            UnityEngine.TestTools.LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("ブロックの表示物が無い"));
            gate.Open(_store, new BlockSubInventorySource(_store, new Vector3Int(99, 0, 99)));
            Apply(BlockStateMessageKind.OpenScreen, "MachineItem", 7);

            Assert.IsFalse(Holds("MachineItem"));
        }

        // ブロックでない発生元の代役(ゲートは型だけを見るので、中身は使われない)
        // A stand-in for a non-block source (the gate only looks at the type, so the members are never used)
        private sealed class NonBlockSubInventorySource : ISubInventorySource
        {
            public InventoryIdentifierMessagePack InventoryIdentifier => null;

            public SubInventoryModel CreateModel(InventoryResponse inventoryResponse)
            {
                return null;
            }

            public bool TryGetReachTarget(out IInteractable reachTarget)
            {
                reachTarget = null;
                return false;
            }
        }
    }
}
