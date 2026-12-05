# ロケットの打ち上げ成果を上昇し終えたときに出す Implementation Plan

> **For the controller session (実装を担うsubagentはこのブロックを無視してよい):** このplanの実行は moores-subagent-driven-development スキルが担う。実行モード（規模ゲート未満の単一subagent実装モード／閾値超のタスクごと派遣）は同スキルの規模ゲートに従って決める。ステップはチェックボックス（`- [ ]`）記法で書く。

**Goal:** ロケット発射台の打ち上げ成果（計算データなど）と軌道到着の通知を、上昇演出の開始時ではなく上昇し終えたときに出す。

**Architecture:** 打ち上げ直前（`ReadyToLaunchStage`）は出力口に入りきるかの確認だけにし、`LaunchingStage` に1便ぶんの積荷（payload だけ）を持たせて、残り時間を数え終えた tick で `RocketLaunchPadOutputSlots.TryCompleteArrival` を呼ぶ。撤去返却・セーブ・ロード復元は「段階が持つ積荷の形」（なし／積荷と資材／積荷だけ）の3値で分岐する。旧版（版14）の打ち上げ中セーブは成果を出し終えているので、移行 V14→V15 で待機段階へ直す。

**Tech Stack:** Unity / C# / NUnit / Newtonsoft.Json / UniRx（既存の段階機械 `RocketLaunchPadStage` 群）

## Requirements

1. 打ち上げ成果（出力口へのアイテム）と `IOrbitalArrivalService.Arrive`（軌道到着の通知。ケーブルプール加算を含む）は、`LaunchingStage` の残り時間を数え終えた tick で起きる。打ち上げを始めた tick・上昇中には起きない。受け入れ: 打ち上げ開始直後の出力口は空、`launchSeconds` 経過後に成果が入る（テスト）。
2. 上昇し終えた後に別の飛行時間は足さない。到着までの時間は `launchSeconds` のまま。
3. 打ち上げ直前（`ReadyToLaunchStage`）に、成果が出力口に入りきるか（ケーブルプールの残量を含む）を今までどおり確かめ、入りきらなければ `OutputFull` で待つ。ケーブルプール不足の警告ログ（「ケーブルプールの容量不足」）は今までどおり1回出す。
4. 上昇し終えた時点で入りきらなければ（途中でケーブルプールや出力口が変わった場合）、`LaunchingStage` のまま待ち理由 `OutputFull` を出して待ち、出力口の変化で再評価して入りきったら到着させて `Idle` へ戻る。受け入れ: テスト。
5. 打ち上げ中の段階は積荷（payload）だけを持つ。筐体素材・燃料・コンピュータは打ち上げ時に消費済みで持たない。
6. 打ち上げ中に発射台を撤去すると、積荷（payload）だけが返る。成果は返らない（まだ出ていない）。受け入れ: 撤去テスト。
7. 初打ち上げの記録（`RocketLaunchHistory.RecordLaunch`）は打ち上げを始めた tick のまま。
8. セーブは打ち上げ中も `cargoPayload` に積荷を保存し、`cargoMaterials` は空。ロードで打ち上げ中の積荷を復元し、残り時間から上昇を続けて到着する。積荷が今の積荷表に合わない打ち上げ中セーブは、既存と同じく積荷をスロットへ戻して待機にする。
9. `WorldSaveAllInfo.CurrentVersion` を 14→15 にし、`SaveMigrationStepV14ToV15` で版14の打ち上げ中（`phase`=5）の発射台 state を `phase`=0・`remainingSeconds`=0 に直す。打ち上げ中以外の state には触れない（このステップは版14のセーブにだけ走る）。受け入れ: 移行テスト。
10. クライアントのコードは変えない（`Launching` の段階値5のまま）。`loaded`（今の便の積荷）は打ち上げ中も上昇中の便の積荷を送る（ユーザー裁定 2026-12-05、`.decisions/2026-12-05-打ち上げ中も発射台画面へ今の便の積荷を送る.md`）。
11. 上昇し終えた後の到着待ちは `LaunchingStage` の残り0で表し、進捗100%・毎tick通知なし（ユーザー裁定 2026-12-05、`.decisions/2026-12-05-ロケットの上昇後の到着待ちは残り0の打ち上げ中で表す.md`）。

やらないこと:
- 宇宙エレベーター拠点の挙動変更
- クライアント側の演出・UI 変更
- 上昇演出の秒数（`launchSeconds`）のマスタ変更

## Global Constraints

- 1ファイル200行以下・1ディレクトリ10コードファイルまで（AGENTS.md）
- コメントは日本語1行→英語1行の2行セット（AGENTS.md）
- `#region Internal` はメソッド内ローカル関数専用
- fail-closed の待機・拒否は理由をログか UI へ出し、意図した無音には `silent-ok: <理由> / <誰がどこで気づくか>` を書く
- try-catch・partial・`Func<>`・デフォルト引数は使わない
- セーブ形式の変更は版上げ＋移行ステップ＋移行テストを同じ PR に同梱（AGENTS.md・moorestech-save-migration スキル）
- `.cs` を変えたら `uloop compile --project-path ./moorestech_client` を必ず通す
- テストは `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "<正規表現>"` で絞って回す
- 作業場所: `/Users/sakastudio/hermes-agent/data/worktrees/moorestech/rocket-arrival-after-ascent`（branch `fix/rocket-arrival-after-ascent`）。Unity Editor はこの worktree で起動済み（Mac mini の Editor は1本まで）

## 設計検査記録

- 配置検査（spec-architecture-review Phase 1〜2.5）: 実施済み / 違反0件・修正0件（備考の silent-ok 欠落2行と古くなるコメント1か所は反映） / 前例は宇宙エレベーターの昇降機と V11ToV12 の移行部品。死活表で変わるのは打ち上げ中の撤去返却だけ（ADR の agent前提）
- Phase 2.6（型閉包・重複・ADR矛盾）: 実施済み / 強1・弱3・第3バケツ1 / 見える差の無い内部の形なので判断記録に agent前提で記録。重複式は `OfSave` に1本化、移行の積荷数条件は削除

---

## File Structure

| ファイル | 変更 | 責務 |
|---|---|---|
| `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Stage/LaunchingStage.cs` | Modify | 積荷を持ち、上昇し終えた tick で到着させる |
| `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Stage/ReadyToLaunchStage.cs` | Modify | 入りきる確認だけして LaunchingStage へ積荷を渡す |
| `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/RocketLaunchPadOutputSlots.cs` | Modify | 確認だけの口 `TryConfirmArrivalFits` を足し、ケーブル警告を共有 |
| `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/RocketLaunchPadProcessorComponent.cs` | Modify | 撤去返却に打ち上げ中の積荷を足す |
| `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Save/RocketLaunchPadCargoShape.cs` | Create | 段階が持つ積荷の形（3値）と段階→形の対応 |
| `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Save/RocketLaunchPadSaveConverter.cs` | Modify | `HoldsCargo` を廃し、Capture で打ち上げ中の積荷を保存 |
| `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Save/RocketLaunchPadStageRestorer.cs` | Modify | 打ち上げ中を積荷つきで復元 |
| `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Save/RocketLaunchPadRetainedItemValidator.cs` | Modify | 形に応じて資材の有無を検証 |
| `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Save/RocketLaunchPadCargoRecovery.cs` | Modify | `HoldsCargo` を形の判定へ置換 |
| `moorestech_server/Assets/Scripts/Game.SaveLoad/Migration/Steps/V14ToV15/SaveMigrationStepV14ToV15.cs` | Create | 版14→15 の移行ステップ |
| `moorestech_server/Assets/Scripts/Game.SaveLoad/Migration/Steps/V14ToV15/RocketLaunchingPhaseNormalizer.cs` | Create | 版14の打ち上げ中 state を待機へ直す部品 |
| `moorestech_server/Assets/Scripts/Game.SaveLoad/Json/WorldVersions/WorldSaveAllInfo.cs` | Modify | `CurrentVersion = 15` |
| `moorestech_server/Assets/Scripts/Server.Boot/Composition/SaveAndEventServiceRegistration.cs` | Modify | 移行連鎖に V14ToV15 を登録 |
| テスト群（各タスクの Test 欄） | Modify/Create | |

