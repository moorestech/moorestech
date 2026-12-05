# 宇宙エレベーター接続ケーブル倍々 Implementation Plan

> **For the controller session (実装を担うsubagentはこのブロックを無視してよい):** このplanの実行は moores-subagent-driven-development スキルが担う。実行モード（規模ゲート未満の単一subagent実装モード／閾値超のタスクごと派遣）は同スキルの規模ゲートに従って決める。ステップはチェックボックス（`- [ ]`）記法で書く。

**Goal:** 拠点の接続に要るケーブルを「1基目の本数 × 倍率^接続済み数」にし、撤去で最後の1基分を返し、全拠点の画面に次の1基の本数を出す。

**Architecture:** 本数の計算は `Game.SpaceElevator` の `SpaceElevatorCableCost` が持ち、接続サービスが接続済み数を数えて算出する。算出した本数はプール残量・接続できるかと一緒に `SpaceElevatorCableAvailability` として拠点へ押し込み、拠点はブロック状態（`SpaceElevatorBaseStateDetail` Key(7)）に載せる。クライアントは状態から読むだけで、マスタから計算しない。

**Tech Stack:** Unity C#、Mooresmaster（YAMLスキーマ→SourceGenerator）、MessagePack、UniRx、NUnit

## Requirements

- R1: 次の1基に要る本数 = `firstElevatorCableCount` × `cableCountMultiplierPerConnectedElevator` ^ (ワールドの接続済み拠点数)。受け入れ: テストmod（100・2）で 1基目100、2基目200、3基目400で接続でき、足りないと InsufficientCable。
- R2: 接続済み拠点の撤去で、撤去後の接続数で計算した本数を戻す（どの拠点でも同じ）。受け入れ: 2基接続（100+200）で1基撤去→200戻る。
- R3: 全拠点（接続済み含む）の状態に次の1基の本数が載り、接続・撤去・ロード・プール変化の後に最新になる。受け入れ: 接続直後に別の拠点の状態が新しい本数を示す。撤去後・ロード後も同じ。
- R4: 画面のプール行は「ケーブルのプール: {pool} / 次の1基に必要 {required}」。全言語の文言を更新。受け入れ: クライアントのテストで required が状態の値になる。
- R5: 本数は long で計算し、long を超える分は long.MaxValue で頭打ち。int を超えた本数は満たせず、接続は InsufficientCable で拒否しログ（既存の Refuse ログに required を含める）。撤去の返却がプールに入りきらないときは既存どおり撤去を拒否。
- R6: マスタ検証: 1基目 >= 1、倍率 >= 1、全拠点ブロックで両値が同じ。受け入れ: 各違反でログ文字列が出るテスト。
- R7: スキーマから `cablesPerElevator` を消し、v8（1基目 10000・倍率 2）と forUnitTest（100・2）の JSON を一括更新。optional・フォールバックは使わない。
- R8: セーブ形式は変えない（接続数は拠点の接続済みフラグから数える）。旧セーブで固定1000本で接続済みの拠点は手当てしない。
- やらないこと: ロケット1便の本数・昇る時間・電力・積荷の変更、拠点ごとの支払額の保存、webui。

## Global Constraints

- AGENTS.md 全般（200行以内・2行コメント・`#region Internal`・try-catch 禁止・Func 禁止・デフォルト引数禁止・partial 禁止）。
- `SpaceElevatorClimberComponent.cs` は現在198行。行を増やさない（2フィールドを構造体1つに畳む）。
- master 側は moorestech_master の `feat/space-elevator-cable-cost-doubling`（`feat/space-elevator-per-site-payload` から分岐）。本体の `.moorestech-external-revisions.json` はその push 済みコミットを指す。

## 設計検査記録

- 配置検査（spec-architecture-review Phase 1〜2.5）: 実施済み / 違反1件・修正1件 / edit-schema の SourceGenerator 再生成（_CompileRequester）を Task 1 に追加
- Phase 2.6（型閉包・重複・ADR矛盾）: 実施済み / 強1・弱2・第3バケツ0 / 強はADR 0110-5の文言とplanの頭打ち位置の食い違い（ADRをlong頭打ちに揃えた。int超は実プレイで届かず見える差を1行で示せる問いにならないためagent前提）。弱2件は判断記録へ

---

## 配置と前例