配置と前例:
- 積荷を持つ段階の型: 前例 `Stage/RocketLaunchPadStage.cs` の `LoadedRocketStage`（積荷と資材）。打ち上げ中は資材を持たないので `LoadedRocketStage` を継承せず `IItemStack Payload` を自分で持つ（`LoadedRocketStage` を継承すると撤去返却が資材込みになり要件6に反し、クライアントの `loaded` 表示も変わり要件10に反するため）。
- 上昇し終えたら到着: 前例 `Game.Block/Blocks/SpaceElevator/SpaceElevatorClimberComponent.cs:92-110`（昇り切った時点で `TryCompleteArrival`、入らなければ頂上で待つ）。
- 移行部品: 前例 `Game.SaveLoad/Migration/Steps/V11ToV12/CleanRoomAirFilterWearConverter.cs`（`MigrationSaveJson.TryCollectBlockStates` で block state を走査し SaveKey 文字列で拾う）。

---

### Task 1: 打ち上げ成果を上昇し終えたときに出す（段階・出力口・撤去返却）

> Task 1 と Task 2 は1つの変更として実装する（Task 1 だけでは打ち上げ中のセーブ・ロードが壊れ、Capture が積荷を書かないため）。Task 1 の終わりはコンパイルとコミットまでで、テストの全 PASS は Task 2 Step 8 でまとめて確かめる。

**Files:**
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/RocketLaunchPadOutputSlots.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Stage/LaunchingStage.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Stage/ReadyToLaunchStage.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/RocketLaunchPadProcessorComponent.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Stage/RocketLaunchPadStage.cs`（`LoadedRocketStage` 上のコメント「積荷は積載段階だけ…」を「積荷と資材は打ち上げ前の段階だけ、上昇中の積荷は `LaunchingStage` が持つ。残り時間は進行段階だけ」に直す。コードは変えない）
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Save/RocketLaunchPadStageRestorer.cs`（コンストラクタ呼び出しのコンパイルを通す最小変更のみ。積荷つき復元は Task 2）
- Test: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/RocketLaunchPad/RocketLaunchPadStageTest.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/RocketLaunchPad/RocketLaunchPadLaunchFlowTest.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Rocket/RocketLaunchPadRemoveRefundTest.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/RocketLaunchPad/Regression/RocketLaunchPadArrivalCommitTest.cs`
- Test（影響確認・必要なら修正）: `Tests/CombinedTest/Game/RocketLaunchPad/` 配下全件、`Tests/CombinedTest/Game/OrbitalCargo/OrbitalCargoPadSelectionTest.cs`、`Tests/CombinedTest/Game/Tier9/Tier9ComputeLoopTestHelper.cs` を使う Tier9 テスト、`Tests/CombinedTest/Server/PacketTest/Rocket/` 配下全件

**Interfaces:**
- Produces:
  - `public sealed class LaunchingStage : RocketLaunchPadStage, IProgressingStage` に `public readonly IItemStack Payload;`、コンストラクタ `public LaunchingStage(IItemStack payload, uint remainingTicks)`（`payload.Count == 0` なら `ArgumentException`、`remainingTicks == 0` なら `ArgumentOutOfRangeException`）
  - `RocketLaunchPadOutputSlots.TryConfirmArrivalFits(ItemId itemId, int count, out RocketLaunchPadWaitReason denyReason) : bool`（書き込まず、ケーブルプールと出力口の両方に入りきるかを確かめる。ケーブル不足は警告を1回だけ出す）
- Consumes: 既存 `RocketLaunchPadOutputSlots.TryCompleteArrival(ItemId, int, out RocketLaunchPadWaitReason)`、`RocketLaunchPadStageExecution`

- [ ] **Step 1: `RocketLaunchPadOutputSlots` に確認だけの口を足し、ケーブル確認を共有する**

`CanAcceptArrival` の直後に `TryConfirmArrivalFits` を足し、`TryCompleteArrival` 冒頭のケーブル確認を private `CableFits` に置き換える:

```csharp
        public bool TryConfirmArrivalFits(ItemId itemId, int count, out RocketLaunchPadWaitReason denyReason)
        {
            // 打ち上げ直前の確認。書き込まず、到着時と同じ規則で入りきるかだけを見る
            // Pre-launch check: write nothing and test the fit with the same rules as arrival
            var fits = CableFits(itemId, count) && TrySimulate(_arrivalService.PreviewArrivalOutputs(itemId, count), out _);
            denyReason = fits ? RocketLaunchPadWaitReason.None : RocketLaunchPadWaitReason.OutputFull;
            return fits;
        }

        public bool TryCompleteArrival(ItemId itemId, int count, out RocketLaunchPadWaitReason denyReason)
        {
            // プール不足は積荷を保持して待つ
            // Keep cargo and wait when the cable pool cannot accept the entire arrival
            if (!CableFits(itemId, count))
            {
                denyReason = RocketLaunchPadWaitReason.OutputFull;
                return false;
            }

            // 到着受理後に模擬配置を確定
            // Determine placement before notification and commit that placement after acceptance
            if (!TrySimulate(_arrivalService.PreviewArrivalOutputs(itemId, count), out var simulated))
            {
                denyReason = RocketLaunchPadWaitReason.OutputFull;
                return false; // silent-ok: 出口待ちは通常の待機 / 呼出側がUIの待ち理由へ反映する
            }
            _arrivalService.Arrive(itemId, count);
            for (var i = 0; i < _layout.OutputSlots.Count; i++)
            {
                var current = _slots.GetItem(_layout.OutputSlots[i]);
                // silent-ok: 不変スロットの通知を抑える / 同じ在庫値は既にUIへ通知済み
                if (simulated[i].Id == current.Id && simulated[i].Count == current.Count) continue;
                _slots.SetItem(_layout.OutputSlots[i], simulated[i]);
            }
            denyReason = RocketLaunchPadWaitReason.None;
            return true;
        }

        private bool CableFits(ItemId itemId, int count)
        {
            // ケーブルプールの容量不足は待機の始まりで1回だけ警告する
            // Warn once at the start of a wait caused by cable pool capacity
            if (_cablePool.CanAcceptArrival(itemId, count))
            {
                _waitingForCableCapacity = false;
                return true;
            }
            if (!_waitingForCableCapacity) Debug.LogWarning($"ケーブルプールの容量不足で到着を待機します amount:{_cablePool.Amount} count:{count}");
            _waitingForCableCapacity = true;
            return false;
        }
```

- [ ] **Step 2: `LaunchingStage` に積荷を持たせ、上昇し終えた tick で到着させる**

ファイル全体を次にする:

```csharp
using System;
using Core.Item.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.State;
using UnityEngine;

namespace Game.Block.Blocks.RocketLaunchPad.Stage
{
    // 上昇中の1便。資材は打ち上げで使い切り、積荷だけを軌道到着まで持つ
    // A rocket in ascent; materials were consumed at launch and only the payload is held until orbital arrival
    public sealed class LaunchingStage : RocketLaunchPadStage, IProgressingStage
    {
        public override RocketLaunchPadPhase Phase => RocketLaunchPadPhase.Launching;
        public uint RemainingTicks { get; }
        public readonly IItemStack Payload;

        public LaunchingStage(IItemStack payload, uint remainingTicks)
        {
            // 積荷の無い上昇と残り0の進行段階は作れない
            // Ascent without payload and a progressing stage with zero remaining are invalid
            if (payload.Count == 0) throw new ArgumentException("積荷の無いロケットで打ち上げ中の段階を作ろうとしました", nameof(payload));
            if (remainingTicks == 0) throw new ArgumentOutOfRangeException(nameof(remainingTicks), "進行段階は残りtickが1以上です");
            Payload = payload;
            RemainingTicks = remainingTicks;
        }

        internal override void Advance(RocketLaunchPadStageExecution execution, float tickPower, bool reevaluateWait)
        {
            // 上昇が続く間は残り時間だけ減らす
            // While ascending, only count down the remaining time
            if (1 < RemainingTicks)
            {
                execution.SetStage(new LaunchingStage(Payload, RemainingTicks - 1));
                return;
            }

            // 上昇し終えたら軌道到着。入りきらなければ出力口が変わるまでここで待つ
            // On finishing the ascent arrive in orbit; if outputs do not fit, wait here until the output slots change
            if (!reevaluateWait) return; // silent-ok: 出力口の空きが変わるまで再検査不要 / UIは出力満杯を表示する
            if (!execution.OutputSlots.TryCompleteArrival(Payload.Id, Payload.Count, out var denyReason))
            {
                execution.SetWaitReason(denyReason);
                return; // silent-ok: 出力口の空き待ちは通常の待機 / UIの待ち理由でプレイヤーに伝える
            }
            execution.SetWaitReason(RocketLaunchPadWaitReason.None);
            execution.SetStage(IdleStage.Instance);
        }

        // 不適合な合図は呼出側が理由付きで通知する
        // The caller reports incompatible commands with their reasons
        internal override RocketLaunchPadCommandResult RequestBuild(RocketLaunchPadStageExecution execution) => RocketLaunchPadCommandResult.NotAwaitingBuildCommand;
        internal override RocketLaunchPadCommandResult RequestLaunch(RocketLaunchPadStageExecution execution) => RocketLaunchPadCommandResult.NotAwaitingLaunchCommand;
        internal override void OnFirstLaunch(RocketLaunchPadStageExecution execution) { } // silent-ok: この段階の初発射反応は不要 / UIは段階を維持し、建造待ちは次tickで再評価する
        internal override float GetRequestPower(RocketLaunchPadStageExecution execution) => 0f;
        internal override float CalculateProgress(RocketLaunchPadStageExecution execution) => Mathf.Clamp01(1f - RemainingTicks / (float)execution.LaunchTotalTicks);
    }
}
```

- [ ] **Step 3: `ReadyToLaunchStage.Advance` を確認だけにする**

`Advance` 本体を次にする（他のメンバーは変えない）:

```csharp
        internal override void Advance(RocketLaunchPadStageExecution execution, float tickPower, bool reevaluateWait)
        {
            // silent-ok: 出力口の空きが変わるまで再検査不要 / UIは出力満杯を表示する
            if (!reevaluateWait) return;
            var payload = Cargo.Payload;

            // 打ち上げ直前に成果が入りきるかだけ確かめる。到着は上昇し終えたときに行う
            // Only confirm the outputs fit right before launch; arrival happens when the ascent ends
            if (!execution.OutputSlots.TryConfirmArrivalFits(payload.Id, payload.Count, out var denyReason))
            {
                execution.SetWaitReason(denyReason);
                return; // silent-ok: 出力口の空き待ちは通常の待機 / UIの待ち理由でプレイヤーに伝える
            }
            execution.SetWaitReason(RocketLaunchPadWaitReason.None);
            execution.SetStage(new LaunchingStage(payload, execution.LaunchTotalTicks));
            execution.LaunchHistory.RecordLaunch();
        }
```

- [ ] **Step 4: 撤去返却に打ち上げ中の積荷を足す**

`RocketLaunchPadProcessorComponent.GetRefundItems` を次にする:

```csharp
        public IReadOnlyList<IItemStack> GetRefundItems()
        {
            // 打ち上げ前は積荷と資材、上昇中は軌道に届いていない積荷だけを返す。出力口の成果は開けるスロットとして撤去処理が返す
            // Before launch refund payload and materials, during ascent only the not-yet-arrived payload; output slot contents are refunded by removal as openable slots
            return _sequence.Stage switch
            {
                LoadedRocketStage loaded => loaded.Cargo.AllItems().ToList(),
                LaunchingStage launching => new List<IItemStack> { launching.Payload },
                _ => new List<IItemStack>(),
            };
        }
```

- [ ] **Step 5: 復元のコンストラクタ呼び出しを暫定でコンパイルさせる**

`RocketLaunchPadStageRestorer.cs` の `RocketLaunchPadPhase.Launching => new LaunchingStage(RestoreRemainingTicks()),` の行を消し、積荷を持たない段階の switch から `Launching` を外す。`RocketLaunchPadSaveConverter.HoldsCargo` はこのタスクでは触らない（Task 2 で形の判定へ置き換える）。この間、版15の打ち上げ中セーブは「積荷を持たない段階として未対応」で例外になるが、Task 2 で直す（Task 1 単独で出荷しない）。

- [ ] **Step 6: 既存テストを新しい挙動へ合わせる**

`RocketLaunchPadStageTest.cs`:
- `new LaunchingStage(0)` → `new LaunchingStage(ServerContext.ItemStackFactory.Create(ForUnitTestItemId.SatellitePayloadId, 1), 0)`
- `new LaunchingStage(20)` → `new LaunchingStage(ServerContext.ItemStackFactory.Create(ForUnitTestItemId.SatellitePayloadId, 1), 20)`、`new LaunchingStage(1)` も同様
- 次のテストを足す:

```csharp
        [Test]
        public void 積荷の無い打ち上げ中段階は作れない()
        {
            Assert.Throws<ArgumentException>(() => new LaunchingStage(ServerContext.ItemStackFactory.CreatEmpty(), 1));
        }
```

`RocketLaunchPadLaunchFlowTest.初打ち上げ前は建造と発射の合図を待つ` の末尾（`RunUntilPhase(..., Launching, 2)` 以降）を次にする:

```csharp
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Launching, 2));
            Assert.IsTrue(ServerContext.GetService<RocketLaunchHistory>().HasLaunchedOnce);

            // 打ち上げ中はまだ成果を出さない
            // No outputs while the rocket is still ascending
            var outputStart = RocketLaunchPadTestUtil.GetLayout(pad).OutputSlotStart;
            CollectionAssert.AreEqual(new[] { 0, 0 }, inventory.InventoryItems.Skip(outputStart).Select(item => item.Count));

            // 上昇し終えると待機へ戻り、成果が出力口に入る
            // After the ascent ends the pad returns to idle and the outputs appear
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Idle, 2000));
            CollectionAssert.AreEqual(new[] { 100, 50 }, inventory.InventoryItems.Skip(outputStart).Select(item => item.Count));