| # | 項目 | 配置 | 前例 |
|---|---|---|---|
| 1 | `SpaceElevatorCableCost`（本数の計算） | `Game.SpaceElevator` | 接続の判定を持つ `SpaceElevatorConnectionService` と同じ層（ADR 0092: 拠点は判定を知らない） |
| 2 | `SpaceElevatorCableAvailability`（拠点へ押す値） | `Game.Block.Interface/Component/SpaceElevator` | `ISpaceElevatorBase.SetCablePoolAvailability` の引数を束ねる |
| 3 | `SpaceElevatorBaseStateDetail` Key(7) `RequiredCableCount` | `Game.Block.Interface/State` | Key(1) `CablePoolAmount` と同じ同期経路（ブロック状態イベント＋初期データ＋購読） |
| 4 | スキーマ2キー | `VanillaSchema/blocks.yml` SpaceElevatorBase | 既存 `cablesPerElevator` の置き換え |
| 5 | 揃いの検証 | `SpaceElevatorBaseParamValidator` | 同ファイルの cableItemGuid 揃い検証 |

## Tasks

### Task 1: スキーマ・マスタ・検証

**Files:**
- Modify: `VanillaSchema/blocks.yml`（SpaceElevatorBase の `cablesPerElevator` を2キーへ）
- Modify: `moorestech_server/Assets/Scripts/Tests.Module/TestMod/ForUnitTest/mods/forUnitTest/master/blocks.json`
- Modify: `../moorestech_master` の `server_v8/mods/moorestechAlphaMod_8/master/blocks.json`
- Modify: `moorestech_server/Assets/Scripts/Core.Master/Validator/Block/SpaceElevatorBaseParamValidator.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/UnitTest/Core/Block/SpaceElevator/SpaceElevatorBaseMasterValidationTest.cs`

- [ ] Step 1: blocks.yml

```yaml
        # 1基目の接続に要るケーブル。次の1基は接続済みの数だけ倍率を掛ける（ADR 0110）
        # Cables for the first connection; each connected base multiplies the next by the multiplier (ADR 0110)
        - key: firstElevatorCableCount
          type: integer
          default: 10000
        - key: cableCountMultiplierPerConnectedElevator
          type: integer
          default: 2
```

- [ ] Step 1.5: edit-schema スキルどおり `moorestech_server/Assets/Scripts/Core.Master/_CompileRequester.cs` の `dummyText` を変えて SourceGenerator を再生成する
- [ ] Step 2: JSON 置き換え（forUnitTest: `"firstElevatorCableCount": 100, "cableCountMultiplierPerConnectedElevator": 2`／v8: `10000`・`2`）
- [ ] Step 3: 検証（`ValidateBase` の cablesPerElevator 行を置き換え、揃い検証を cableItemGuid の隣に足す）

```csharp
if (param.FirstElevatorCableCount < 1) logs += $"[BlockMaster] Name:{name} firstElevatorCableCount must be >= 1. value:{param.FirstElevatorCableCount}\n";
if (param.CableCountMultiplierPerConnectedElevator < 1) logs += $"[BlockMaster] Name:{name} cableCountMultiplierPerConnectedElevator must be >= 1. value:{param.CableCountMultiplierPerConnectedElevator}\n";
// 本数は全拠点の接続数で決まるので、全拠点が同じ1基目と倍率を持つ
// The cost depends on the world-wide connected count, so every base shares the first count and multiplier
var cableCosts = new HashSet<(int, int)>();   // ループ内で Add((param.FirstElevatorCableCount, param.CableCountMultiplierPerConnectedElevator))
if (1 < cableCosts.Count) logs += $"[BlockMaster] SpaceElevatorBase blocks must share firstElevatorCableCount and cableCountMultiplierPerConnectedElevator. found:{string.Join(",", cableCosts)}\n";
```

- [ ] Step 4: テスト更新（読込値 100・2、TestCase `firstElevatorCableCount` 0 と `cableCountMultiplierPerConnectedElevator` 0）
- [ ] Step 5: Task 1〜3 のコードは1つの compile 単位（スキーマの改名と状態 ctor の引数追加がクライアント・クライアントテストまで波及するため）。Task 3 まで書いてから compile し、各タスクのテストを流して commit

### Task 2: サーバーの本数計算・接続・撤去・配信

**Files:**
- Create: `moorestech_server/Assets/Scripts/Game.SpaceElevator/SpaceElevatorCableCost.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Block.Interface/Component/SpaceElevator/SpaceElevatorCableAvailability.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block.Interface/Component/SpaceElevator/ISpaceElevatorBase.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block.Interface/State/SpaceElevator/SpaceElevatorBaseStateDetail.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/SpaceElevator/SpaceElevatorClimberComponent.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.SpaceElevator/SpaceElevatorCablePool.cs`（`HasEnough(long)`、`TryTake(long)`）
- Modify: `moorestech_server/Assets/Scripts/Game.SpaceElevator/SpaceElevatorConnectionService.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/SpaceElevator/SpaceElevatorConnectionTest.cs`、新規 `SpaceElevatorCableCostDoublingTest.cs`、`SpaceElevatorCablePoolTestBoundaries.cs`、`Tests/UnitTest/Game/OrbitalCargo/OrbitalCargoStateWireTest.cs`