```

（`RunUntilPhase` の上限はテスト用マスタの `launchSeconds` を tick に換算した値より大きくする。値は `RocketLaunchPadTestUtil` と ForUnitTest マスタの発射台 `launchSeconds` を読んで決め、足りなければ上げる。）

到着時点を固定するテストは、`RocketLaunchPadLaunchFlowTest.cs` が200行を超えるので新しいファイル `moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/RocketLaunchPad/RocketLaunchPadArrivalTimingTest.cs`（namespace・`[SetUp]` のサーバー生成・using は `RocketLaunchPadLaunchFlowTest.cs` と同じ形）に置く:

```csharp
        [Test]
        public void 成果と軌道到着は上昇し終えたtickで出る()
        {
            ServerContext.GetService<RocketLaunchHistory>().RecordLaunch();
            var pad = RocketLaunchPadTestUtil.PlacePoweredPad(Vector3Int.zero, 100);
            RocketLaunchPadTestUtil.SelectCargoAndFillOneLaunch(pad, ForUnitTestItemId.SatellitePayloadId, 1);
            var processor = pad.GetComponent<RocketLaunchPadProcessorComponent>();
            var inventory = pad.GetComponent<IOpenableBlockInventoryComponent>();
            var outputStart = RocketLaunchPadTestUtil.GetLayout(pad).OutputSlotStart;
            var arrivals = 0;
            using var sub = ServerContext.GetService<IOrbitalArrivalService>().OnOrbitalArrival.Subscribe(_ => arrivals++);
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Launching, 2000));

            // 上昇中の各tickでは到着もしないし成果も出ない
            // No arrival and no outputs on any tick of the ascent
            while (RocketLaunchPadTestUtil.ReadState(processor).Phase == RocketLaunchPadPhase.Launching)
            {
                Assert.AreEqual(0, arrivals);
                Assert.IsTrue(inventory.InventoryItems.Skip(outputStart).All(item => item.Count == 0));
                GameUpdater.UpdateOneTick();
            }
            Assert.AreEqual(RocketLaunchPadPhase.Idle, RocketLaunchPadTestUtil.ReadState(processor).Phase);
            Assert.AreEqual(1, arrivals);
            Assert.IsTrue(inventory.InventoryItems.Skip(outputStart).Any(item => 0 < item.Count));
        }
```

（`IOrbitalArrivalService`・UniRx の `using` は既存の `RocketLaunchPadArrivalCommitTest.cs` に合わせて足す。）

`RocketLaunchPadRemoveRefundTest.出力口の成果も撤去で戻る` を、打ち上げ中の撤去で積荷だけ返るテストに書き換え、到着後の撤去で成果が返るテストを別に足す:

```csharp
        [Test]
        public void 打ち上げ中の撤去は積荷だけを返す()
        {
            var (packet, services) = CreateServer();
            ServerContext.GetService<RocketLaunchHistory>().RecordLaunch();
            var pad = RocketLaunchPadTestUtil.PlacePoweredPad(Vector3Int.zero, 100);
            RocketLaunchPadTestUtil.SelectCargoAndFillOneLaunch(pad, ForUnitTestItemId.SatellitePayloadId, 1);
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Launching, 40));

            // 消費済みの資材と未到着の成果は返さず、軌道に届いていない積荷だけ返す
            // Refund only the payload that has not reached orbit, not consumed materials nor outputs
            var inventory = GetInventory(services);
            ClearInventory(inventory);
            packet.GetPacketResponse(CreateRemovePayload(Vector3Int.zero), Tests.Util.PlayerIdentity.BoundPacketContext.Bind(PlayerId));
            Assert.IsFalse(ServerContext.WorldBlockDatastore.Exists(Vector3Int.zero));
            Assert.AreEqual(1, GetItemCount(inventory, ForUnitTestItemId.SatellitePayloadId));
            Assert.AreEqual(0, GetItemCount(inventory, ForUnitTestItemId.ComputeDataId));
            Assert.AreEqual(0, GetItemCount(inventory, ForUnitTestItemId.RocketCaseId));
            Assert.AreEqual(0, GetItemCount(inventory, ForUnitTestItemId.RocketFuelId));
            Assert.AreEqual(0, GetItemCount(inventory, ForUnitTestItemId.RocketComputerId));
        }

        [Test]
        public void 到着後の出力口の成果は撤去で戻る()
        {
            var (packet, services) = CreateServer();
            ServerContext.GetService<RocketLaunchHistory>().RecordLaunch();
            var pad = RocketLaunchPadTestUtil.PlacePoweredPad(Vector3Int.zero, 100);
            RocketLaunchPadTestUtil.SelectCargoAndFillOneLaunch(pad, ForUnitTestItemId.SatellitePayloadId, 1);
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Launching, 40));
            Assert.IsTrue(RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Idle, 2000));

            // 到着済みなら成果だけが開けるスロットとして返る
            // After arrival only the outputs come back as openable slots
            var inventory = GetInventory(services);
            ClearInventory(inventory);
            packet.GetPacketResponse(CreateRemovePayload(Vector3Int.zero), Tests.Util.PlayerIdentity.BoundPacketContext.Bind(PlayerId));
            Assert.IsFalse(ServerContext.WorldBlockDatastore.Exists(Vector3Int.zero));
            Assert.AreEqual(150, GetItemCount(inventory, ForUnitTestItemId.ComputeDataId));
            Assert.AreEqual(0, GetItemCount(inventory, ForUnitTestItemId.SatellitePayloadId));
        }
```

（`Idle` へ戻った後に次の便が自動建造へ進んで資材を取り込まないよう、`SelectCargoAndFillOneLaunch` は1便ぶんだけ入れる既存ヘルパーのままでよい。成果の個数150は既存テストの値。実測で異なればテスト用マスタの値に合わせる。）

`RocketLaunchPadArrivalCommitTest.PoolRejectionPreservesCargoSaveRefundAndRetry`:
- 容量不足の拒否は `ReadyToLaunch` で起きる点・警告ログ・保存と返却が変わらない点はそのまま通るはず。
- 容量解放後の部分を次の期待へ変える: `Launching` へ移った時点で `processor.GetRefundItems()` は積荷1件（`TestElevatorCable` 50）、`RocketLaunchPadSaveTestUtil.Capture(pad).CargoPayload.Count` は 50、`arrivalCount` は 0、`pool.Amount` は `int.MaxValue - 100` のまま。到着の購読内の期待は `Phase == Launching` と `GetRefundItems().Count == 1`、`HasLaunchedOnce == true` に変える。`RocketLaunchPadTestUtil.RunUntilPhase(pad, RocketLaunchPadPhase.Idle, 2000)` の後に `arrivalCount == 1`、`pool.Amount == int.MaxValue - 50`。
- `RemovalReturnsOnlyCargoNotYetAccepted(false)` は `processor.Update()` 後に `Launching` へ移るので、撤去で返るのは積荷のケーブル 50 だけ（資材は 0）。期待を `Count(TestElevatorCable) == 50`、資材 0 に変える。`reject == true` の期待は変えない。
- 上昇し終えた時点で入りきらず待つテスト（要件4）は、`RocketLaunchPadArrivalCommitTest.cs` が200行を超えるので新しいファイル `moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/RocketLaunchPad/Regression/RocketLaunchPadArrivalWaitAfterAscentTest.cs`（`Prepare` 等のセットアップは `RocketLaunchPadArrivalCommitTest.cs` から写す）に置く: `Launching` に入った直後に `pool.Restore(new SpaceElevatorCablePoolSaveData { CableCount = int.MaxValue })` で容量を塞ぎ、`LogAssert.Expect(LogType.Warning, new Regex("ケーブルプールの容量不足"))` を置いて上昇時間ぶん進め、`Phase == Launching`・`WaitReason == OutputFull`・到着0件・返却が積荷1件を確かめる。続けて容量を戻し（既存テストの拠点接続の手順でプールを減らす）、出力口の再評価を起こすため `processor` の在庫変化（既存テストが使う `InventoryInvalidatedDuringArrivalSurvivesUntilNextAdvance` の手順）か拠点接続の後に数 tick 進め、`Phase == Idle`・到着1件を確かめる。再評価はケーブルプールの残量変化（`RocketLaunchPadProcessorComponent.cs:67` の `cablePool.OnAmountChanged` → `InvalidateWait`）で起きるので、拠点接続でプールが減れば数 tick で `Idle` になるはず。ならなければ「待機が解けない」バグとして報告する。
- `InventoryInvalidatedDuringArrivalSurvivesUntilNextAdvance` は、2回の `Update()` では到着まで届かず検査が空になる。到着の購読が発火するよう、打ち上げ中に入った後 `RunUntilPhase(pad, Idle, 2000)` 相当まで進めてから元の期待（到着中の在庫変化が次の Advance まで残る）を確かめる形に書き換える。

次の既存テストは打ち上げ開始の時点で成果・到着・返却を読んでいるので、上昇し終えた後（`RunUntilPhase(pad, RocketLaunchPadPhase.Idle, 2000)` の後）に読む形へ直す（反証検査でコードを追って特定。実行での確認は未）:
- `Tests/CombinedTest/Game/RocketLaunchPad/RocketLaunchPadPowerAndCargoTest.cs:94-95`（打ち上げ中の `GetRefundItems()` は積荷1件になる。`IsEmpty` の期待は到着後へ移し、打ち上げ中は積荷1件を期待する）
- `Tests/CombinedTest/Game/RocketLaunchPad/RocketLaunchPadOutputFullTest.cs:104-105`（`arrivals.Single()` は到着後に読む）
- `Tests/CombinedTest/Game/OrbitalCargo/OrbitalCargoPadSelectionTest.cs:125-126`（同上）
- `Tests/CombinedTest/Game/RocketLaunchPad/Regression/RocketLaunchPadDuplicateOutputTest.cs:147-150` と `:174-178`（出力の個数は到着後に読む）
- `Tests/CombinedTest/Game/Tier9/Tier9ComputeLoopTestHelper.cs:49-66` の `LaunchFirst` / `LaunchNext` を `Launching` で戻らず `Idle` に戻るまで進める形にする（`Tier9ComputeLoopEndToEndTest.cs` の 82・101・114・116 行が成果とプールを読むため）

その他の影響確認テスト（Files 節）を回し、落ちたものは「成果が打ち上げ開始時に出る」前提の期待だけを「上昇し終えた後に出る」へ直す。期待の書き換え以外（本番コードの迂回・待ち時間の水増しで隠す）はしない。

- [ ] **Step 7: コンパイルする（テストは Task 2 Step 8 でまとめて回す）**

Run: `uloop compile --project-path ./moorestech_client`
Expected: ErrorCount 0。打ち上げ中のセーブを読むテストは Task 2 まで落ちてよい（Task 2 で直す）

- [ ] **Step 8: コミットする**

```bash
git add moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad moorestech_server/Assets/Scripts/Tests
git commit -m "ロケットの打ち上げ成果と軌道到着を上昇し終えたtickへ移す"
```

### Task 2: 打ち上げ中の積荷をセーブ・ロードし、版14の打ち上げ中セーブを移行する

**Files:**
- Create: `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Save/RocketLaunchPadCargoShape.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Save/RocketLaunchPadSaveConverter.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Save/RocketLaunchPadStageRestorer.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Save/RocketLaunchPadRetainedItemValidator.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad/Save/RocketLaunchPadCargoRecovery.cs`
- Create: `moorestech_server/Assets/Scripts/Game.SaveLoad/Migration/Steps/V14ToV15/SaveMigrationStepV14ToV15.cs`
- Create: `moorestech_server/Assets/Scripts/Game.SaveLoad/Migration/Steps/V14ToV15/RocketLaunchingPhaseNormalizer.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.SaveLoad/Json/WorldVersions/WorldSaveAllInfo.cs`
- Modify: `moorestech_server/Assets/Scripts/Server.Boot/Composition/SaveAndEventServiceRegistration.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/RocketLaunchPad/RocketLaunchPadSaveLoadTest.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/RocketLaunchPad/RocketLaunchPadSaveCorruptionTest.cs`
- Create: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/SaveLoad/Migration/V14ToV15/SaveMigrationStepV14ToV15Test.cs`

**Interfaces:**
- Consumes: Task 1 の `LaunchingStage(IItemStack payload, uint remainingTicks)` と `LaunchingStage.Payload`
- Produces:
  - `internal enum RocketLaunchPadCargoShape { None, PayloadAndMaterials, PayloadOnly }`
  - `internal static RocketLaunchPadCargoShape RocketLaunchPadCargoShapes.Of(RocketLaunchPadPhase phase)`
  - `public sealed class SaveMigrationStepV14ToV15 : ISaveMigrationStep`（`FromVersion => 14`）

- [ ] **Step 1: 積荷の形の型を作る**

`Save/RocketLaunchPadCargoShape.cs`:

```csharp
using Game.Block.Interface.State;

namespace Game.Block.Blocks.RocketLaunchPad.Save
{
    // 段階が持つ積荷の形。打ち上げ前は資材も持ち、上昇中は資材を使い切って積荷だけを持つ
    // The cargo shape a phase holds; before launch it includes materials, during ascent only the payload remains
    internal enum RocketLaunchPadCargoShape
    {
        None,
        PayloadAndMaterials,
        PayloadOnly,
    }

    // 段階から積荷の形を引く1か所。検証・復元・回収がここだけを見る
    // The single place mapping phases to cargo shapes; validation, restore and recovery read only this
    internal static class RocketLaunchPadCargoShapes
    {
        // 段階の値が無いセーブは積荷を持たない扱い。段階の欠損は復元側が警告して待機へ戻す
        // A save without a phase holds no cargo; the restorer warns about the missing phase and falls back to idle
        internal static RocketLaunchPadCargoShape OfSave(RocketLaunchPadSaveJsonObject save)
        {
            return save.Phase.HasValue ? Of((RocketLaunchPadPhase)save.Phase.Value) : RocketLaunchPadCargoShape.None;
        }

        internal static RocketLaunchPadCargoShape Of(RocketLaunchPadPhase phase)
        {
            return phase switch
            {
                RocketLaunchPadPhase.Building or RocketLaunchPadPhase.AwaitingLaunchCommand or RocketLaunchPadPhase.ReadyToLaunch => RocketLaunchPadCargoShape.PayloadAndMaterials,
                RocketLaunchPadPhase.Launching => RocketLaunchPadCargoShape.PayloadOnly,
                _ => RocketLaunchPadCargoShape.None,
            };
        }
    }
}
```