**Interfaces (Produces):**
- `public readonly struct SpaceElevatorCableAvailability { int PoolAmount; long RequiredCableCount; bool HasEnoughCable; ctor(int, long, bool) }`
- `ISpaceElevatorBase.SetCablePoolAvailability(SpaceElevatorCableAvailability availability)`
- `SpaceElevatorBaseStateDetail(bool, int, float, SpaceElevatorBaseStatus, ItemId?, ItemId?, int, long requiredCableCount)`、`[Key(7)] long RequiredCableCount`
- `SpaceElevatorCableCost(int firstCount, int multiplier)`、`long ForConnectedCount(int connectedCount)`

- [ ] Step 1: `SpaceElevatorCableCost`

```csharp
public long ForConnectedCount(int connectedCount)
{
    // 倍率を接続数ぶん掛ける。long を超える分は満たせないので頭打ちにする
    // Multiply once per connected base; saturate past long since such a cost can never be met
    long required = _firstCount;
    for (var i = 0; i < connectedCount; i++)
    {
        if (long.MaxValue / _multiplier < required) return long.MaxValue;
        required *= _multiplier;
    }
    return required;
}
```

- [ ] Step 2: 接続サービス
  - `TrackedSpaceElevatorBase` は `SpaceElevatorCableCost Cost` を持つ（param の2値から作る）。
  - `ConnectedCount()` = `_bases.Values.Count(t => t.Base.IsConnected)`。
  - `PushAvailability(tracked)`: `var required = tracked.Cost.ForConnectedCount(ConnectedCount()); tracked.Base.SetCablePoolAvailability(new SpaceElevatorCableAvailability(_pool.Amount, required, _pool.HasEnough(required)));`
  - 置かれたら `PushAvailabilityToAll()`（ロードで接続済みが置かれると他の拠点の本数も変わるため）。
  - `Connect`: `TryTake(required)` → `MarkConnected()` → `PushAvailabilityToAll()`。Refuse のログに `required` を足す。
  - 撤去: 返却 = `tracked.Cost.ForConnectedCount(ConnectedCount() - 1)`（自分を含む数から1引く）。`_pool.Add((int)refund)` → `_bases.Remove` → `PushAvailabilityToAll()`。
  - `CanRemove`: `refund <= int.MaxValue - _pool.Amount` で判定、ログに refund。
- [ ] Step 3: 拠点は `_cableAvailability` 1フィールドで保持し、状態詳細に `RequiredCableCount` を載せる。`ResolveStatus` は `_cableAvailability.HasEnoughCable`。
- [ ] Step 4: テスト
  - 新規 `SpaceElevatorCableCostDoublingTest`: (a) 3基を 100→200→400 で接続でき、各接続の直前に 1 少ないと InsufficientCable。(b) 2基接続後に先に建てた方を撤去→プール +200、残りの拠点の RequiredCableCount が 200。(c) 1基目接続直後、未接続の別拠点の RequiredCableCount が 200（配信順の回帰）。(d) 接続済み2基をセーブ・ロード後、未接続拠点の RequiredCableCount が 400。(e) `SpaceElevatorCableCost` で倍率1は一定、巨大な接続数で long.MaxValue。
  - 既存 `ユーザー原文の手順で…` は 100+200 に合わせて数値を直す（300打ち上げて2基、50足して3基目不可、1基撤去で200戻り250、3基目(200)接続で50）。
  - `SpaceElevatorCablePoolTestBoundaries` の `CablesPerElevator` を `FirstElevatorCableCount` に。
  - `OrbitalCargoStateWireTest` は Key(7) の往復も確かめる。
- [ ] Step 5: （Task 1 Step 5 の compile 単位）`--filter-type regex --filter-value "SpaceElevator|OrbitalCargo"` → commit

### Task 3: クライアントの表示・文言・シナリオ