- [ ] **Step 2: `RocketLaunchPadSaveConverter` の Capture と `HoldsCargo` を置き換える**

`HoldsCargo` メソッド（とその2行コメント）を削除する。`Capture` の1行目を次にする:

```csharp
            // 打ち上げ前は積荷と資材、上昇中は積荷だけを保存する
            // Save payload and materials before launch, and only the payload during ascent
            var cargo = stage switch
            {
                LoadedRocketStage loaded => loaded.Cargo,
                LaunchingStage launching => new RocketCargo(launching.Payload, new List<IItemStack>()),
                _ => new RocketCargo(ServerContext.ItemStackFactory.CreatEmpty(), new List<IItemStack>()),
            };
```

- [ ] **Step 3: `RocketLaunchPadRetainedItemValidator` を形で分岐させる**

`Validate` の `var holdsCargo = ...` 行を次にする:

```csharp
            var holdsCargo = RocketLaunchPadCargoShapes.OfSave(save) != RocketLaunchPadCargoShape.None;
```

`IsRetainableCargo` を次にする:

```csharp
        internal static bool IsRetainableCargo(RocketLaunchPadSaveJsonObject save, RocketLaunchPadSlotLayout layout)
        {
            if (!save.Phase.HasValue || save.CargoPayload == null || save.CargoMaterials == null || save.CargoMaterials.Any(item => item == null)) return false;
            if (!IsPhysical(save.CargoPayload, out var id) || !layout.TryGetPayloadRequirement(id, out var payload) || save.CargoPayload.Count != payload.Count ||
                !RocketLaunchPadSaveConverter.CanCreate(save.CargoPayload) || !save.CargoMaterials.All(RocketLaunchPadSaveConverter.CanCreate)) return false;
            var actual = save.CargoMaterials.Where(item => 0 < item.Count).ToList();

            // 上昇中は資材を使い切っているので、資材が残っていれば壊れたセーブとして扱う
            // Materials are consumed during ascent, so any remaining material marks the save as broken
            if (RocketLaunchPadCargoShapes.OfSave(save) == RocketLaunchPadCargoShape.PayloadOnly) return actual.Count == 0;
            return actual.Count == layout.Materials.Count && layout.Materials.All(required =>
                actual.Count(item => IsPhysical(item, out var materialId) && materialId == required.ItemId && item.Count == required.Count) == 1);
        }
```

- [ ] **Step 4: `RocketLaunchPadCargoRecovery.SlotCount` を形の判定へ置き換える**

```csharp
            var hasValidPhase = RocketLaunchPadCargoShapes.OfSave(save) != RocketLaunchPadCargoShape.None;
```

- [ ] **Step 5: `RocketLaunchPadStageRestorer.RestoreStage` で打ち上げ中を積荷つきで復元する**

`var holdsCargo = RocketLaunchPadSaveConverter.HoldsCargo(phase);` を `var shape = RocketLaunchPadCargoShapes.Of(phase);` に、`if (!holdsCargo)` を `if (shape == RocketLaunchPadCargoShape.None)` にする。その分岐の switch は `Idle` と `AwaitingBuildCommand` の2つだけにする（Task 1 で `Launching` は外してある）。積荷つき分岐の末尾 switch を次にする:

```csharp
            var payload = saveData.CargoPayload.ToItemStack();
            // 上昇中は積荷だけ、打ち上げ前は積荷と資材で段階を作る
            // Build ascent stages from payload only and pre-launch stages from payload and materials
            if (shape == RocketLaunchPadCargoShape.PayloadOnly) return new LaunchingStage(payload, RestoreRemainingTicks());
            var cargo = new RocketCargo(payload, saveData.CargoMaterials.Select(item => item.ToItemStack()).ToList());
            return phase switch
            {
                RocketLaunchPadPhase.Building => new BuildingStage(cargo, RestoreRemainingTicks()),
                RocketLaunchPadPhase.AwaitingLaunchCommand => new AwaitingLaunchCommandStage(cargo),
                RocketLaunchPadPhase.ReadyToLaunch => new ReadyToLaunchStage(cargo),
                _ => throw new ArgumentOutOfRangeException(nameof(phase), phase, "積荷を持つ段階として未対応の値です"),
            };
```

（積荷が今の積荷表に合わない打ち上げ中セーブは、既存の `IsRetainableCargo` 判定 → `FallBackToIdle` で積荷をスロットへ戻して待機になる。）

- [ ] **Step 6: 移行ステップ V14→V15 を作る**

`Game.SaveLoad/Migration/Steps/V14ToV15/RocketLaunchingPhaseNormalizer.cs`:

```csharp
using System.Collections.Generic;
using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V14ToV15
{
    /// <summary>
    /// 版14の打ち上げ中の発射台を待機へ直す（冪等）。版14は打ち上げ開始時に成果を出し終え積荷を持たないため、待機にしても二重取りも欠落も起きない
    /// Turn version-14 launching pads into idle (idempotent); version 14 delivered outputs at launch start and holds no payload, so idling neither duplicates nor loses anything
    /// </summary>
    internal sealed class RocketLaunchingPhaseNormalizer : ISaveMigrationPart
    {
        // 発射台コンポーネントのSaveKey(typeof FullName)。ステップは現行の型を参照しないので文字列で持つ
        // The launch pad component's SaveKey (typeof FullName); the step never references live types, so it is kept as a string
        private const string LaunchPadSaveKey = "Game.Block.Blocks.RocketLaunchPad.RocketLaunchPadProcessorComponent";
        private const string PhaseKey = "phase";
        private const string RemainingSecondsKey = "remainingSeconds";
        private const int LaunchingPhase = 5;
        private const int IdlePhase = 0;

        private readonly List<JObject> _targets = new();

        public bool TryPrepare(JObject save, out string failureReason)
        {
            if (!MigrationSaveJson.TryCollectBlockStates(save, out var states, out failureReason)) return false;
            foreach (var state in states)
            {
                // 発射台以外と明示nullは対象外。nullはロード側の欠損検査が理由を出す
                // Skip non-pads and explicit null; the loader's absence check reports null
                var padToken = state[LaunchPadSaveKey];
                if (MigrationSaveJson.IsAbsentOrNull(padToken)) continue; // silent-ok: 発射台でないブロックはキーが無い。明示nullはロードの欠損検査が拒否する / BlockComponentStateReader の例外
                if (!(padToken is JObject padState)) return MigrationSaveJson.Reject($"{LaunchPadSaveKey} がオブジェクトではありません。 type={padToken.Type}", out failureReason);

                // 版14の打ち上げ中は成果を出し終えているので全部待機へ直す。このステップは版14のセーブにだけ走る
                // Version-14 launching pads already delivered outputs, so all become idle; this step runs only on version-14 saves
                if (padState[PhaseKey]?.Type != JTokenType.Integer || padState[PhaseKey].Value<int>() != LaunchingPhase) continue; // silent-ok: 打ち上げ中以外は版15でも同じ意味 / 段階値の破損は復元側が警告して待機へ戻す
                _targets.Add(padState);
            }
            return true;
        }

        public string ApplyAndSummarize()
        {
            foreach (var padState in _targets)
            {
                padState[PhaseKey] = IdlePhase;
                padState[RemainingSecondsKey] = 0d;
            }
            return $"打ち上げ中から待機へ直した発射台={_targets.Count}台";
        }
    }
}
```


`Game.SaveLoad/Migration/Steps/V14ToV15/SaveMigrationStepV14ToV15.cs`:

```csharp
using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V14ToV15
{
    // 打ち上げ中の発射台を待機へ直す
    // Turn launching pads into idle.
    public sealed class SaveMigrationStepV14ToV15 : ISaveMigrationStep
    {
        public int FromVersion => 14;

        public SaveMigrationStepResult Migrate(JObject save)
        {
            var parts = new ISaveMigrationPart[]
            {
                new RocketLaunchingPhaseNormalizer(),
            };
            return MigrationSaveJson.RunParts(FromVersion, parts, save);
        }
    }
}
```

`WorldSaveAllInfo.cs`: `public const int CurrentVersion = 14;` → `15`。
`SaveAndEventServiceRegistration.cs:130` の配列末尾に `, new SaveMigrationStepV14ToV15()` を足し、`using Game.SaveLoad.Migration.Steps.V14ToV15;` を足す。同じ配列を `ForCurrentVersion` に渡しているテスト4か所にも同じく足す（足さないと連鎖の欠番検査で `ArgumentException`。moorestech-save-migration スキルの手順どおり）:
- `moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/SaveLoadPreparerTestFixture.cs:49`
- `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/SaveLoad/SaveMigrationChainTest.cs:149`
- `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/SaveLoad/Migration/SaveMigrationStepV7ToV8Test.cs:135`
- `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/SaveLoad/Migration/SaveMigrationStepV8ToV9Test.cs:165`

サーバー側に新しい `.cs` を足したので、コンパイル前に `uloop launch --restart --project-path ./moorestech_client` で Editor を再起動する（新規サーバー .cs が拾われないことがあるため。moorestech-save-migration スキルの落とし穴）。

- [ ] **Step 7: テストを書く**

`Tests/UnitTest/Game/SaveLoad/Migration/V14ToV15/SaveMigrationStepV14ToV15Test.cs`:

```csharp
using System.Text.RegularExpressions;
using Game.SaveLoad.Migration.Steps.V14ToV15;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.UnitTest.Game.SaveLoad.Migration.V14ToV15
{
    // 版14の打ち上げ中の発射台は待機へ直り、他の段階は変わらないことを検証
    // Verify version-14 launching pads become idle while other phases stay unchanged
    public class SaveMigrationStepV14ToV15Test
    {
        private const string LaunchPadSaveKey = "Game.Block.Blocks.RocketLaunchPad.RocketLaunchPadProcessorComponent";
        private const string PayloadGuid = "00000000-0000-0000-0000-000000000777";

        [Test]
        public void 積荷を持たない打ち上げ中は待機へ直すTest()
        {
            var output = new JArray(new JObject { ["itemGuid"] = PayloadGuid, ["count"] = 20 });
            var padState = PadState(5, 12.5, 0, output);
            var save = new JObject { ["worldVersion"] = 14, ["world"] = new JArray(WorldBlock(new JObject { [LaunchPadSaveKey] = padState })) };
            LogAssert.Expect(LogType.Log, new Regex("版14から版15へ変換しました"));

            var result = new SaveMigrationStepV14ToV15().Migrate(save);

            // 段階と残り時間だけが変わり、出力口の成果は残る
            // Only phase and remaining time change; outputs stay
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            var migrated = (JObject)result.Save["world"][0]["state"][LaunchPadSaveKey];
            Assert.AreEqual(0, migrated["phase"].Value<int>());
            Assert.AreEqual(0d, migrated["remainingSeconds"].Value<double>());
            Assert.IsTrue(JToken.DeepEquals(output, migrated["outputItems"]));
        }

        [TestCase(2, 1)]
        [TestCase(0, 0)]
        public void 打ち上げ中以外の段階は変えないTest(int phase, int payloadCount)
        {
            var save = new JObject { ["worldVersion"] = 14, ["world"] = new JArray(WorldBlock(new JObject { [LaunchPadSaveKey] = PadState(phase, 3.0, payloadCount, new JArray()) })) };
            var expected = save.DeepClone();
            LogAssert.Expect(LogType.Log, new Regex("版14から版15へ変換しました"));

            var result = new SaveMigrationStepV14ToV15().Migrate(save);

            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.IsTrue(JToken.DeepEquals(expected, result.Save));
        }

        [Test]
        public void 発射台のstateがオブジェクトでなければ変換を失敗で返すTest()
        {
            // 変換できない形は例外でなく失敗理由で返す
            // An unconvertible shape is returned as a failure reason, not an exception
            var save = new JObject { ["worldVersion"] = 14, ["world"] = new JArray(WorldBlock(new JObject { [LaunchPadSaveKey] = "broken" })) };
            LogAssert.Expect(LogType.Warning, new Regex("版14から版15へ変換できません"));

            var result = new SaveMigrationStepV14ToV15().Migrate(save);

            Assert.IsFalse(result.IsConverted);
        }

        [Test]
        public void 発射台の無いセーブは内容を変えないTest()
        {
            var save = new JObject { ["worldVersion"] = 14, ["world"] = new JArray(WorldBlock(null)) };
            var expected = save.DeepClone();

            var result = new SaveMigrationStepV14ToV15().Migrate(save);

            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.IsTrue(JToken.DeepEquals(expected, result.Save));
        }

        private static JObject PadState(int phase, double remainingSeconds, int payloadCount, JArray outputItems)
        {
            var payloadGuid = payloadCount == 0 ? "00000000-0000-0000-0000-000000000000" : PayloadGuid;
            return new JObject
            {
                ["phase"] = phase,
                ["remainingSeconds"] = remainingSeconds,
                ["cargoPayload"] = new JObject { ["itemGuid"] = payloadGuid, ["count"] = payloadCount },
                ["cargoMaterials"] = new JArray(),
                ["inputItems"] = new JArray(),
                ["outputItems"] = outputItems,
            };
        }

        private static JObject WorldBlock(JObject state)
        {
            return new JObject { ["blockGuid"] = "00000000-0000-0000-0000-000000000124", ["instanceId"] = 1, ["X"] = 0, ["Y"] = 0, ["Z"] = 0, ["direction"] = 0, ["state"] = state };
        }
    }
}
```

（`itemGuid`・`count` のキー名、`RunParts` の完了ログ文言、「発射台の無いセーブ」で完了ログが出るかは、V11ToV12 のテストと `ItemStackSaveJsonObject`・`MigrationSaveJson.RunParts` を読んで合わせる。）

`RocketLaunchPadSaveLoadTest.cs` に次を足す（既存のセーブ・ロード往復テストのヘルパー `RocketLaunchPadSaveTestUtil.Capture` / `Load` を使う）:
- 打ち上げ中にセーブして読み直すと、段階が `Launching`・`GetRefundItems()` が積荷1件・`Capture(pad).CargoPayload.Count` が積荷の個数・`CargoMaterials` が空で、残り時間ぶん進めると `Idle` になり成果が出力口に入る。

`RocketLaunchPadSaveCorruptionTest.cs` に次を足す:
- 打ち上げ中の state に資材が残っている、または積荷が積荷表の個数と違うセーブは、警告ログ「発射台のセーブを待機として読み込みます」を出して `Idle` になり、積荷と資材がスロットへ戻る。