**Files:**
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Special/Details/SpaceElevatorDetail.cs`（`CablesPerElevator` → `long RequiredCableCountForNextBase`、ctor 引数も long）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Special/Source/SpecialStateDetailReader.cs`（`cablesPerElevator` 引数を消し `state.RequiredCableCount` を渡す）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Special/Source/SpecialBlockDetailReader.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Special/Text/SpecialDetailTexts.cs`
- Modify: `Localization/localization.csv` 496行（ja「ケーブルのプール: {pool} / 次の1基に必要 {required}」、en「Cable pool: {pool} / next base needs {required}」、de「Kabelvorrat: {pool} / nächste Basis braucht {required}」、ko「케이블 풀: {pool} / 다음 기지에 필요 {required}」）
- Modify: client tests（`SpecialStateDetailReaderTest`、`SpecialBlockDetailReaderSlotTest`、`SpecialInletBindingContributorTest`、`SpecialBlockDetailModelTest`、`Tier9ModelStateProcessorTest`、`EditModeInPlayingTest/BlockInventory/SpaceElevator/SpaceElevatorServerTestState.cs`・`SpaceElevatorConnectActionTest.cs`）
- Modify: `.agents/skills/unity-playmode-recorded-playtest/scenarios/tier9/tier9-6-fusion-elevator.cs`、`scenarios/uitk/stage4/block/uitk-block-special-panels.cs`（`FirstElevatorCableCount` を使う）

- [ ] Step 1: 実装（Reader は `state.RequiredCableCount` を detail に渡す）
- [ ] Step 2: テスト更新。`SpecialStateDetailReaderTest` は状態の RequiredCableCount（例 400）が detail に出ることを確かめる。EditModeInPlaying は接続後のプールが `supplied - first` で、接続後の RequiredCableCount が `first × multiplier`。
- [ ] Step 3: compile → `--filter-type regex --filter-value "SpecialStateDetailReader|SpecialBlockDetail|SpecialInletBinding|Tier9ModelStateProcessor|SpaceElevator"` → commit

### Task 4: unityプレイ録画テスト

- [ ] 前提: moorestech_master の変更をコミット・push し、本体の `.moorestech-external-revisions.json` をその push 済みコミットへ更新してコミット（シナリオは HEAD のピンで master を選ぶため）。`git show HEAD:.moorestech-external-revisions.json` で確かめる
- [ ] シナリオに接続前 `Detail().RequiredCableCount == first`、接続後 `== first × multiplier` の `p.Assert`/`p.Until` を入れる（Task 3 で実施）
- [ ] `tier9-6-fusion-elevator` シナリオを run-scenario.sh で実行し、拠点の画面のプール行に「次の1基に必要 10000」→接続後「20000」が出ることを録画で確かめる。

### Task 5: moores-code-review で全ブランチレビュー（自動実行・省略不可）

### Task 6: PR 作成（moorestech_master → base `feat/space-elevator-per-site-payload`、本体 → 同名 base。ピン更新・push・報告ページ公開）

## 判断記録（ADR）

- 設計ADR: `docs/adr/0110-space-elevator-connection-cable-cost-doubles-per-connected-base.md`、`.decisions/2026-12-02-エレベーター拠点の接続に要るケーブルは接続済みの数で倍々に増え撤去で最後の1基分を返す.md`
- agent前提: grill §1.7 対象外（裁定2問）のため Codex 独立質問・新規セッションへの引き継ぎは行わず、このセッションで実装する。
- agent前提: `SpaceElevatorCablePoolFiller`（V7ToV8）は `CablesPerElevator` を使っていない（grep 0件）。セーブ移行は不要。
- agent前提: 撤去の返却は `SpaceElevatorCablePool.Add(long)` で受け、int を超える返却は既存の範囲検査（エラーログ＋例外）で止める（CanRemove を通らない撤去でも黙って桁あふれさせない。反証検査 W3）。
- agent前提: `SpaceElevatorCableCost` は倍率0でゼロ除算になるが、マスタ検証で倍率 >= 1 を読込時に止めるので生成側では検査しない（Phase 2.6 弱 5-E）。
- agent前提: 次の1基・返却の導出は接続サービスの `RequiredForNext`・`RefundOf` の各1か所に寄せる（Phase 2.6 弱 検査6）。
- agent前提: 1基目・倍率は拠点ごとの param から作るが、マスタ検証で全拠点同値を保証するので結果は1つ（構造検査の注目点。どちらでも動くため変えない）。
- 反証検査: Critical 2（compile 単位の分割不能→Task 1〜3 を1単位に／録画前の master push とピン更新→Task 4 前提に追加）、Warning 4（シナリオの assert 追加・Source 列も更新済み・返却の桁あふれ・Files 外の int リテラル呼び出しはコンパイル可）を反映。
- agent前提: 拠点の2フィールドを `SpaceElevatorCableAvailability` へ束ねる（200行制約と、プールが判定した値の組を1回で渡すため）。
- agent前提: `VanillaSchema/blocks.yml` は `cablesPerElevator` を消して `firstElevatorCableCount`・`cableCountMultiplierPerConnectedElevator` を必須キーとして足し、optional・ローダー補完を使わず全 JSON（forUnitTest・v8）を一括更新する（設計原則「変更の波及を恐れない」）。
- agent前提: `SpaceElevatorBaseParamValidator.cs` に2値の下限（>= 1）と全拠点での揃いの検証を足す（既存の cableItemGuid 揃い検証と同型。ワールド共通の接続数で本数が決まるため）。