既存テストのうち次の2つは前提が逆になるので作り直す（期待の書き換えだけでは直らない）:
- `RocketLaunchPadSaveLoadTest.cs:72-116`（`正常な打ち上げ中は残期間と成果を保存し到着を再通知しない`）: 版15では打ち上げ中に「積荷あり・出力0・到着0」で保存され、読み直して残り時間ぶん進めると「到着1・出力に成果」になる。上で足す往復テストと1本にまとめてよい。
- `RocketLaunchPadSaveCorruptionTest.cs:125-142`（打ち上げ中の残り時間が0以下）: 準備の打ち上げ中 state に積荷表どおりの有効な積荷を入れる（空の積荷だと `IsRetainableCargo` が偽で待機へ戻り、期待する「1tickにします」ログが出ない）。

- [ ] **Step 8: コンパイルしテストを実行する**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "RocketLaunchPad|OrbitalCargo|Tier9|SaveMigration|WorldSave|SaveLoad|SpaceElevator"`
Expected: ErrorCount 0 / 全 PASS（`SaveMigrationChain` の連続性検査を含む）

- [ ] **Step 9: コミットする**

```bash
git add moorestech_server/Assets/Scripts/Game.Block/Blocks/RocketLaunchPad moorestech_server/Assets/Scripts/Game.SaveLoad moorestech_server/Assets/Scripts/Server.Boot moorestech_server/Assets/Scripts/Tests
git commit -m "打ち上げ中の積荷をセーブし、版14の打ち上げ中セーブを待機へ移行する"
```

### Task 3: unityプレイ録画テストで、計算データが上昇し終えてから出ることを確かめる

**Files:**
- Create: `.agents/skills/unity-playmode-recorded-playtest/scenarios/tier9/rocket/tier9-4d-rocket-arrival-after-ascent.cs`（`tier9-4-rocket-launch.cs` はちょうど200行なので足さず、同じ準備を写した新しいシナリオに成果の時点の判定を書く。既存の `tier9-4-rocket-launch.cs` と `tier9/rocket/tier9-4c-rocket-cargo-reselect.cs` は `LaunchSeconds+30` で待つので変えなくてよい）

- [ ] **Step 1: シナリオを読み、打ち上げ開始直後と上昇し終えた後の出力口の個数を記録・判定する手順を足す**

打ち上げが `Launching` に入った直後に出力口の計算データが0、`Idle` に戻った後に1便ぶんの計算データがあることを result に出して判定する。

- [ ] **Step 2: unity-playmode-recorded-playtest スキルの `scripts/run-scenario.sh` でシナリオを録画つきで実行し、result.json と録画で確かめる**

Expected: 判定が PASS、録画でロケットが上昇し終えた後に出力口へ計算データが入る

- [ ] **Step 3: コミットする**

```bash
git add .agents/skills/unity-playmode-recorded-playtest/scenarios/tier9/rocket/tier9-4d-rocket-arrival-after-ascent.cs
git commit -m "ロケット打ち上げのプレイ録画シナリオで成果が上昇し終えてから出ることを確かめる"
```

### Task 4: moores-code-review で全ブランチレビュー

- [ ] 必ずmoores-code-reviewスキルで全ブランチレビューを実行すること（自動実行・ゴール文言による省略不可）。レビュー指摘の反映が判定経路・条件式・その評価時点に触れたら、Task 3 のunityプレイ録画テストを反映後に再実施する。

### Task 5: PR 作成

- [ ] セッション終了可能状態にすること: pr-createスキルでPRを作成し、masterとのコンフリクトがあればmasterをマージして解消・コンパイル確認のうえpushする（解消の実作業はpr-create経由でopus subagentに委譲される）。全作業がコミット・push済みで、このセッションをそのまま閉じてもPRがマージ可能な状態になっていることを確認して終える。PR本文の先頭行は CLAUDE.local.macmini.md の報告ページ URL の規約に従う。PR を出したら `moores-wt rm rocket-arrival-after-ascent` で worktree と Editor を畳む。

---

## 判断記録（ADR）

- 設計 ADR: `docs/adr/0111-rocket-arrival-after-ascent.md`、ユーザー裁定 `.decisions/2026-12-04-ロケットの打ち上げ成果は打ち上げ中ではなく上昇し終えたときに出す.md`
- `LaunchingStage` は `LoadedRocketStage` を継承せず `IItemStack Payload` を持つ。出所: agent前提（継承すると撤去返却が資材込みになり ADR の「積荷だけを返す」に反し、クライアントの `loaded` 表示も変わるため）
- 段階が持つ積荷の形は bool `HoldsCargo` を廃して3値 `RocketLaunchPadCargoShape` にする。出所: agent前提（打ち上げ前／上昇中／なしの3状態を bool に畳まないため）
- 打ち上げ直前の確認は新設の `TryConfirmArrivalFits` で行い、ケーブルプール不足の警告を到着時と共有する。出所: agent前提（既存 `CanAcceptArrival` は警告を出さず、打ち上げ直前のケーブル待ちが無音になるため。`CanAcceptArrival` は建造前の確認として残す）
- 上昇し終えた時点の待機の再評価は、既存 `ReadyToLaunchStage` と同じ待機世代（`RocketLaunchPadLaunchSequence.InvalidateWait`）を使う。出所: agent前提（前例踏襲）
- 移行は版14の「打ち上げ中・積荷なし」だけを待機へ直す。出所: agent前提（AGENTS.md セーブ形式の規約。版14の打ち上げ中は成果を出し終えているので待機が正しい）
- ランタイム挙動（成果が出るタイミング）に触れるので Task 3 にunityプレイ録画テストを置く
- 【Phase 2.6 強 5-B】セーブ JSON の `phase` と `cargoPayload`/`cargoMaterials` を判別子＋形ごとの型へ分けることはしない。出所: agent前提（プレイヤーに見える差が無い内部の形。既存のセーブ形をそのまま使い、段階ごとの意味は `RocketLaunchPadCargoShapes` の1か所で決める）
- 【Phase 2.6 弱 5-B】移行の「積荷数で版15の形を見分ける」条件は削除し、版14の打ち上げ中は全部待機へ直す。出所: agent前提（連鎖はこのステップを版14にしか掛けず、反証検査 W3 で条件が壊れたセーブの二重到着を固定すると判明）
- 【Phase 2.6 弱 5-C】ケーブルプール不足と出力口満杯を同じ `OutputFull` で待たせる今の形を保つ。出所: agent前提（既存の待ち理由の踏襲。区別は警告ログで開発者に届く）
- 【Phase 2.6 弱 6】`save.Phase` からの形の導出は `RocketLaunchPadCargoShapes.OfSave` に1本化した。`TrySimulate(PreviewArrivalOutputs…)` の2回は確認と確定で役割が違うので残す。出所: agent前提
- 本PR外のリファクタ提案（PR本文の別節へ載せる・本PRでは触らない）: 既存 `Game.Block/Blocks/SpaceElevator/SpaceElevatorBaseInventoryComponent.cs:92` の入りきる確認 ／ 新設 `RocketLaunchPadOutputSlots.TryConfirmArrivalFits` ／ どちらも `PreviewArrivalOutputs` の成果を出力口の写しへ試し詰めする同じ役割
- 反証検査（Critical 5・Warning 5）は全件反映した: 連鎖を写したテスト4か所への登録、Task 1・2 の一体化、200行超えの分割（新テスト2ファイル・新シナリオ1ファイル）、作り直しが要る既存テストと Tier9 ヘルパーの列挙、移行の失敗テスト、Editor 再起動、絞り込みへの SaveLoad・SpaceElevator 追加
