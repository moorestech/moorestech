# 歯車のtick差分同期とブロック状態の送り方の絞り込み Implementation Plan

> **For the controller session (実装を担うsubagentはこのブロックを無視してよい):** このplanの実行は moores-subagent-driven-development スキルが担う。実行モード（規模ゲート未満の単一subagent実装モード／閾値超のタスクごと派遣）は同スキルの規模ゲートに従って決める。ステップはチェックボックス（`- [ ]`）記法で書く。

**Goal:** 歯車の回転をサーバーとクライアントが同じ計算で回す形（tick差分同期）へ移し、ブロック状態は「変わった項目だけ」「画面用の項目は画面を開いているプレイヤーにだけ」送る形に絞って、サーバー→クライアントの通信量と歯車tickのメモリ確保を減らす。

**Architecture:** 歯車網の計算を、ワールドを持たない配列の計算（`Game.Gear/Simulation`）へ切り出し、サーバーとクライアントの複製が同じクラスを使う。毎tick送るのは外部入力（発電機の出力・消費側の要求トルク倍率）の変化だけで、全量は途中参加と網を作り直したtickに送り、ハッシュは列車の束に5つ目として載せて4tickごとに照合する（液体パイプ ADR 0088・ベルト `BeltConveyor/Sync` と同じ4つ組）。ブロック状態は項目（キー）単位の差分にし、機械・採掘機・ポンプ・タンク・発電機の項目は既存のブロックインベントリの購読に相乗りして、画面を開いているプレイヤーにだけ送る。

**Tech Stack:** Unity / C#、MessagePack-CSharp、UniRx、VContainer（クライアントDI）、Microsoft.Extensions.DependencyInjection（サーバーDI）、NUnit（EditMode・EditModeInPlayingTest）、uloop、unityプレイ録画テスト。

## Requirements

設計は ADR 0109（`docs/adr/0109-gear-tick-diff-sync-and-block-state-delivery-narrowing.md`）と `.decisions/2026-11-29-*.md` の9本。前例は ADR 0088（液体パイプ）・ADR 0091（ブロック状態の束）。

**A. 歯車のtick差分同期**
- R1. 歯車網の計算は、ワールドを持たない配列の計算で、サーバーとクライアントが同じクラスを使う。歯車は BlockInstanceId 昇順、接続は接続先の番号昇順に並べ、`Dictionary`・`HashSet` の列挙順に結果が依存しない。計算は float のまま。受け入れ基準: Task 2 の単体テスト（同点の原点選びを含む）、Task 4 の「歯車の登録順・接続の追加順を変えても回転比とハッシュが同じ」テスト（輪を含む構成）、Task 1 の特性テストが Task 4 の載せ替え後も通ること。
- R2. 載せ替えは挙動を変えない。受け入れ基準: Task 1 で固定した4場面（発電機の起動・停止／消費側の要求変化と過負荷停止／撤去・設置による再構築／ロック停止）の記録が、Task 4 の後も許容差内で同じ。既存の歯車・歯車ベルト・リプレイ決定性のテストが通る。
- R3. 歯車の毎tickの計算（`GearTickUpdater.Update`）は定常状態でメモリを確保しない。受け入れ基準: Task 10 の2テスト（入力が変わらないtick・入力が毎tick変わるtick）。
- R4. 歯車の差分は毎tick1件、空でも送り、列車の連番を1つ使う。中身は外部入力だけ（発電機の出力＝回転数・トルク、消費側の要求トルク倍率）。クライアントは機械・燃料・乱数を計算しない。受け入れ基準: Task 5 の連番テスト（毎tick1件・欠番なし）。
- R5. 歯車の全量は途中参加時（登録時push・連番を使わない）と、網を作り直したtick（差分の後・ハッシュの前・連番を1つ使う）に送る。複製の形は全量だけから組み立てる。受け入れ基準: Task 5 の全量のテスト2本と再構築tickの検証。
- R6. 歯車ハッシュを列車の束（`TrainUnitTickDiffBundleMessagePack`）に5つ目として載せ、`ClassLibrary.ElementHash` の要素ごとの加算で畳む。間引きtickはダミー。受け入れ基準: Task 5「イベントだけで進めた複製がサーバーと束のハッシュに一致」、Task 6「受信口→順序待ち→複製→検証器の通し」。
- R7. 歯車の計算がサーバーとクライアントで食い違ったら、列車・ベルト・液体パイプと同じくクライアント側の計算を全部止める（再同期しない）。受け入れ基準: Task 6 の「1tick先へ進めた複製は次の本物のハッシュで止まる」「自己矛盾した全量は複製を差し替えない」、Task 3 の「範囲外の歯車番号は false」。
- R8. 歯車の回転アニメ・蒸気機関のエフェクト・歯車のUI（歯車機械の回転数表示、歯車⇔電力変換機の表示、歯車網の区画）は複製から読む。`GearStateData` のブロック状態と、歯車網の集計の1秒ポーリング（`GearNetworkInfoPollSource`・`GetGearNetworkInfoProtocol`）は廃止する。受け入れ基準: Task 7・8 のテスト、Task 9 の grep 0件、Task 13 の録画。
- R9. ベルトの速度は今までどおりサーバーがベルトの差分（`SpeedChanges`）で確定する。歯車の複製からベルトの速度を導出しない。受け入れ基準: `BeltGearDrive` を変えない。`BeltThroughput*` のテストが通る。
- R10. プレイヤー周囲50mの制限（`GearRotationCullingManager`）は変えない。受け入れ基準: `GearRotationCullingTargetTest` が通る。
- R18. 要求トルクの累乗（`Mathf.Pow`）を、四則演算・比較・整数演算だけで組んだ決定論的な自作の累乗関数に置き換える（ユーザー裁定 2026-11-29）。サーバーの歯車コンポーネントと配列の計算が同じ関数を使う。受け入れ基準: Task 2 の累乗のテスト（`Math.Pow` との相対誤差 1e-6 以下・ビット列の固定・恒等・単調性）。

**B. ブロック状態の送り方**
- R11. 毎tickの束（`va:event:blockStatesTickBundle`）には、前回から変わった項目だけを載せる。クライアントは保持している状態へ項目単位で上書きする。途中参加の初回取得は全員向けの全項目。受け入れ基準: Task 11 のサーバー・クライアントのテスト。
- R12. `MachineBlock`・`CommonMachine`・`CommonMiner`・`Pump`・`FluidMachineInventory`・`PowerGenerator` は、そのブロックの画面を開いているプレイヤーにだけ送る（開いた時点で現在値を1回、開いている間は変わったtickごと）。画面を開いた瞬間は現在値が届くまで空欄で、閉じたら画面用の値は捨て、古い値は見せない（ユーザー裁定 2026-11-29）。どの項目が画面用かは状態を出すコンポーネントが宣言する。機械が動いているかどうかを全員へ知らせる情報は送らない。受け入れ基準: Task 12 のサーバーのテスト8件（`OpenScreenBlockStateDeliveryTest` の5件、`OpenScreenBlockStateLifecycleTest` の撤去・初回取得・配り先の集合の3件）とクライアントのテスト6件（`OpenScreenBlockStateGateTest` の5件（「解除を送った後に届いた分は捨て保持していた分も消える」を含む）、`BlockGameObjectStateMergeTest` に足す1件）、Task 13 の録画（場面6〜9）。
- R13. `FuelGearGenerator` の状態はブロック状態から外す。受け入れ基準: Task 9 の grep 0件。
- R14. 中身が空の `CommonMachineBlockStateChangeProcessor` を消す（取り付け箇所・登録箇所も）。受け入れ基準: Task 12 の grep 0件。
- R19. 誰も画面を開いていないとき、画面用の項目が変わっても、状態変化の通知から束の送信までの経路に、この計画は確保を1つも足さない（送信側 `ChangeBlockStateEventPacket` の中は確保ゼロ。`BlockSystem.GetBlockState()` が配り先の集合を呼ばれるたびに作らない）。この経路に元からある確保（`GetBlockState()` の辞書と、各出し手の MessagePack の直列化）は残る（P30）。画面を開いたまま切断したプレイヤーの購読は切断時に消し、「誰も開いていない」状態へ戻す。受け入れ基準: Task 12 の `OpenScreenBlockStateAllocationTest`、`OpenScreenBlockStateLifecycleTest` の「同じブロックの状態は毎回同じ配り先の集合を持つ」と「画面を開いたまま切断したプレイヤーの購読は消える」。

**C. 検証**
- R15. ランタイム挙動（歯車の回転の表示・エフェクト・ブロックの画面）を変えるので、unityプレイ録画テストを行う。受け入れ基準: Task 13。
- R16. 合否に数値の基準は置かない。同じ計測用ワールドで前後の実測（送信量の項目別内訳・GC回数・tickの止まり）を取り、ADR 0109 の Verification に追記してユーザーの判断を仰ぐ。受け入れ基準: Task 14。
- R17. 全部を1つのPR（ブランチ `feat/tick-diff-sync-gear-electric-fluid`）にまとめる。受け入れ基準: Task 16。

**やらないこと:** 電力網の計算・電力網の集計のポーリング（`ElectricNetworkInfoPollSource`）・ブロック更新のメモリ確保の削減／クライアントで機械の加工を計算すること／50mの制限の撤廃／歯車の計算の整数化／食い違ったときの再同期／機械の稼働の有無を全員へ送る配信。

### 全員向けの束に残る項目（R11 の対象）

| 項目（キー） | 出し手 | クライアントの読み手 | 残す理由 |
|---|---|---|---|
| `ElectricWire` | `ElectricWireConnectorComponent` | `ElectricWireStateChangeProcessor`（電線の描画） | ワールド上の表示 |
| `GearChainPole` | `GearChainPoleComponent` | `GearChainPoleStateChangeProcessor`（チェーンの描画）・設置プレビュー | ワールド上の表示と設置 |
| `RailBridgePier` | `RailComponentStateDetailComponent` | `TrainRailStateChangeProcessor` | ワールド上の表示 |
| `RocketLaunchPad` | `RocketLaunchPadProcessorComponent` | `RocketLaunchPadStateChangeProcessor`（機体・発射演出）＋UI | ワールド上の表示 |
| `SpaceElevatorBase` | `SpaceElevatorClimberComponent` | `SpaceElevatorBaseStateChangeProcessor`（ケーブル・昇降機）＋UI | ワールド上の表示 |
| `TrainStationName` | `TrainStationComponent` | 駅の画面＋時刻表の駅一覧（開いていない全駅を読む） | 画面を開いていない駅も読む |
| `TrainPlatformTransfer` | `TrainPlatformTransferComponent` | 駅の画面だけ | ADR 0109 が対象に挙げていない（変わったときだけ送るので、変わらなければ送られない） |
| `CleanRoomOperability` | `CleanRoomOperabilityStateComponent` | ブロックの画面の文脈表示だけ | 同上 |
| `ElectricToGearGenerator` | `ElectricToGearGeneratorComponent` | 回転生成機の画面だけ | 同上（回転数・トルクは外す。Task 9） |
| `GearToElectricGenerator` | `GearToElectricGeneratorComponent` | 回転発電機の画面だけ | 同上（回転数・トルクは外す。Task 9） |

## Global Constraints

AGENTS.md から、このplanの全タスクに掛かるものを逐語で載せる。

- `partial` は禁止。如何なる条件でも partial を絶対に使ってはいけない。
- `Func<>` の使用は禁止。
- デフォルト引数は基本使用禁止。引数の追加は必ずデフォルト値をつけず、呼び出し側を変更する。
- 1ファイルにつき必ず200行以下に抑える。はみ出る場合は適切な階層構造、ディレクトリ構造を構築しファイルを分割する。
- ファイルを新規作成する際1ディレクトリに入れるコードの数は10ファイルまで。
- 主要な処理セクションには日本語・英語の2行セットコメント（// 日本語 → // English）を、約3〜10行ごとに挿入する。日本語・英語それぞれ必ず1行に収めること。自明なコメントは書かない。
- try-catch は基本的に使用禁止。例外として、外部境界（ネットワーク送受信、外部入力のパース等）の隔離目的に限り使用可。境界である根拠をコメントで明記し、catch した失敗は握り潰さずログへ必ず残すこと。
- イベント発火のために Action を使わない。UniRx を使う。
- 複雑なメソッドでは `#region Internal` とローカル関数を活用する。`#region Internal` は「メソッド内のローカル関数をまとめる用途」に限定し、`#endregion` の下にはコードを書かない。
- 単純な getter/setter プロパティは使用禁止、値の Set は `public void SetHoge` メソッドで行う。`{ get; private set; }` は許容。
- 基本的に null でない前提でコードを書く。null チェックは外部データや非同期ロード結果にのみ行う。
- fail-closed で拒否・保留・無視する経路（ガードの early return・検証失敗時の何もしない縮退）は、その理由を開発者が読めるログへ必ず出す。無音の縮退は禁止。（正常系の読み飛ばしは、既存コードと同じ `// silent-ok: 理由 / 気づき方` の1行コメントで理由を残す。）
- サーバーのゲームロジックで経過時間を測るときは `Core.Update.GameUpdater` のティック加算だけを使う。
- デバッグ/テスト専用 public をプロダクションに残さない。
- `.meta` ファイルは絶対に手動作成しない。Unity 起動で作成された `.meta` のコミットは可。ファイルを消すときは `.meta` も一緒に `git rm` する。
- Prefab・シーン・ScriptableObject 等の Unity 固有ファイルをテキストエディタで直接編集することは禁止。（このplanは Prefab を変えない。`GearStateChangeProcessor`・`GearBeltConveyorStateChangeProcessor`・`SteamEngineEffectStateChangeProcessor` はクラス名・`[SerializeField]`・`[SerializeReference]` の名前を変えないので、Prefab の参照は切れない。）
- コードを書き終わったら必ずコンパイルを実行する: `uloop compile --project-path ./moorestech_client`。「Unity is reloading (Domain Reload in progress)」エラーが出た場合は、45秒待機してからリトライすること。
- テストは `uloop run-tests --project-path ./moorestech_client --filter-type regex|class --filter-value "…"` で実行対象を絞る。`--timeout-seconds` は既定600・最大1500。サーバー側のテストもクライアントの project-path で実行できる。
- unity-playmode-recorded-playtest で PlayMode を通しで動かす検証は「unityプレイ録画テスト」と呼ぶ。
- セーブ形式を変えるPRは `WorldSaveAllInfo.CurrentVersion` を上げ移行ステップを同梱する。**このplanはセーブ形式を変えない**（根拠は判断記録 P9）。
- 作業は worktree `C:\Users\5080\Documents\GitHub\moorestech-tick-diff`（ブランチ `feat/tick-diff-sync-gear-electric-fluid`）で行う。最初に `pwd` で現在ディレクトリを確認する。タスク終了前に必ず全作業をコミットする。`.moorestech-external-revisions.json`・`_CompileRequester.cs`・`ProjectSettings` 等の自動書き換えはコミットに含めない。
- マージは通常のマージコミットを使う。Squash and merge は使用しない。

**このplan固有の決まり:**
- 連番（1tickの中の並び）: 列車diff=1・ベルト差分=2・流体差分=3・歯車差分=4・列車hash=5。網を作り直したtickは、ハッシュの前に作り直した系統の全量が1つずつ入る（歯車→流体→ベルトの順。`WorldTopologyRebuilder` の作り直し順）。
- 登録時pushの並び: 列車の全量・レール・ベルトの全量・流体の全量・歯車の全量（5件）。
- 歯車のイベントタグ: `va:event:gearNetworkTickDiff`・`va:event:gearNetworkRebuiltFullState`・`va:event:gearNetworkFullSnapshot`。
- Task 1 で固定した正解（`GearCharacterizationGolden.cs`）は、Task 2 以降で書き換えない。
- 各タスクのコミット時点で、コンパイルが通り既存テストが緑であること。Task 5（サーバーが歯車のイベントを送り始める）だけでは、クライアントの順序待ちが歯車の連番を受け取れず既存の同期テストが落ちるので、**Task 5 はコミットせず、Task 6 の最後に1つのコミットにする。**

## 機能パリティ（死活表）

| 操作・表示 | 計画後 | 根拠 |
|---|---|---|
| 歯車・シャフト・歯車機械の回転アニメ（50m以内） | 生きる（値の出所が複製に替わる） | Task 7 |
| 50m の範囲外で回転を止め、戻ったら最新値で再開 | 生きる | `GearRotationCullingManager` を変えない。Task 7 の `SetRotationWithinRange` |
| 蒸気機関のエフェクト | 生きる | Task 7 |
| 歯車の画面の回転数・トルクの行、歯車網の区画（供給・需要・停止理由） | 生きる。歯車網の区画は1秒ごとの更新から毎tickの更新になる | Task 8 |
| 歯車機械・歯車採掘機の画面の「歯車駆動」の表示 | 生きる | Task 8（複製に歯車が居るかで判定） |
| 回転発電機・回転生成機の画面（発電状態・充電率・出力モード） | 生きる | Task 9（回転数・トルクだけ複製へ） |
| チェーンポールのチェーンの線・接続数の上限の判定 | 生きる | `GearChainPole` の項目は残る |
| 電線の描画 | 生きる | `ElectricWire` は全員向けのまま |
| 機械・採掘機・ポンプ・発電機・タンクの画面 | 生きる。開いた瞬間は該当の区画を出さず（既存のモデルが項目なしを `SectionContent.Absent` にするだけ。「取得中」等の待ち表示のUIは新しく作らない）、その tick の末尾に届いた現在値で区画が出る（今は開いた瞬間から出ている） | Task 12。ユーザー裁定 2026-11-29「画面を開いた瞬間は現在値が届くまで空欄にする」 |
| 駅の画面・時刻表の駅一覧 | 生きる | `TrainStationName`・`TrainPlatformTransfer` は全員向けのまま |
| ロケット発射台・宇宙エレベーターの表示と画面 | 生きる | 全員向けのまま。状態処理は「全項目を1回受け取った後」に呼ばれる（Task 11） |
| ベルトの速度（歯車ベルト） | 生きる | サーバーが決める経路を変えない |
| 過負荷による歯車の破断 | 生きる | サーバーだけで判定（乱数）。破断は撤去→網の作り直し→全量 |
| 歯車が食い違ったとき | クライアントの列車・ベルト・水位・歯車の表示が全部止まる | ADR 0109（ユーザー裁定） |
| `va:getGearNetInfo`（歯車網の集計の問い合わせ） | 無くなる | 呼び手が無くなるため。Task 8 |

## 設計検査記録

- 配置検査（spec-architecture-review Phase 1〜2.5）: 実施済み / 違反5件・修正5件、再検査で違反3件・修正3件 / asmdef参照の追加漏れ・10ファイル上限2件・200行上限・共通送信口へのブロック固有名の直書きを修正。再検査で10ファイル上限3件（新規ファイルの置き場所）を修正。第2回の再検査: 配置違反1・弱2、反証 Critical 0・Warning 3 / 全件反映（200行を超えたテストファイルを分割）
- Phase 2.6（型閉包・重複・ADR矛盾）: 実施済み / 強3・弱7・第3バケツ1、再検査で強1・弱3・第3バケツ0 / 閉じた後の古い値・原点なしの番兵値・未受信の2表現を修正、重複3件を畳み、弱3件は前例同形で据え置き。再検査の強1（原点の有無と番号の同居）は不変条件のテストで固定して据え置き、弱1（振り分けと購読者取得の重複）を畳み、弱2は据え置き

---

## File Structure

`S` = `moorestech_server/Assets/Scripts`、`C` = `moorestech_client/Assets/Scripts`。新規は「新」、変更は「変」、削除は「削」。

**歯車の計算と同期の部品（サーバーとクライアントが共有。`S/Game.Gear`）**

| ファイル | 責務 | Task |
|---|---|---|
| 新 `S/ClassLibrary/DeterministicMath.cs` | 四則演算だけで組んだ決定論的な累乗（歯車専用でない数値の部品。`ElementHash` と同じ共有ライブラリ） | 2 |
| 新 `Simulation/GearSimConsumption.cs` | 要求トルクの式の係数 | 2 |
| 新 `Simulation/GearSimTorqueFormula.cs` | 回転数→要求トルクの式（1か所） | 2 |
| 新 `Simulation/GearSimGearSpec.cs` | 歯車1つの形と外部入力 | 2 |
| 新 `Simulation/GearRotationReading.cs` | 歯車1つの読み出し値（向き・回転数・トルク・役割） | 2 |
| 新 `Simulation/GearSimGraph.cs` | 歯車・接続・網の配列と読み出し | 2 |
| 新 `Simulation/GearSimGraphBuilder.cs` | 歯車と接続の列から網（連結成分）を作る | 2 |
| 新 `Simulation/GearSimRotationTraversal.cs` | 原点からの回転比の探索 | 2 |
| 新 `Simulation/GearSimStepper.cs` | 1tickの需給計算（dirty な網だけ） | 2 |
| 新 `Sync/Diff/GearTickDiff.cs`・`GearNetworkDiffRecorder.cs`・`GearTickDiffApplier.cs` | 1tick分の外部入力の変化、その記録、網への適用 | 3 |
| 新 `Sync/State/GearNetworkSnapshot.cs`・`GearNetworkFullState.cs`・`GearNetworkFullStateCapture.cs`・`GearNetworkStateHash.cs` | 全量、その切り出し、ハッシュ | 3 |
| 新 `Sync/Replica/GearNetworkReplica.cs`・`GearNetworkReplicaAssembler.cs` | 複製と、全量からの組み立て | 3 |
| 新 `Sync/Message/GearNetworkFullStateMessagePack.cs`・`GearNetworkTickDiffMessagePack.cs` | 通信形 | 3 |
| 変 `Game.Gear.asmdef` | `ClassLibrary` への参照 | 2 |

**サーバーの歯車網（`S/Game.Gear`・`S/Game.Block`）**

| ファイル | 責務 | Task |
|---|---|---|
| 新 `Game.Gear/Sync/IGearNetworkLookup.cs` | 送信側が読む契約（全量・ハッシュ・作り直しの通知）。`Game.Gear/Common` は既に14ファイルあるので `Sync` に置く | 4 |
| 新 `Game.Gear/Topology/GearServerNetworkBinding.cs`・`GearServerNetworkBindingBuilder.cs` | 網の配列と歯車コンポーネントの対応、その組み立て | 4 |
| 変 `Game.Gear/Common/GearNetwork.cs`・`GearNetworkDatastore.cs`・`GearTickUpdater.cs`・`IGearEnergyTransformer.cs`・`IGearNetworkDatastore.cs` | 配列の計算への載せ替え | 4・9 |
| 削 `Game.Gear/Tick/GearDemandSnapshot.cs`・`GearDemandSnapshotUpdater.cs`・`GearNetworkPowerCalculator.cs`・`GearNetworkRotationCache.cs`・`GearRotationTraversalBuilder.cs`、`Game.Gear/Topology/GearConnectedComponentFinder.cs`・`GearNetworkTopologyBuildResult.cs`・`GearNetworkTopologyMap.cs` | 旧い計算 | 4 |
| 削 `Game.Gear/Common/GearStateDetail.cs`、`Game.Block/Blocks/Gear/FuelGearGeneratorBlockStateDetail.cs` | 廃止するブロック状態 | 9 |
| 変 `Game.Block/Blocks/Gear/GearEnergyTransformerComponent.cs`・`GearConsumptionCalculator.cs`・`SimpleGearService.cs`・`FuelGearGeneratorComponent.cs`、`GearChainPole/GearChainPoleComponent.cs`、`GearToElectric/*`、`ElectricToGear/*` | 係数と倍率の公開、状態通知の削除 | 4・9 |

**サーバーの送信（`S/Server.Event`・`S/Server.Util`・`S/Server.Boot`・`S/Server.Protocol`）**

| ファイル | 責務 | Task |
|---|---|---|
| 新 `Server.Event/EventReceive/GearNetworkSync/GearNetworkTickEventPacket.cs`・`GearNetworkFullSnapshotEventPacket.cs` | 差分・作り直し後の全量・登録時push | 5 |
| 変 `Server.Event/EventReceive/TrainUnitTickDiffBundleEventPacket.cs`、`Server.Util/MessagePack/TrainUnitTickDiffBundleMessagePack.cs` | 歯車ハッシュ | 5 |
| 変 `Server.Boot/MasterTickUpdater.cs`、`Server.Boot/Composition/SaveAndEventServiceRegistration.cs`・`GameplayServiceRegistration.cs` | 送信位置、DI | 4・5 |
| 新 `Server.Event/EventReceive/BlockState/BlockStateMessagePack.cs`・`BlockStateChangeLedger.cs`・`BlockStateBundleWriter.cs`・`OpenScreenBlockStateQueue.cs` | ブロック状態の通信形、項目単位の差分、束の組み立て（1か所）、画面を開いた人向けの送信待ち | 11・12 |
| 変 `Game.Block.Interface/Component/IBlockStateDetail.cs`（`BlockStateDetail` と、同じファイルに足す列挙 `BlockStateDelivery`。このディレクトリは既に18ファイルあるので新しいファイルは足さない）・`State/BlockState.cs`、`Game.Block/Blocks/BlockSystem.cs`、`new BlockStateDetail(` の全呼び出し側 | 状態を出す側が配り先（全員／画面を開いている人）を宣言する | 12 |
| 変 `Game.PlayerInventory.Interface/Subscription/IInventorySubscriptionStore.cs`、`Game.PlayerInventory/InventorySubscriptionStore.cs` | 購読者の有無を確保なしで問う、プレイヤーの購読をまとめて消す | 12 |
| 新 `Server.Boot/Loop/PlayerSubscriptionCleanup/DisconnectedPlayerSubscriptionCleaner.cs`、変 `Server.Boot/Composition/SaveAndEventServiceRegistration.cs` | 切断したプレイヤーの購読を消す | 12 |
| 変 `Server.Event/Server.Event.asmdef` | `Game.Gear` への参照 | 5 |
| 変 `Server.Event/EventReceive/ChangeBlockStateEventPacket.cs` | 項目単位・配り先別の送信 | 11・12 |
| 変 `Server.Protocol/PacketResponse/SubscribeInventoryProtocol.cs` | 開いた時点の現在値の予約 | 12 |
| 削 `Server.Protocol/PacketResponse/GetGearNetworkInfoProtocol.cs`（変 `PacketResponseCreator.cs`） | 歯車網の集計の問い合わせ | 8 |

**クライアント（`C/`）**

| ファイル | 責務 | Task |
|---|---|---|
| 新 `Client.Game/InGame/GearNetwork/GearNetworkClientCache.cs` | 歯車の複製の保持・適用・ハッシュ・読み出し | 6 |
| 新 `Client.Game/InGame/GearNetwork/Network/GearNetworkEventNetworkHandler.cs`・`GearNetworkTickDiffBufferedEvent.cs`・`GearNetworkRebuiltFullStateBufferedEvent.cs` | 受信口と順序待ちのイベント | 6 |
| 新 `Client.Game/InGame/GearNetwork/View/IGearRotationReceiver.cs`・`GearRotationPresenter.cs` | 回転の表示への押し込み | 7 |
| 新 `Client.Game/InGame/TickSync/TickSyncedViewPresenters.cs`（`Train/Unit/` は既に10ファイルあり、列車固有でもないので新設のディレクトリに置く） | 複製を見る表示（ベルトのアイテム・合流マスの覆い・パイプの水位・歯車の回転）を決まった順で更新する（`TrainUnitClientSimulator.cs` が203行あるので、表示の呼び出しをここへ出す） | 7 |
| 新 `Client.Starter/Registration/TickSyncReplicaRegistration.cs` | tick同期の複製・受け口・表示のDI登録（`MainGameInteractionRegistration.cs` が215行あるので、この塊をここへ出す） | 6・7 |
| 変 `Client.Game/InGame/Train/Network/TrainTickHashState.cs`・`TrainUnitFutureMessageBuffer.cs`・`TrainUnitTickDiffBundleEventNetworkHandler.cs`・`Diagnostics/*`、`Train/View/TrainUnitHashVerifier.cs`、`Train/Unit/TrainUnitClientSimulator.cs` | 歯車ハッシュ、表示の呼び出し | 6・7 |
| 変 `Client.Game/InGame/BlockSystem/StateProcessor/GearStateChangeProcessor.cs`・`Gear/*RotationInfo.cs`・`GearBeltConveyorStateChangeProcessor.cs`・`SteamEngineEffectStateChangeProcessor.cs` | 複製からの値で回す | 7 |
| 削 `Client.Game/InGame/BlockSystem/StateProcessor/CommonMachineBlockStateChangeProcessor.cs` | 中身が空の状態処理 | 12 |
| 新 `Client.Game/InGame/Block/State/HeldBlockState.cs`・`OpenScreenBlockStateGate.cs`、変 `Client.Game/InGame/Block/BlockGameObject.cs`・`Client.Game/InGame/UI/UIState/State/SubInventoryState.cs` | 保持している状態（項目単位の上書き・受信の段階・画面を開いている間だけの項目）。`BlockGameObject.cs` を200行以内に保つため別クラスに持たせる | 11・12 |
| 新 `Client.Ui.State/BlockInventory/Gear/IGearReplicaReader.cs`・`GearNetworkReplicaReader.cs` | UI からの複製の読み口 | 8 |
| 変 `Client.Ui.State/BlockInventory/Common/GearDriveConversion.cs`、`Special/**`、`Machine/MachineSectionModel.cs`、`Family/Models/MinerDetailModel.cs`、`BlockDetail/BlockNetworkInfoCache.cs`・`OpenBlockDetailTracker.cs` | UI を複製から読む、ポーリングの削除、閉じたときの破棄 | 8・12 |
| 削 `Client.Ui.State/BlockDetail/NetworkInfo/GearNetworkInfoPollSource.cs` | 歯車網の集計のポーリング | 8 |
| 変 `Client.Starter/Registration/MainGame*Registration.cs` | DI | 6・7・8・12 |

**テスト・シナリオ**

| ファイル | Task |
|---|---|
| 新 `S/Tests/CombinedTest/Core/Gear/Characterization/*`（5ファイル） | 1 |
| 新 `S/Tests/UnitTest/ClassLibrary/DeterministicMathTest.cs`、`S/Tests/UnitTest/Game/GearSimulation/*`（3）・`Sync/*`（2）、`S/Tests/UnitTest/Game/GearTopology/GearNetworkOrderIndependenceTest.cs` | 2・3・4 |
| 新 `S/Tests/CombinedTest/Server/PacketTest/Event/GearNetworkSync/*`（3）、変 `BeltTransportSync/BeltSyncPacketTestUtil.cs` ほか | 5 |
| 新 `S/Tests/CombinedTest/Core/Gear/Allocation/GearTickAllocationTest.cs`（`Core/Gear/` 直下は既に11ファイル） | 10 |
| 新 `S/Tests/CombinedTest/Server/PacketTest/Event/BlockState/BlockStatePerKeyDiffTest.cs`・`OpenScreenBlockStateDeliveryTest.cs`・`OpenScreenBlockStateLifecycleTest.cs`・`OpenScreenBlockStateAllocationTest.cs` | 11・12 |
| 新 `C/Client.Tests/GearNetwork/GearNetworkEventNetworkHandlerTest.cs`、`C/Client.Tests/Gear/GearRotationPresenterTest.cs`、`C/Client.Tests/Block/BlockGameObjectStateMergeTest.cs`・`OpenScreenBlockStateGateTest.cs`、`C/Client.Tests/GearNetwork/GearNetworkClientCacheReadTest.cs`、`C/Client.Tests/Ui/State/BlockInventory/Common/FakeGearReplicaReader.cs`、`C/Client.Tests/EditModeInPlayingTest/BlockStatePartialBundleRoutingTest.cs` | 6・7・8・11 |
| 新 `.agents/skills/unity-playmode-recorded-playtest/scenarios/gear/gear-tick-diff-sync.cs`（`scenarios/misc/` は既に32ファイルあるので、歯車のカテゴリを新設する）、変 `scenarios/misc/block-state-tick-bundle.cs`・`scenarios/connect/rotary-generator-ui.cs` | 7・9・13 |

**タスクの順番の理由:** 1（今の挙動を固定）→ 2・3（部品を足すだけ）→ 4（載せ替え。1のテストで保護）→ 5・6（送る・受ける。5だけではクライアントの既存の同期テストが落ちるので、5はコミットせず6の最後に1つのコミットにする）→ 7・8（クライアントの読み手を複製へ）→ 9（読み手が居なくなった状態をサーバーから消す）→ 10（状態通知が消えた後の歯車tickで確保ゼロを固定）→ 11・12（ブロック状態の送り方）→ 13・14（録画と実測）→ 15・16。

---

### Task 1: 今の歯車の挙動を特性テストで固定する

歯車網の計算を作り直す前に、今のサーバーが出している値（各歯車の回転数・トルク・向き、網の需要・供給・稼働率・停止理由）を、場面ごとの記録として固定する。Task 4 の載せ替え後に同じテストが通ることが「挙動を変えていない」ことの証拠になる。

**Files:**
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization/GearCharacterizationScenarios.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization/GearCharacterizationWorlds.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization/GearCharacterizationTrace.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization/GearCharacterizationGolden.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization/GearCharacterizationTest.cs`

**Interfaces:**
- Consumes（既存。このタスクでは本番コードを変えない）: `new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory))`、`ServerContext.WorldBlockDatastore.TryAddBlock(BlockId, Vector3Int, BlockDirection, BlockCreateParam[], out IBlock)`・`RemoveBlock(Vector3Int, BlockRemoveReason)`、`GameUpdater.UpdateOneTick()`、`IGearEnergyTransformer.CurrentRpm/CurrentTorque/IsCurrentClockwise`、`GearNetworkDatastoreReflectionTestUtil.GetAppliedNetwork(BlockInstanceId)`、`GearNetwork.CurrentGearNetworkInfo`（`TotalRequiredGearPower`・`TotalGenerateGearPower`・`OperatingRate`・`StopReason`）、`SimpleGearGeneratorExtension.SetGenerateRpm(float)`・`SetGenerateTorque(float)`、`MachineRecipeSelectTestUtil.SelectRecipe(IBlock, MachineRecipeMasterElement)`
- Produces: `Tests.CombinedTest.Core.Gear.Characterization.GearCharacterizationWorlds`（`static (IBlock machine, IBlock generator, float baseRpm, float fullTorque) CreateMachineWithGenerator()`・`static (IBlock generator, IBlock bigGear, IBlock smallGear) CreateGeneratorShaftGears(out IBlock shaft)`・`static void ForceConnectGear(IBlock gear1, IBlock gear2)`）、`GearCharacterizationScenarios`（`static IReadOnlyList<string> GeneratorStartStop()`・`ConsumerDemandChange()`・`RebuildOnRemoveAndAdd()`・`LockedByRatioConflict()`）、`GearCharacterizationTrace`（`void Record(string label, IBlock block)`・`IReadOnlyList<string> Lines`・`static void AssertMatches(string[] golden, IReadOnlyList<string> actual)`）、`GearCharacterizationGolden`（`static readonly string[]` を場面ごとに4つ）

**場面（ADR 0109 の Verification が挙げる5つに対応）:**
| 場面 | 内容 | 対応 |
|---|---|---|
| `GeneratorStartStop` | 歯車機械＋発電機。発電機の回転数を 基準→0→基準 と変える | 発電機の起動・停止 |
| `ConsumerDemandChange` | 歯車機械＋発電機（供給は待機需要と加工需要の中間）。待機→加工開始で需要が増え、過負荷で止まる | 消費側の要求変化・過負荷停止 |
| `RebuildOnRemoveAndAdd` | 発電機—シャフト—大歯車—小歯車。シャフトを撤去して置き直す | 追加・撤去による再構築 |
| `LockedByRatioConflict` | 上の並びで、シャフトと小歯車を直接つなぐ（回転数が合わない輪） | ロック停止 |

- [ ] **Step 1: 記録と照合の補助を書く**

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization/GearCharacterizationTrace.cs`:

```csharp
using System.Collections.Generic;
using System.Globalization;
using Game.Block.Interface;
using Game.Block.Interface.Extension;
using Game.Gear.Common;
using NUnit.Framework;
using Tests.Util;
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 歯車1つの今の値と、その歯車が属する網の集計を1行に記録する
    // Records one gear's current values and the aggregate of its network as one line
    public sealed class GearCharacterizationTrace
    {
        // 計算の書き換えで浮動小数の丸めが最下位ビットだけ動くことは許す(値そのものが変わるのは許さない)
        // A rewrite may move the last bits of float rounding, but never the value itself
        private const float RelativeTolerance = 1e-4f;
        private const float AbsoluteTolerance = 1e-5f;

        private readonly List<string> _lines = new();
        public IReadOnlyList<string> Lines => _lines;

        // 形式: label|rpm|torque|isClockwise|demand|supply|operatingRate|stopReason
        // Format: label|rpm|torque|isClockwise|demand|supply|operatingRate|stopReason
        public void Record(string label, IBlock block)
        {
            var gear = block.GetComponent<IGearEnergyTransformer>();
            var info = GearNetworkDatastoreReflectionTestUtil.GetAppliedNetwork(block.BlockInstanceId).CurrentGearNetworkInfo;
            _lines.Add(string.Join("|",
                label,
                Format(gear.CurrentRpm.AsPrimitive()),
                Format(gear.CurrentTorque.AsPrimitive()),
                gear.IsCurrentClockwise ? "cw" : "ccw",
                Format(info.TotalRequiredGearPower),
                Format(info.TotalGenerateGearPower),
                Format(info.OperatingRate),
                info.StopReason.ToString()));
        }

        public static void AssertMatches(string[] golden, IReadOnlyList<string> actual)
        {
            Assert.AreEqual(golden.Length, actual.Count, "trace line count");
            for (var i = 0; i < golden.Length; i++)
            {
                var expectedFields = golden[i].Split('|');
                var actualFields = actual[i].Split('|');
                Assert.AreEqual(expectedFields.Length, actualFields.Length, $"field count at line {i}: {actual[i]}");
                for (var f = 0; f < expectedFields.Length; f++)
                {
                    // 数値の欄は許容差つき、ラベル・向き・停止理由は完全一致
                    // Numeric fields compare within tolerance; label, direction and stop reason must match exactly
                    if (f == 0 || f == 3 || f == 7)
                    {
                        Assert.AreEqual(expectedFields[f], actualFields[f], $"line {i} field {f}: expected '{golden[i]}' but was '{actual[i]}'");
                        continue;
                    }
                    var expected = float.Parse(expectedFields[f], CultureInfo.InvariantCulture);
                    var value = float.Parse(actualFields[f], CultureInfo.InvariantCulture);
                    var tolerance = Mathf.Max(AbsoluteTolerance, Mathf.Abs(expected) * RelativeTolerance);
                    Assert.AreEqual(expected, value, tolerance, $"line {i} field {f}: expected '{golden[i]}' but was '{actual[i]}'");
                }
            }
        }

        private static string Format(float value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }
    }
}
```

- [ ] **Step 2: 4つの場面を書く**

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization/GearCharacterizationScenarios.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.Gear;
using Game.Block.Blocks.Machine;
using Game.Block.Blocks.Machine.Inventory;
using Game.Block.Component;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using Mooresmaster.Model.BlocksModule;
using Mooresmaster.Model.GearConnectOptionModule;
using Mooresmaster.Model.GearModule;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.Util;
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 歯車の挙動を固定する場面。各場面はサーバーを作り直し、tickごとに歯車の値を記録して返す
    // Scenarios pinning gear behaviour; each rebuilds the server and returns the per-tick record of gear values
    public static class GearCharacterizationScenarios
    {
        public static IReadOnlyList<string> GeneratorStartStop()
        {
            var (machine, generator, baseRpm, fullTorque) = GearCharacterizationWorlds.CreateMachineWithGenerator();
            var generatorComponent = generator.GetComponent<SimpleGearGeneratorComponent>();
            generatorComponent.SetGenerateRpm(baseRpm);
            generatorComponent.SetGenerateTorque(fullTorque * 2f);
            var trace = new GearCharacterizationTrace();

            // 起動中3tick → 停止2tick → 再起動2tick
            // Three running ticks, two stopped ticks, two restarted ticks
            Run(3, "run");
            generatorComponent.SetGenerateRpm(0f);
            Run(2, "stop");
            generatorComponent.SetGenerateRpm(baseRpm);
            Run(2, "restart");
            return trace.Lines;

            #region Internal

            void Run(int ticks, string phase)
            {
                for (var i = 0; i < ticks; i++)
                {
                    GameUpdater.UpdateOneTick();
                    trace.Record($"{phase}{i}.machine", machine);
                    trace.Record($"{phase}{i}.generator", generator);
                }
            }

            #endregion
        }

        public static IReadOnlyList<string> ConsumerDemandChange()
        {
            var (machine, generator, baseRpm, fullTorque) = GearCharacterizationWorlds.CreateMachineWithGenerator();
            var param = (GearMachineBlockParam)machine.BlockMasterElement.BlockParam;
            var idleTorque = fullTorque * param.GearConsumption.IdlePowerRate;
            var generatorComponent = generator.GetComponent<SimpleGearGeneratorComponent>();
            generatorComponent.SetGenerateRpm(baseRpm);
            generatorComponent.SetGenerateTorque((fullTorque + idleTorque) / 2f);
            var trace = new GearCharacterizationTrace();

            // 待機2tick → 加工開始 → 需要が供給を超えて止まるまでの4tick
            // Two idle ticks, then processing starts and four ticks follow while demand exceeds supply
            Run(2, "idle");
            InsertRecipeInputs();
            machine.GetComponent<VanillaMachineProcessorComponent>().Update();
            Run(4, "processing");
            return trace.Lines;

            #region Internal

            void Run(int ticks, string phase)
            {
                for (var i = 0; i < ticks; i++)
                {
                    GameUpdater.UpdateOneTick();
                    trace.Record($"{phase}{i}.machine", machine);
                    trace.Record($"{phase}{i}.generator", generator);
                }
            }

            void InsertRecipeInputs()
            {
                var machineGuid = MasterHolder.BlockMaster.GetBlockMaster(ForUnitTestModBlockId.GearMachine).BlockGuid;
                var recipe = MasterHolder.MachineRecipesMaster.MachineRecipes.Data.First(r => r.BlockGuid == machineGuid);
                MachineRecipeSelectTestUtil.SelectRecipe(machine, recipe);
                var inventory = machine.GetComponent<VanillaMachineBlockInventoryComponent>();
                foreach (var inputItem in recipe.InputItems) inventory.InsertItem(ServerContext.ItemStackFactory.Create(inputItem.ItemGuid, inputItem.Count));
            }

            #endregion
        }

        public static IReadOnlyList<string> RebuildOnRemoveAndAdd()
        {
            var (generator, bigGear, smallGear) = GearCharacterizationWorlds.CreateGeneratorShaftGears(out _);
            var trace = new GearCharacterizationTrace();
            var world = ServerContext.WorldBlockDatastore;

            // 繋がった状態2tick → シャフト撤去で発電機から切れた2tick → 置き直して2tick
            // Two connected ticks, two ticks cut off from the generator after removing the shaft, two ticks after re-placing it
            Run(2, "connected");
            world.RemoveBlock(new Vector3Int(0, 0, 1), BlockRemoveReason.ManualRemove);
            Run(2, "removed");
            world.TryAddBlock(ForUnitTestModBlockId.Shaft, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            Run(2, "readded");
            return trace.Lines;

            #region Internal

            void Run(int ticks, string phase)
            {
                for (var i = 0; i < ticks; i++)
                {
                    GameUpdater.UpdateOneTick();
                    trace.Record($"{phase}{i}.generator", generator);
                    trace.Record($"{phase}{i}.bigGear", bigGear);
                    trace.Record($"{phase}{i}.smallGear", smallGear);
                }
            }

            #endregion
        }

        public static IReadOnlyList<string> LockedByRatioConflict()
        {
            var (generator, bigGear, smallGear) = GearCharacterizationWorlds.CreateGeneratorShaftGears(out var shaft);
            var trace = new GearCharacterizationTrace();
            GameUpdater.UpdateOneTick();
            trace.Record("free.smallGear", smallGear);

            // シャフト(原点と同じ回転数)と小歯車(2倍の回転数)を直結し、回転数の合わない輪を作る
            // Join the shaft (origin rpm) directly with the small gear (double rpm), closing a cycle whose rpm cannot agree
            GearCharacterizationWorlds.ForceConnectGear(shaft, smallGear);
            ServerContext.GetService<IGearNetworkDatastore>().MarkTopologyDirty();
            for (var i = 0; i < 2; i++)
            {
                GameUpdater.UpdateOneTick();
                trace.Record($"locked{i}.generator", generator);
                trace.Record($"locked{i}.bigGear", bigGear);
                trace.Record($"locked{i}.smallGear", smallGear);
            }
            return trace.Lines;
        }
    }
}
```

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization/GearCharacterizationWorlds.cs`（場面のファイルを200行以内に収めるため、世界の組み立てを分ける）:

```csharp
using System;
using System.Collections.Generic;
using Game.Block.Blocks.Gear;
using Game.Block.Component;
using Game.Block.Interface;
using Game.Block.Interface.Component;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using Mooresmaster.Model.BlocksModule;
using Mooresmaster.Model.GearConnectOptionModule;
using Mooresmaster.Model.GearModule;
using Server.Boot;
using Tests.Module.TestMod;
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 特性テストの場面が使う世界の組み立て。どれもサーバーを作り直してからブロックを置く
    // World setups used by the characterization scenarios; each rebuilds the server before placing blocks
    public static class GearCharacterizationWorlds
    {
        // 歯車機械(原点)と発電機(z+1)を置く。GearIdleDemandRecalcTest と同じ並び
        // Places a gear machine at the origin and a generator at z+1, the same layout as GearIdleDemandRecalcTest
        public static (IBlock machine, IBlock generator, float baseRpm, float fullTorque) CreateMachineWithGenerator()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;
            world.TryAddBlock(ForUnitTestModBlockId.GearMachine, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var machine);
            world.TryAddBlock(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var generator);
            var param = (GearMachineBlockParam)machine.BlockMasterElement.BlockParam;
            var baseRpm = param.GearConsumption.BaseRpm;
            var fullTorque = GearConsumptionCalculator.CalcRequiredTorque(param.GearConsumption, new RPM(baseRpm)).AsPrimitive();
            return (machine, generator, baseRpm, fullTorque);
        }

        // 発電機—シャフト—大歯車—小歯車。GearNetworkTest.SimpleGeneratorAndGearRpmTest と同じ並び
        // generator - shaft - big gear - small gear, the same layout as GearNetworkTest.SimpleGeneratorAndGearRpmTest
        public static (IBlock generator, IBlock bigGear, IBlock smallGear) CreateGeneratorShaftGears(out IBlock shaft)
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;
            world.TryAddBlock(ForUnitTestModBlockId.InfinityTorqueSimpleGearGenerator, new Vector3Int(0, 0, 0), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var generator);
            world.TryAddBlock(ForUnitTestModBlockId.Shaft, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out shaft);
            world.TryAddBlock(ForUnitTestModBlockId.BigGear, new Vector3Int(-1, -1, 2), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var bigGear);
            world.TryAddBlock(ForUnitTestModBlockId.Teeth10RequireTorqueTestGear, new Vector3Int(2, 0, 2), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var smallGear);
            return (generator, bigGear, smallGear);
        }

        // 2つの歯車のコネクタへ、噛み合い(反転)の接続を両方向に足す。GearNetworkTest.ForceConnectGear と同じ手順
        // Adds a meshing (reversing) connection to both gears' connectors in both directions, the same procedure as GearNetworkTest.ForceConnectGear
        public static void ForceConnectGear(IBlock gear1, IBlock gear2)
        {
            var gear1Connector = gear1.GetComponent<BlockConnectorComponent<IGearEnergyTransformer, GearContext>>();
            var gear1Transform = gear1.GetComponent<IGearEnergyTransformer>();
            var gear2Connector = gear2.GetComponent<BlockConnectorComponent<IGearEnergyTransformer, GearContext>>();
            var gear2Transform = gear2.GetComponent<IGearEnergyTransformer>();
            var gear1Info = new ConnectedInfo(CreateGearConnector(0), CreateGearConnector(1), gear1);
            var gear2Info = new ConnectedInfo(CreateGearConnector(0), CreateGearConnector(1), gear2);
            ((Dictionary<IGearEnergyTransformer, ConnectedInfo>)gear1Connector.ConnectedTargets).Add(gear2Transform, gear2Info);
            ((Dictionary<IGearEnergyTransformer, ConnectedInfo>)gear2Connector.ConnectedTargets).Add(gear1Transform, gear1Info);

            #region Internal

            GearConnectsElement CreateGearConnector(int index)
            {
                return new GearConnectsElement(index, Guid.NewGuid(), null, Vector3Int.zero, Array.Empty<Vector3Int>(), new GearConnectOption(true, null));
            }

            #endregion
        }
    }
}
```

（`RebuildOnRemoveAndAdd` の「removed」の区間で `GetAppliedNetwork` が発電機・歯車に対して失敗することは無い。撤去するのはシャフトだけで、記録対象の3つは網に残る。もし置き直した後の `TryAddBlock` が false を返す等で記録が取れない場合は、その実際の挙動を報告して止まる。場面を黙って変えない。）

- [ ] **Step 3: 今のコードで記録を取り、正解として固定する**

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization/GearCharacterizationGolden.cs` を、まず空の配列で作る:

```csharp
namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 2026-11-29 時点の本番コード(歯車網の計算を作り直す前)が出した記録。計算の載せ替え後も同じ記録になることを確かめる正解
    // The record produced by the production code as of 2026-11-29 (before the gear computation rewrite); the reference the rewritten computation must reproduce
    public static class GearCharacterizationGolden
    {
        public static readonly string[] GeneratorStartStop = { };
        public static readonly string[] ConsumerDemandChange = { };
        public static readonly string[] RebuildOnRemoveAndAdd = { };
        public static readonly string[] LockedByRatioConflict = { };
    }
}
```

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization/GearCharacterizationTest.cs`:

```csharp
using System.Collections.Generic;
using System.Linq;
using Game.Gear.Common;
using NUnit.Framework;
using UnityEngine;

namespace Tests.CombinedTest.Core.Gear.Characterization
{
    // 歯車網の計算を作り直しても、場面ごとの記録が作り直す前と同じであることを確かめる
    // Verifies each scenario's record stays the same as before the gear computation rewrite
    public class GearCharacterizationTest
    {
        [Test]
        public void 発電機の起動と停止の記録が変わらない()
        {
            Check("GeneratorStartStop", GearCharacterizationGolden.GeneratorStartStop, GearCharacterizationScenarios.GeneratorStartStop());
        }

        [Test]
        public void 消費側の要求変化と過負荷停止の記録が変わらない()
        {
            var lines = GearCharacterizationScenarios.ConsumerDemandChange();
            Check("ConsumerDemandChange", GearCharacterizationGolden.ConsumerDemandChange, lines);
            // 場面が狙いどおり過負荷停止まで進んでいること(正解の記録が空振りでないこと)
            // The scenario must actually reach the overload stop, so the reference is not a no-op record
            Assert.IsTrue(lines.Any(line => line.EndsWith(GearNetworkStopReason.OverRequirePower.ToString())), "overload stop reached");
        }

        [Test]
        public void 撤去と設置による再構築の記録が変わらない()
        {
            var lines = GearCharacterizationScenarios.RebuildOnRemoveAndAdd();
            Check("RebuildOnRemoveAndAdd", GearCharacterizationGolden.RebuildOnRemoveAndAdd, lines);
            Assert.IsTrue(lines.Any(line => line.EndsWith(GearNetworkStopReason.NoGenerator.ToString())), "gears cut off from the generator");
        }

        [Test]
        public void ロック停止の記録が変わらない()
        {
            var lines = GearCharacterizationScenarios.LockedByRatioConflict();
            Check("LockedByRatioConflict", GearCharacterizationGolden.LockedByRatioConflict, lines);
            Assert.IsTrue(lines.Any(line => line.EndsWith(GearNetworkStopReason.Rocked.ToString())), "locked");
        }

        // 記録をそのまま貼れる形でログへ出してから照合する
        // Logs the record in a paste-ready form, then compares
        private static void Check(string name, string[] golden, IReadOnlyList<string> actual)
        {
            Debug.Log($"[GearCharacterization] {name}\n" + string.Join("\n", actual.Select(line => $"            \"{line}\",")));
            GearCharacterizationTrace.AssertMatches(golden, actual);
        }
    }
}
```

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type class --filter-value "Tests.CombinedTest.Core.Gear.Characterization.GearCharacterizationTest"`
Expected: 4 件とも「trace line count」で FAIL（正解が空のため）。ここで止まらず次へ進む。

`uloop get-logs --project-path ./moorestech_client --log-type Log` で `[GearCharacterization] <場面名>` の4つのログを取り、それぞれの `"…",` の行を `GearCharacterizationGolden.cs` の対応する配列の `{ }` の中へ貼る（行の順序は変えない）。貼った後の件数の目安: `GeneratorStartStop` 14行、`ConsumerDemandChange` 12行、`RebuildOnRemoveAndAdd` 18行、`LockedByRatioConflict` 7行。

3つの `Assert.IsTrue(lines.Any(...))` のどれかが落ちた場合（場面が狙った停止理由に届いていない）は、正解を貼らずに、ログの記録を添えて報告して止まる。

- [ ] **Step 4: 正解を貼った状態でテストが通ることを確認する**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type class --filter-value "Tests.CombinedTest.Core.Gear.Characterization.GearCharacterizationTest"`
Expected: ErrorCount 0 / 4 件 PASS

続けて2回目を実行し、同じく 4 件 PASS になること（記録が実行ごとに揺れないこと）を確かめる。

- [ ] **Step 5: コミットする**

```bash
git add moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Characterization.meta
git commit -m "test(gear): 歯車網の計算を作り直す前の挙動を特性テストで固定する"
```

---

### Task 2: 歯車網の計算を、ワールドを持たない配列の計算として新設する

サーバーの今の計算（`GearNetwork.RunTick`・`GearRotationTraversalBuilder`・`GearNetworkPowerCalculator`）と同じ結果を出す計算を、配列だけで動く形で `Game.Gear/Simulation` に足す。あわせて、要求トルクの累乗（`Mathf.Pow`）を四則演算だけで組んだ自作の累乗関数に置き換える（ユーザー裁定 2026-11-29。サーバーとクライアントが別の実行形態でも同じ結果になるようにするため）。網の計算の載せ替えは Task 4 で、このタスクで既存の計算のうち変えるのは累乗の1か所だけ。

**Files:**
- Modify: `moorestech_server/Assets/Scripts/Game.Gear/Game.Gear.asmdef`（`references` に `"ClassLibrary"` を足す。累乗 `ClassLibrary.DeterministicMath` と、Task 3 のハッシュ `ClassLibrary.ElementHash` を使う）
- Create: `moorestech_server/Assets/Scripts/ClassLibrary/DeterministicMath.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/Gear/GearConsumptionCalculator.cs:12-20`
- Test: `moorestech_server/Assets/Scripts/Tests/UnitTest/ClassLibrary/DeterministicMathTest.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimConsumption.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimTorqueFormula.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimGearSpec.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimGraph.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimGraphBuilder.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimRotationTraversal.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimStepper.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearRotationReading.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/GearSimTestGraphs.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/GearSimStepperTest.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/GearSimRotationTraversalTest.cs`

**Interfaces:**
- Consumes: `Game.Gear.Tick.GearNetworkRuntimeState`（既存。`(bool isStopped, GearNetworkStopReason stopReason, float demandPower, float availablePower, float networkLoadRate, float originRpm)`）、`Game.Gear.Common.GearNetworkStopReason`・`GearRole`（既存）、`Mooresmaster.Model.GearConsumptionModule.GearConsumption`（自動生成。`BaseRpm`・`MinimumRpm`・`BaseTorque`・`TorqueExponentUnder`・`TorqueExponentOver` は `float`）
- Produces（名前空間は全て `Game.Gear.Simulation`）:
  - `readonly struct GearSimConsumption { bool IsEnabled; float BaseRpm, MinimumRpm, BaseTorque, TorqueExponentUnder, TorqueExponentOver; static readonly GearSimConsumption None; GearSimConsumption(bool isEnabled, float baseRpm, float minimumRpm, float baseTorque, float torqueExponentUnder, float torqueExponentOver); static GearSimConsumption FromMaster(GearConsumption consumption) }`
  - `static float ClassLibrary.DeterministicMath.Pow(float x, float exponent)`（四則演算・比較・整数演算だけ。`Math.Pow`・`Math.Exp`・`Math.Log`・`Mathf.*`・`System.MathF` を呼ばない）
  - `static float GearSimTorqueFormula.CalcRequiredTorque(in GearSimConsumption consumption, float rpm)`・`static float GearSimTorqueFormula.CalcConsumerTorque(in GearSimConsumption consumption, float rpm, float torqueRequestRate)`（要求トルク×要求倍率。網の計算・歯車の読み出し・サーバーの歯車コンポーネントが共通で呼ぶ）
  - `readonly struct GearSimGearSpec { int BlockInstanceId; bool HasTeeth; int TeethCount; bool IsGenerator; bool GenerateIsClockwise; GearSimConsumption Consumption; float TorqueRequestRate; float GenerateRpm; float GenerateTorque; }`（同じ順の9引数コンストラクタ）
  - `readonly struct GearRotationReading { bool IsClockwise; float CurrentRpm; float CurrentTorque; GearRole Role; GearRotationReading(bool isClockwise, float currentRpm, float currentTorque, GearRole role); static readonly GearRotationReading Stopped }`
  - `sealed class GearSimGraph`（公開する配列は下のコードのとおり）と `bool TryGetGearIndex(int blockInstanceId, out int gearIndex)`・`bool TryResolveRotation(int gearIndex, out float rpm, out bool isClockwise)`・`GearRotationReading ReadGear(int gearIndex)`・`GearNetworkInfo ReadNetworkInfo(int networkIndex)`・`static GearSimGraph CreateEmpty()`。網の原点は「有無」（`bool[] NetworkHasOrigin`）と「歯車番号」（`int[] NetworkOriginGears`。無いときは 0 で意味を持たない）の2列で持ち、番号の -1 で「無し」を表さない
  - `static GearSimGraph GearSimGraphBuilder.Build(GearSimGearSpec[] gears, int[] connectionStarts, int[] connectionTargets, bool[] connectionIsReverse)`
  - `static void GearSimStepper.Step(GearSimGraph graph)`
  - `public static class GearSimRotationTraversal`: `static void Rebuild(GearSimGraph graph, int networkIndex, int originGear)`・`static void Clear(GearSimGraph graph, int networkIndex)`（`Game.Gear` には `InternalsVisibleTo` が無く、単体テストと複製の組み立てが呼ぶので public）

**並びの約束（サーバーと複製で同じ結果にする根拠）:**
- 歯車は `BlockInstanceId` 昇順に並べ、その添字を歯車番号とする。
- 接続は歯車ごとにまとめた列（`ConnectionStarts[g]` 〜 `ConnectionStarts[g+1]`）。歯車ごとの中は「接続先の歯車番号の昇順、同じ接続先なら反転しない接続が先」。
- 網は「まだどの網にも入っていない歯車を番号の小さい順に起点にして、接続を幅優先でたどる」順に番号を振る（今の `GearConnectedComponentFinder` と同じ）。網の中の歯車は番号昇順。
- 回転比の探索は、原点の発電機から接続の並び順に深さ優先（今の `GearRotationTraversalBuilder` の再帰と同じ訪問順を、明示的なスタックで行う）。

- [ ] **Step 1: asmdef に参照を足す**

`moorestech_server/Assets/Scripts/Game.Gear/Game.Gear.asmdef` の `references` を次にする（他の行は変えない）:

```json
  "references": [
    "Core.Update",
    "Game.Block.Interface",
    "UniRx",
    "MessagePack.Annotations",
    "Game.World.Interface",
    "Core.Master",
    "ClassLibrary"
  ],
```

- [ ] **Step 1a: 四則演算だけで組んだ累乗関数を書く**

置き場所は `ClassLibrary`（asmdef が何も参照しない共有ライブラリ。`ElementHash` と同じく、歯車に限らない決定論の部品を置く場所。`Game.Gear` と `Game.Block` の両方から参照できる）。

`moorestech_server/Assets/Scripts/ClassLibrary/DeterministicMath.cs`:

```csharp
using System;

namespace ClassLibrary
{
    // 四則演算・比較・整数演算だけで組んだ数値計算。実行環境の数学ライブラリ(Math.Pow 等)を呼ばないので、サーバーとクライアントが別の実行形態でも同じビット列になる
    // Numeric routines built only from the four arithmetic operations, comparisons and integer operations; no platform math library (Math.Pow etc.) is called, so server and client produce the same bits across runtimes
    // 反復回数は入力によらず固定(収束判定で打ち切らない)。計算は double で行い、最後に float へ丸める
    // Iteration counts are fixed regardless of input (no convergence cut-off); the computation runs in double and rounds to float at the end
    public static class DeterministicMath
    {
        private const double Ln2 = 0.6931471805599453;
        private const double Sqrt2 = 1.4142135623730951;
        private const int LogSeriesTerms = 14;
        private const int ExpSeriesTerms = 20;

        // x の exponent 乗。x が 0 以下または NaN のときは 0(ただし exponent が 0 なら 1)、x が正の無限大のときは exponent が正なら無限大・負なら 0
        // x to the power exponent; 0 for x at or below zero or NaN (but 1 when exponent is 0), and for positive infinity: infinity when exponent is positive, 0 when negative
        public static float Pow(float x, float exponent)
        {
            if (exponent == 0f) return 1f;
            if (!(0f < x)) return 0f;
            if (float.IsPositiveInfinity(x)) return 0f < exponent ? float.PositiveInfinity : 0f;
            if (exponent == 1f) return x;
            if (x == 1f) return 1f;
            return (float)Exp(exponent * Log(x));
        }

        // 自然対数。x = m × 2^k (m は √2/2 から √2) に分け、ln(m) を 2·atanh((m-1)/(m+1)) の級数で出す
        // Natural logarithm: split x = m × 2^k with m between √2/2 and √2, and get ln(m) from the series of 2·atanh((m-1)/(m+1))
        private static double Log(double x)
        {
            // 正の有限の float は double では必ず正規化数なので、指数部と仮数部をビットから直接取り出せる
            // A positive finite float is always a normal double, so exponent and mantissa come straight from the bits
            var bits = BitConverter.DoubleToInt64Bits(x);
            var k = (int)((bits >> 52) & 0x7FF) - 1023;
            var m = BitConverter.Int64BitsToDouble((bits & 0x000FFFFFFFFFFFFFL) | 0x3FF0000000000000L);
            if (Sqrt2 < m)
            {
                m /= 2.0;
                k++;
            }

            var t = (m - 1.0) / (m + 1.0);
            var t2 = t * t;
            var sum = 0.0;
            for (var i = LogSeriesTerms - 1; 0 <= i; i--) sum = sum * t2 + 1.0 / (2 * i + 1);
            return k * Ln2 + 2.0 * t * sum;
        }

        // 指数関数。y = n·ln2 + r (|r| は ln2/2 以下) に分け、e^r をテイラー級数で出してから 2^n を掛ける
        // Exponential: split y = n·ln2 + r with |r| at most ln2/2, get e^r from its Taylor series, then multiply by 2^n
        private static double Exp(double y)
        {
            // float に収まらない範囲は級数を回さずに答える
            // Outside what a float can hold, answer without running the series
            if (200.0 < y) return double.PositiveInfinity;
            if (y < -200.0) return 0.0;

            var q = y / Ln2;
            var n = (long)(q < 0.0 ? q - 0.5 : q + 0.5);
            var r = y - n * Ln2;
            var sum = 1.0;
            for (var i = ExpSeriesTerms; 1 <= i; i--) sum = 1.0 + sum * r / i;

            // 2^n は指数部のビットを直接組んで作る。n を半分ずつ2回に分けて掛け、途中の値が double の範囲を出ないようにする
            // 2^n is built straight from exponent bits; n is applied in two halves so no intermediate leaves the double range
            var half = n / 2;
            return sum * PowerOfTwo(half) * PowerOfTwo(n - half);
        }

        private static double PowerOfTwo(long exponent)
        {
            return BitConverter.Int64BitsToDouble((exponent + 1023) << 52);
        }
    }
}
```

（`e^200` は約 7.2e86 で float の最大値 3.4e38 を超え、`e^-200` は float の最小の正の値 1.4e-45 より小さい。`|y| ≤ 200` のとき `n` は ±289 以内で、`PowerOfTwo` に渡る値は ±145 以内。）

`moorestech_server/Assets/Scripts/Tests/UnitTest/ClassLibrary/DeterministicMathTest.cs`:

```csharp
using System;
using ClassLibrary;
using NUnit.Framework;
using UnityEngine;

namespace Tests.UnitTest.ClassLibrary
{
    // 自作の累乗が Math.Pow と十分近く、結果のビット列が変わらないことを確かめる(ADR 0109)
    // Verifies the hand-built power stays close to Math.Pow and that its result bits never change (ADR 0109)
    public class DeterministicMathTest
    {
        private static readonly float[] Bases = { 0.1f, 0.25f, 0.5f, 0.75f, 1f, 1.5f, 2f, 3f, 10f };
        private static readonly float[] Exponents = { 0.5f, 1f, 1.585f, 2f, 3f };

        // 初回実行で得たビット列を貼って固定する(Step 1b)。並びは Bases の外側ループ × Exponents の内側ループ
        // Pinned from the bits obtained on the first run (Step 1b); ordered by the outer loop over Bases and the inner loop over Exponents
        private static readonly int[] ExpectedBits = { };

        [Test]
        public void 代表入力でMathPowとの相対誤差が百万分の1以下()
        {
            foreach (var x in Bases)
            foreach (var exponent in Exponents)
            {
                var expected = Math.Pow(x, exponent);
                var actual = DeterministicMath.Pow(x, exponent);
                Assert.LessOrEqual(Math.Abs(actual - expected) / expected, 1e-6, $"pow({x}, {exponent}) = {actual}, Math.Pow = {expected}");
            }
        }

        [Test]
        public void 結果のビット列が固定した値と同じ()
        {
            var actualBits = new int[Bases.Length * Exponents.Length];
            var index = 0;
            foreach (var x in Bases)
            foreach (var exponent in Exponents) actualBits[index++] = BitConverter.SingleToInt32Bits(DeterministicMath.Pow(x, exponent));

            Debug.Log("[DeterministicMath] ExpectedBits = { " + string.Join(", ", actualBits) + " };");
            CollectionAssert.AreEqual(ExpectedBits, actualBits);
        }

        [Test]
        public void 底が1または指数が1なら入力そのものを返す()
        {
            foreach (var exponent in Exponents) Assert.AreEqual(1f, DeterministicMath.Pow(1f, exponent));
            foreach (var x in Bases) Assert.AreEqual(x, DeterministicMath.Pow(x, 1f));
            Assert.AreEqual(1f, DeterministicMath.Pow(7.5f, 0f));
        }

        [Test]
        public void 底が大きいほど結果が大きく指数が大きいほど1より大きい底では結果が大きい()
        {
            // 底についての単調性(指数は正)
            // Monotonic in the base (positive exponent)
            foreach (var exponent in Exponents)
            {
                for (var i = 1; i < Bases.Length; i++) Assert.Less(DeterministicMath.Pow(Bases[i - 1], exponent), DeterministicMath.Pow(Bases[i], exponent), $"base {Bases[i - 1]} → {Bases[i]} at exponent {exponent}");
            }

            // 指数についての単調性(底が1より大きければ増え、1より小さければ減る)
            // Monotonic in the exponent (increasing for a base above 1, decreasing below 1)
            for (var i = 1; i < Exponents.Length; i++)
            {
                Assert.Less(DeterministicMath.Pow(2f, Exponents[i - 1]), DeterministicMath.Pow(2f, Exponents[i]));
                Assert.Greater(DeterministicMath.Pow(0.5f, Exponents[i - 1]), DeterministicMath.Pow(0.5f, Exponents[i]));
            }
        }

        [Test]
        public void ゼロ以下の底は0を返し細かい刻みでも単調()
        {
            Assert.AreEqual(0f, DeterministicMath.Pow(0f, 2f));
            Assert.AreEqual(0f, DeterministicMath.Pow(-1f, 1.585f));

            // 歯車が実際に通る範囲(回転数比 0〜4)を細かく刻み、逆転が無いことを確かめる
            // Step finely through the range gears actually pass (rpm ratio 0 to 4) and check there is no inversion
            var previous = 0f;
            for (var i = 1; i <= 4000; i++)
            {
                var current = DeterministicMath.Pow(i / 1000f, 1.585f);
                Assert.GreaterOrEqual(current, previous, $"x = {i / 1000f}");
                previous = current;
            }
        }
    }
}
```

- [ ] **Step 1b: 累乗のテストを回し、ビット列を固定する**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type class --filter-value "Tests.UnitTest.ClassLibrary.DeterministicMathTest"`
Expected: 4 件 PASS、`結果のビット列が固定した値と同じ` だけ FAIL（`ExpectedBits` が空のため）。

`uloop get-logs --project-path ./moorestech_client --log-type Log` で `[DeterministicMath] ExpectedBits = { … };` の行を取り、`DeterministicMathTest.cs` の `ExpectedBits` の初期化子へ貼る（45個の整数）。**貼る値は実装者が初回実行で得た値である**（この計画は値を先に書かない。貼った後は、この値が変わること＝累乗の結果が変わることを意味する）。もう一度実行して 5 件 PASS を確かめる。相対誤差のテストが落ちた場合は、級数の項数（`LogSeriesTerms`・`ExpSeriesTerms`）を増やさず、実装の誤りを直す（項数は精度に対して十分に取ってある）。

- [ ] **Step 2: 消費の係数と要求トルクの式を書く**

`moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimConsumption.cs`:

```csharp
using Mooresmaster.Model.GearConsumptionModule;

namespace Game.Gear.Simulation
{
    // 要求トルクの式の係数。歯車網の計算と全量の送受信が同じ値を使う
    // Coefficients of the required-torque formula, shared by the gear simulation and the full-state wire form
    public readonly struct GearSimConsumption
    {
        // 消費しない歯車(発電機・消費設定の無いシャフト)
        // A gear that consumes nothing (generators and shafts without a consumption setting)
        public static readonly GearSimConsumption None = new(false, 0f, 0f, 0f, 0f, 0f);

        public readonly bool IsEnabled;
        public readonly float BaseRpm;
        public readonly float MinimumRpm;
        public readonly float BaseTorque;
        public readonly float TorqueExponentUnder;
        public readonly float TorqueExponentOver;

        public GearSimConsumption(bool isEnabled, float baseRpm, float minimumRpm, float baseTorque, float torqueExponentUnder, float torqueExponentOver)
        {
            IsEnabled = isEnabled;
            BaseRpm = baseRpm;
            MinimumRpm = minimumRpm;
            BaseTorque = baseTorque;
            TorqueExponentUnder = torqueExponentUnder;
            TorqueExponentOver = torqueExponentOver;
        }

        // マスタの消費設定から係数を写す。発電側は消費設定を持たない(null)ので None になる
        // Copies the coefficients from the master consumption; generators carry none (null) and map to None
        public static GearSimConsumption FromMaster(GearConsumption consumption)
        {
            if (consumption == null) return None;
            return new GearSimConsumption(true, consumption.BaseRpm, consumption.MinimumRpm, consumption.BaseTorque, consumption.TorqueExponentUnder, consumption.TorqueExponentOver);
        }
    }
}
```

`moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimTorqueFormula.cs`:

```csharp
using ClassLibrary;

namespace Game.Gear.Simulation
{
    // 回転数から要求トルクを出す式。サーバーの歯車コンポーネントとクライアントの複製が同じ関数を呼ぶ
    // The formula from rpm to required torque; the server's gear components and the client replica call this same function
    public static class GearSimTorqueFormula
    {
        // 要求倍率は掛けない素の要求トルク。倍率は呼び手が掛ける
        // The bare required torque without the request rate; the caller multiplies the rate
        public static float CalcRequiredTorque(in GearSimConsumption consumption, float rpm)
        {
            if (!consumption.IsEnabled) return 0f;
            if (rpm < consumption.MinimumRpm) return 0f;
            if (consumption.BaseRpm <= 0f) return 0f;

            var x = rpm / consumption.BaseRpm;
            var exp = x <= 1f ? consumption.TorqueExponentUnder : consumption.TorqueExponentOver;
            // 累乗は実行環境の数学ライブラリでなく自作の関数で出す(サーバーとクライアントで同じビット列にするため)
            // The power comes from the hand-built function, not the platform math library, so server and client get the same bits
            return consumption.BaseTorque * DeterministicMath.Pow(x, exp);
        }

        // 消費側の歯車が今の回転数で要求するトルク(要求倍率込み)。網の計算・歯車の読み出し・サーバーの歯車コンポーネントが共通で呼ぶ
        // The torque a consumer gear requires at its rpm, including the request rate; shared by the network computation, the gear readout and the server's gear components
        public static float CalcConsumerTorque(in GearSimConsumption consumption, float rpm, float torqueRequestRate)
        {
            return CalcRequiredTorque(consumption, rpm) * torqueRequestRate;
        }
    }
}
```

（`GearConsumptionCalculator.CalcRequiredTorque` と同じ分岐・同じ演算順で、`Mathf.Pow` だけを `DeterministicMath.Pow` に替えたもの。`FromMaster` の5つの値が `float` でなくコンパイルが通らない場合は、生成コードの型をそのまま報告して止まる。キャストを足して通さない。）

`Game.Block/Blocks/Gear/GearConsumptionCalculator.cs` の `CalcRequiredTorque` を、この式を呼ぶ形にする（式を1か所にする。`using Game.Gear.Simulation;` を足し、不要になった `using UnityEngine;` は `CalcOperatingRate` が `Mathf.Min` を使っているので残す）:

```csharp
        public static Torque CalcRequiredTorque(GearConsumption consumption, RPM currentRpm)
        {
            return new Torque(GearSimTorqueFormula.CalcRequiredTorque(GearSimConsumption.FromMaster(consumption), currentRpm.AsPrimitive()));
        }
```

これで本番の要求トルクが自作の累乗を通る。結果は `Mathf.Pow` と最下位の桁だけ違いうる（double で計算して float へ丸めるので、ほとんどの入力で同じビット列になる）。Task 1 の特性テストは数値に相対 1e-4 の許容差を置いているので、この差は吸収される（Step 11 で確かめる）。

- [ ] **Step 3: 歯車1つの形と、歯車1つの読み出し値を書く**

`moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimGearSpec.cs`:

```csharp
namespace Game.Gear.Simulation
{
    // 歯車1つの、再構築まで変わらない形と、その時点の外部入力(要求倍率・発電の回転数とトルク)
    // One gear's shape, fixed until a rebuild, plus its external inputs at that moment (request rate, generated rpm and torque)
    public readonly struct GearSimGearSpec
    {
        public readonly int BlockInstanceId;
        public readonly bool HasTeeth;
        public readonly int TeethCount;
        public readonly bool IsGenerator;
        public readonly bool GenerateIsClockwise;
        public readonly GearSimConsumption Consumption;
        public readonly float TorqueRequestRate;
        public readonly float GenerateRpm;
        public readonly float GenerateTorque;

        public GearSimGearSpec(int blockInstanceId, bool hasTeeth, int teethCount, bool isGenerator, bool generateIsClockwise, GearSimConsumption consumption, float torqueRequestRate, float generateRpm, float generateTorque)
        {
            BlockInstanceId = blockInstanceId;
            HasTeeth = hasTeeth;
            TeethCount = teethCount;
            IsGenerator = isGenerator;
            GenerateIsClockwise = generateIsClockwise;
            Consumption = consumption;
            TorqueRequestRate = torqueRequestRate;
            GenerateRpm = generateRpm;
            GenerateTorque = generateTorque;
        }
    }
}
```

`moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearRotationReading.cs`:

```csharp
using Game.Gear.Common;

namespace Game.Gear.Simulation
{
    // 歯車1つの今の回転(向き・回転数・トルク)と役割。クライアントの回転表示とUIが複製から読む
    // One gear's current rotation (direction, rpm, torque) and role; the client's rotation display and UI read it from the replica
    public readonly struct GearRotationReading
    {
        // 網に入る前・複製が届く前の歯車の値
        // The value of a gear before it joins a network or before the replica arrives
        public static readonly GearRotationReading Stopped = new(true, 0f, 0f, GearRole.Consumer);

        public readonly bool IsClockwise;
        public readonly float CurrentRpm;
        public readonly float CurrentTorque;
        public readonly GearRole Role;

        public GearRotationReading(bool isClockwise, float currentRpm, float currentTorque, GearRole role)
        {
            IsClockwise = isClockwise;
            CurrentRpm = currentRpm;
            CurrentTorque = currentTorque;
            Role = role;
        }
    }
}
```

- [ ] **Step 4: 配列の入れ物 `GearSimGraph` を書く**

`moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimGraph.cs`:

```csharp
using System;
using System.Collections.Generic;
using Game.Gear.Common;
using Game.Gear.Tick;

namespace Game.Gear.Simulation
{
    // ワールドを持たない歯車網の全体。歯車・接続・網を配列で持ち、サーバーとクライアントの複製が同じ型を使う
    // The whole gear world without a world reference: gears, connections and networks as arrays, the same type on the server and in the client replica
    // 歯車はBlockInstanceId昇順。再構築のたびに丸ごと作り直し、tick中に配列の長さは変わらない
    // Gears are in ascending BlockInstanceId order; the whole object is rebuilt per topology rebuild and no array changes length during ticks
    public sealed class GearSimGraph
    {
        // 歯車の形(再構築まで不変)
        // Gear shapes, fixed until a rebuild
        public readonly int[] GearBlockInstanceIds;
        public readonly bool[] GearHasTeeth;
        public readonly int[] GearTeethCounts;
        public readonly bool[] GearIsGenerator;
        public readonly bool[] GearGenerateIsClockwise;
        public readonly GearSimConsumption[] GearConsumptions;
        public readonly int[] GearNetworkIndices;

        // 外部入力(差分で書き換わる)
        // External inputs, rewritten by diffs
        public readonly float[] GearTorqueRequestRates;
        public readonly float[] GearGenerateRpms;
        public readonly float[] GearGenerateTorques;

        // 接続。歯車gの接続は ConnectionStarts[g] から ConnectionStarts[g+1] の手前まで
        // Connections; gear g owns the range from ConnectionStarts[g] up to ConnectionStarts[g+1]
        public readonly int[] ConnectionStarts;
        public readonly int[] ConnectionTargets;
        public readonly bool[] ConnectionIsReverse;

        // 網。網nの歯車は NetworkGears の NetworkGearStarts[n] から NetworkGearStarts[n+1] の手前まで(番号昇順)
        // Networks; network n owns NetworkGears from NetworkGearStarts[n] up to NetworkGearStarts[n+1], in ascending gear index
        public readonly int[] NetworkGearStarts;
        public readonly int[] NetworkGears;
        public readonly bool[] NetworkDirty;
        public readonly GearNetworkRuntimeState[] NetworkStates;

        // 回転比の探索結果。原点を持たない網(NetworkHasOrigin が false)は探索結果を持たず、NetworkOriginGears の値は意味を持たない(0)
        // Rotation traversal results; a network without an origin (NetworkHasOrigin false) holds none and its NetworkOriginGears value is meaningless (0)
        public readonly bool[] NetworkHasOrigin;
        public readonly int[] NetworkOriginGears;
        public readonly bool[] NetworkHasDirectionConflict;
        public readonly int[] NetworkConflictStarts;
        public readonly int[] NetworkConflictCounts;
        public readonly float[] RatioConflicts;
        public readonly bool[] GearHasRotation;
        public readonly float[] GearSignedRatios;

        // 探索用のスタック。毎tickの確保を避けるため網と一緒に持つ
        // Traversal stacks kept with the graph so no tick allocates
        internal readonly int[] TraversalStackGears;
        internal readonly int[] TraversalStackCursors;

        private readonly Dictionary<int, int> _gearIndexByBlockInstanceId;

        public int GearCount => GearBlockInstanceIds.Length;
        public int NetworkCount => NetworkDirty.Length;

        internal GearSimGraph(GearSimGearSpec[] gears, int[] connectionStarts, int[] connectionTargets, bool[] connectionIsReverse, int[] gearNetworkIndices, int[] networkGearStarts, int[] networkGears, int[] networkConflictStarts)
        {
            var gearCount = gears.Length;
            var networkCount = networkGearStarts.Length - 1;
            GearBlockInstanceIds = new int[gearCount];
            GearHasTeeth = new bool[gearCount];
            GearTeethCounts = new int[gearCount];
            GearIsGenerator = new bool[gearCount];
            GearGenerateIsClockwise = new bool[gearCount];
            GearConsumptions = new GearSimConsumption[gearCount];
            GearTorqueRequestRates = new float[gearCount];
            GearGenerateRpms = new float[gearCount];
            GearGenerateTorques = new float[gearCount];
            GearHasRotation = new bool[gearCount];
            GearSignedRatios = new float[gearCount];
            TraversalStackGears = new int[gearCount];
            TraversalStackCursors = new int[gearCount];
            _gearIndexByBlockInstanceId = new Dictionary<int, int>(gearCount);
            for (var i = 0; i < gearCount; i++)
            {
                GearBlockInstanceIds[i] = gears[i].BlockInstanceId;
                GearHasTeeth[i] = gears[i].HasTeeth;
                GearTeethCounts[i] = gears[i].TeethCount;
                GearIsGenerator[i] = gears[i].IsGenerator;
                GearGenerateIsClockwise[i] = gears[i].GenerateIsClockwise;
                GearConsumptions[i] = gears[i].Consumption;
                GearTorqueRequestRates[i] = gears[i].TorqueRequestRate;
                GearGenerateRpms[i] = gears[i].GenerateRpm;
                GearGenerateTorques[i] = gears[i].GenerateTorque;
                _gearIndexByBlockInstanceId.Add(gears[i].BlockInstanceId, i);
            }

            ConnectionStarts = connectionStarts;
            ConnectionTargets = connectionTargets;
            ConnectionIsReverse = connectionIsReverse;
            GearNetworkIndices = gearNetworkIndices;
            NetworkGearStarts = networkGearStarts;
            NetworkGears = networkGears;
            NetworkConflictStarts = networkConflictStarts;
            NetworkConflictCounts = new int[networkCount];
            RatioConflicts = new float[connectionTargets.Length];
            NetworkStates = new GearNetworkRuntimeState[networkCount];
            NetworkHasDirectionConflict = new bool[networkCount];
            NetworkDirty = new bool[networkCount];
            NetworkHasOrigin = new bool[networkCount];
            NetworkOriginGears = new int[networkCount];

            // 作りたての網は全て「未計算・原点なし」。最初のStepが全部を計算する
            // A fresh graph has every network uncomputed with no origin; the first Step computes them all
            for (var n = 0; n < networkCount; n++) NetworkDirty[n] = true;
        }

        public static GearSimGraph CreateEmpty()
        {
            return GearSimGraphBuilder.Build(Array.Empty<GearSimGearSpec>(), new[] { 0 }, Array.Empty<int>(), Array.Empty<bool>());
        }

        public bool TryGetGearIndex(int blockInstanceId, out int gearIndex)
        {
            return _gearIndexByBlockInstanceId.TryGetValue(blockInstanceId, out gearIndex);
        }

        // 符号付きの回転比と、Stepで確定した原点の回転数から、歯車の回転数と向きを出す。停止中は回転数0(向きは保つ)
        // Derives a gear's rpm and direction from its signed ratio and the origin rpm settled at Step; rpm is 0 while stopped (direction kept)
        // 未計算・原点なし・探索が届かなかった歯車は false(回転数0・時計回り)
        // Returns false (rpm 0, clockwise) for an uncomputed network, a network without an origin, or a gear the traversal never reached
        public bool TryResolveRotation(int gearIndex, out float rpm, out bool isClockwise)
        {
            rpm = 0f;
            isClockwise = true;
            var networkIndex = GearNetworkIndices[gearIndex];
            if (!NetworkHasOrigin[networkIndex]) return false;
            if (!GearHasRotation[gearIndex]) return false;

            var ratio = GearSignedRatios[gearIndex];
            var originClockwise = GearGenerateIsClockwise[NetworkOriginGears[networkIndex]];
            isClockwise = ratio >= 0f ? originClockwise : !originClockwise;
            var state = NetworkStates[networkIndex];
            rpm = state.IsStopped ? 0f : Math.Abs(ratio) * state.OriginRpm;
            return true;
        }

        // 回転数・向き・トルク・役割をまとめて読む。発電機は発電トルク、消費側は今の回転数での要求トルク(倍率込み)
        // Reads rpm, direction, torque and role together: a generator reports generated torque, a consumer the required torque at its rpm including the request rate
        public GearRotationReading ReadGear(int gearIndex)
        {
            var role = GearIsGenerator[gearIndex] ? GearRole.Generator : GearRole.Consumer;
            if (!TryResolveRotation(gearIndex, out var rpm, out var isClockwise)) return new GearRotationReading(isClockwise, 0f, 0f, role);
            if (rpm <= 0f) return new GearRotationReading(isClockwise, rpm, 0f, role);

            var torque = GearIsGenerator[gearIndex]
                ? GearGenerateTorques[gearIndex]
                : GearSimTorqueFormula.CalcConsumerTorque(GearConsumptions[gearIndex], rpm, GearTorqueRequestRates[gearIndex]);
            return new GearRotationReading(isClockwise, rpm, torque, role);
        }

        // 網の集計(需要・供給・負荷率・停止理由)。サーバーの網の読み口とクライアントのUIが同じ組み立てを使う
        // The network aggregate (demand, supply, load rate, stop reason); the server's network view and the client UI share this assembly
        public GearNetworkInfo ReadNetworkInfo(int networkIndex)
        {
            var state = NetworkStates[networkIndex];
            return new GearNetworkInfo(state.DemandPower, state.AvailablePower, state.NetworkLoadRate, state.StopReason);
        }
    }
}
```

- [ ] **Step 5: 配列から網を作る `GearSimGraphBuilder` を書く**

`moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimGraphBuilder.cs`:

```csharp
using System;
using System.Collections.Generic;

namespace Game.Gear.Simulation
{
    // 歯車の列と接続の列から網(連結成分)を作る。サーバーの再構築と、クライアントの全量からの組み立てが同じ関数を通る
    // Builds networks (connected components) from the gear and connection columns; the server rebuild and the client's full-state assembly go through this same function
    public static class GearSimGraphBuilder
    {
        // gears は BlockInstanceId 昇順、接続は歯車ごとに接続先の番号昇順であること(呼び手の責務)
        // gears must be in ascending BlockInstanceId order and each gear's connections in ascending target index (the caller's duty)
        public static GearSimGraph Build(GearSimGearSpec[] gears, int[] connectionStarts, int[] connectionTargets, bool[] connectionIsReverse)
        {
            var gearCount = gears.Length;
            var gearNetworkIndices = new int[gearCount];
            for (var i = 0; i < gearCount; i++) gearNetworkIndices[i] = -1;

            // 未所属の歯車を番号の小さい順に起点にし、接続を幅優先でたどって1つの網にする
            // Seed from unassigned gears in ascending index and walk connections breadth-first into one network
            var networkGears = new int[gearCount];
            var networkGearStarts = new List<int>();
            var queue = new int[gearCount];
            var written = 0;
            for (var seed = 0; seed < gearCount; seed++)
            {
                if (0 <= gearNetworkIndices[seed]) continue;
                var networkIndex = networkGearStarts.Count;
                networkGearStarts.Add(written);
                var head = 0;
                var tail = 0;
                queue[tail++] = seed;
                gearNetworkIndices[seed] = networkIndex;
                while (head < tail)
                {
                    var current = queue[head++];
                    for (var c = connectionStarts[current]; c < connectionStarts[current + 1]; c++)
                    {
                        var target = connectionTargets[c];
                        if (0 <= gearNetworkIndices[target]) continue;
                        gearNetworkIndices[target] = networkIndex;
                        queue[tail++] = target;
                    }
                }

                // 網の中の並びは到達順でなく番号昇順にする(需要の合算順を履歴から切り離す)
                // Members are stored in ascending index, not visit order, detaching the demand summation order from history
                Array.Sort(queue, 0, tail);
                Array.Copy(queue, 0, networkGears, written, tail);
                written += tail;
            }
            networkGearStarts.Add(written);

            // 比の食い違いの置き場は、網が持つ接続の本数ぶんを網ごとに連続で割り当てる(探索は接続1本につき高々1件しか記録しない)
            // Ratio-conflict storage is one contiguous range per network sized by its connection count (the traversal records at most one per connection)
            var networkCount = networkGearStarts.Count - 1;
            var networkConflictStarts = new int[networkCount];
            var conflictOffset = 0;
            for (var n = 0; n < networkCount; n++)
            {
                networkConflictStarts[n] = conflictOffset;
                for (var m = networkGearStarts[n]; m < networkGearStarts[n + 1]; m++)
                {
                    var gear = networkGears[m];
                    conflictOffset += connectionStarts[gear + 1] - connectionStarts[gear];
                }
            }

            return new GearSimGraph(gears, connectionStarts, connectionTargets, connectionIsReverse, gearNetworkIndices, networkGearStarts.ToArray(), networkGears, networkConflictStarts);
        }
    }
}
```

- [ ] **Step 6: 回転比の探索 `GearSimRotationTraversal` を書く**

`moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimRotationTraversal.cs`:

```csharp
using System;

namespace Game.Gear.Simulation
{
    // 原点の発電機から接続をたどり、各歯車の符号付き回転比と、輪になった所の食い違いを網の配列へ書く
    // Walks connections from the origin generator, writing each gear's signed ratio and the conflicts found at cycle closures into the graph arrays
    // 結果は網の形と原点だけで決まる(入力の値に依らない)ので、複製は全量の「原点の歯車番号」から同じ結果を作り直せる
    // The result depends only on the topology and the origin (never on input values), so a replica rebuilds the same result from the full state's origin gear index
    public static class GearSimRotationTraversal
    {
        public static void Rebuild(GearSimGraph graph, int networkIndex, int originGear)
        {
            Clear(graph, networkIndex);
            graph.NetworkHasOrigin[networkIndex] = true;
            graph.NetworkOriginGears[networkIndex] = originGear;
            var originClockwise = graph.GearGenerateIsClockwise[originGear];
            var conflictStart = graph.NetworkConflictStarts[networkIndex];

            // 原点は比 +1。再帰の代わりに(歯車, 次に見る接続)のスタックで深さ優先にたどる
            // The origin has ratio +1; a stack of (gear, next connection) walks depth-first in place of recursion
            graph.GearHasRotation[originGear] = true;
            graph.GearSignedRatios[originGear] = 1f;
            var stackGears = graph.TraversalStackGears;
            var stackCursors = graph.TraversalStackCursors;
            stackGears[0] = originGear;
            stackCursors[0] = graph.ConnectionStarts[originGear];
            var depth = 1;
            var hasDirectionConflict = false;
            while (0 < depth)
            {
                var source = stackGears[depth - 1];
                var cursor = stackCursors[depth - 1];
                if (cursor == graph.ConnectionStarts[source + 1])
                {
                    depth--;
                    continue;
                }
                stackCursors[depth - 1] = cursor + 1;

                // 別の網の歯車へ出ていく接続はたどらない(一方向だけの接続があると、別の網の歯車の回転比を上書きしてしまうため)
                // A connection leaving the network is not followed (with a one-way connection it would overwrite the ratio of a gear in another network)
                var target = graph.ConnectionTargets[cursor];
                if (graph.GearNetworkIndices[target] != networkIndex) continue;

                // 噛み合いは符号を反転し、歯のある歯車どうしなら歯数比で大きさも変える
                // A meshing connection flips the sign, and between toothed gears also scales the magnitude by the teeth ratio
                var sourceRatio = graph.GearSignedRatios[source];
                float signedRatio;
                if (graph.ConnectionIsReverse[cursor])
                {
                    var magnitudeRatio = graph.GearHasTeeth[target] && graph.GearHasTeeth[source]
                        ? (float)graph.GearTeethCounts[source] / graph.GearTeethCounts[target]
                        : 1f;
                    signedRatio = -sourceRatio * magnitudeRatio;
                }
                else
                {
                    signedRatio = sourceRatio;
                }

                // 訪問済みなら輪が閉じた所。符号が違えば逆回転の衝突で打ち切り、同符号の大きさの差は毎tickの判定用に残す
                // A visited gear closes a cycle: a sign mismatch is a reverse-rotation conflict that ends the walk, a same-sign magnitude difference is kept for the per-tick check
                if (graph.GearHasRotation[target])
                {
                    var visitedRatio = graph.GearSignedRatios[target];
                    if ((visitedRatio >= 0f) != (signedRatio >= 0f))
                    {
                        hasDirectionConflict = true;
                        break;
                    }
                    var magnitudeDiff = Math.Abs(Math.Abs(visitedRatio) - Math.Abs(signedRatio));
                    if (magnitudeDiff > 0f)
                    {
                        graph.RatioConflicts[conflictStart + graph.NetworkConflictCounts[networkIndex]] = magnitudeDiff;
                        graph.NetworkConflictCounts[networkIndex]++;
                    }
                    continue;
                }

                // 原点以外の発電機は、求めた向きが発電の向きと違えば衝突
                // A non-origin generator conflicts when the computed direction disagrees with its generating direction
                var computedClockwise = signedRatio >= 0f ? originClockwise : !originClockwise;
                if (graph.GearIsGenerator[target] && graph.GearGenerateIsClockwise[target] != computedClockwise)
                {
                    hasDirectionConflict = true;
                    break;
                }

                graph.GearHasRotation[target] = true;
                graph.GearSignedRatios[target] = signedRatio;
                stackGears[depth] = target;
                stackCursors[depth] = graph.ConnectionStarts[target];
                depth++;
            }
            graph.NetworkHasDirectionConflict[networkIndex] = hasDirectionConflict;
        }

        // 探索結果を捨てる。発電機が居なくなった網は古い比を残さない(ハッシュが全量から組んだ複製と一致するように)
        // Drops the traversal result; a network that lost its generators keeps no stale ratios, so its hash matches a replica assembled from a full state
        public static void Clear(GearSimGraph graph, int networkIndex)
        {
            for (var m = graph.NetworkGearStarts[networkIndex]; m < graph.NetworkGearStarts[networkIndex + 1]; m++)
            {
                var gear = graph.NetworkGears[m];
                graph.GearHasRotation[gear] = false;
                graph.GearSignedRatios[gear] = 0f;
            }
            graph.NetworkHasOrigin[networkIndex] = false;
            graph.NetworkOriginGears[networkIndex] = 0;
            graph.NetworkHasDirectionConflict[networkIndex] = false;
            graph.NetworkConflictCounts[networkIndex] = 0;
        }
    }
}
```

- [ ] **Step 7: 1tickの需給計算 `GearSimStepper` を書く**

`moorestech_server/Assets/Scripts/Game.Gear/Simulation/GearSimStepper.cs`:

```csharp
using System;
using Game.Gear.Common;
using Game.Gear.Tick;
using UnityEngine;

namespace Game.Gear.Simulation
{
    // 入力が変わった網(dirty)だけを1tick計算する。結果は入力と網の形だけで決まるので、どの網を計算したかが違っても状態は同じになる
    // Computes one tick for only the networks whose inputs changed (dirty); the result depends only on inputs and topology, so the state is the same whichever networks were computed
    public static class GearSimStepper
    {
        // 旧実装の回転数一致の閾値(0.1)をそのまま使う
        // The legacy rpm equality threshold (0.1) kept as-is
        private const float RpmConflictThreshold = 0.1f;

        public static void Step(GearSimGraph graph)
        {
            for (var n = 0; n < graph.NetworkCount; n++)
            {
                if (!graph.NetworkDirty[n]) continue;
                graph.NetworkDirty[n] = false;
                StepNetwork(graph, n);
            }
        }

        private static void StepNetwork(GearSimGraph graph, int networkIndex)
        {
            var start = graph.NetworkGearStarts[networkIndex];
            var end = graph.NetworkGearStarts[networkIndex + 1];

            // 最も速い発電機を原点にする。同じ回転数なら番号の小さい方(BlockInstanceIdの小さい方)
            // The fastest generator is the origin; a tie goes to the smaller index (the smaller BlockInstanceId)
            var hasOrigin = false;
            var origin = 0;
            for (var m = start; m < end; m++)
            {
                var gear = graph.NetworkGears[m];
                if (!graph.GearIsGenerator[gear]) continue;
                if (hasOrigin && graph.GearGenerateRpms[gear] <= graph.GearGenerateRpms[origin]) continue;
                hasOrigin = true;
                origin = gear;
            }

            // 発電機が無ければ探索結果を捨てて停止する
            // Without any generator the traversal result is dropped and the network stops
            if (!hasOrigin)
            {
                GearSimRotationTraversal.Clear(graph, networkIndex);
                Stop(graph, networkIndex, GearNetworkStopReason.NoGenerator, 0f, 0f);
                return;
            }

            // 探索は原点が替わったときだけやり直す
            // The traversal is redone only when the origin switches
            if (!graph.NetworkHasOrigin[networkIndex] || graph.NetworkOriginGears[networkIndex] != origin) GearSimRotationTraversal.Rebuild(graph, networkIndex, origin);

            var originRpm = graph.GearGenerateRpms[origin];
            if (graph.NetworkHasDirectionConflict[networkIndex] || IsRpmConflicted(graph, networkIndex, originRpm))
            {
                Stop(graph, networkIndex, GearNetworkStopReason.Rocked, 0f, 0f);
                return;
            }

            // 消費側の要求動力を番号順に足す(探索が届かなかった歯車は比0なので回転数0)
            // Sum the consumers' demanded power in index order (a gear the traversal never reached has ratio 0, hence rpm 0)
            var demandPower = 0f;
            for (var m = start; m < end; m++)
            {
                var gear = graph.NetworkGears[m];
                if (graph.GearIsGenerator[gear]) continue;
                var rpm = Math.Abs(graph.GearSignedRatios[gear]) * originRpm;
                var requiredTorque = GearSimTorqueFormula.CalcConsumerTorque(graph.GearConsumptions[gear], rpm, graph.GearTorqueRequestRates[gear]);
                demandPower += requiredTorque * rpm;
            }

            var availablePower = 0f;
            for (var m = start; m < end; m++)
            {
                var gear = graph.NetworkGears[m];
                if (!graph.GearIsGenerator[gear]) continue;
                availablePower += graph.GearGenerateTorques[gear] * graph.GearGenerateRpms[gear];
            }

            // 供給0は需要に関わらず停止、需要が供給を超えても停止
            // Zero supply stops regardless of demand, and so does demand above supply
            if (availablePower == 0)
            {
                Stop(graph, networkIndex, GearNetworkStopReason.NoGeneration, demandPower, availablePower);
                return;
            }
            if (demandPower > availablePower)
            {
                Stop(graph, networkIndex, GearNetworkStopReason.OverRequirePower, demandPower, availablePower);
                return;
            }

            var networkLoadRate = Mathf.Min(1, demandPower / availablePower);
            graph.NetworkStates[networkIndex] = new GearNetworkRuntimeState(false, GearNetworkStopReason.None, demandPower, availablePower, networkLoadRate, originRpm);
        }

        private static bool IsRpmConflicted(GearSimGraph graph, int networkIndex, float originRpm)
        {
            var conflictStart = graph.NetworkConflictStarts[networkIndex];
            for (var i = 0; i < graph.NetworkConflictCounts[networkIndex]; i++)
            {
                if (graph.RatioConflicts[conflictStart + i] * originRpm > RpmConflictThreshold) return true;
            }
            return false;
        }

        private static void Stop(GearSimGraph graph, int networkIndex, GearNetworkStopReason stopReason, float demandPower, float availablePower)
        {
            graph.NetworkStates[networkIndex] = new GearNetworkRuntimeState(true, stopReason, demandPower, availablePower, 0f, 0f);
        }
    }
}
```

- [ ] **Step 8: テスト用の網の組み立て補助を書く**

`moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/GearSimTestGraphs.cs`:

```csharp
using System.Collections.Generic;
using Game.Gear.Simulation;

namespace Tests.UnitTest.Game.GearSimulation
{
    // 歯車と接続を足していき、並びの約束どおりの列にしてから網を作るテスト補助
    // Test helper that collects gears and connections, lays them out per the ordering contract, then builds the graph
    public sealed class GearSimTestGraphs
    {
        // 基準回転数10・基準トルク1・指数1の消費(回転数rでの要求トルクは r/10)
        // A consumption with base rpm 10, base torque 1 and exponent 1 (required torque at rpm r is r/10)
        public static readonly GearSimConsumption LinearConsumption = new(true, 10f, 0f, 1f, 1f, 1f);

        private readonly List<GearSimGearSpec> _gears = new();
        private readonly List<(int from, int to, bool isReverse)> _connections = new();

        // 追加順がそのまま歯車番号になるよう、BlockInstanceId は追加順の連番にする
        // BlockInstanceIds are sequential in add order so the add order is the gear index
        public int AddGenerator(int teethCount, float rpm, float torque)
        {
            _gears.Add(new GearSimGearSpec(_gears.Count, true, teethCount, true, true, GearSimConsumption.None, 1f, rpm, torque));
            return _gears.Count - 1;
        }

        public int AddGear(int teethCount, GearSimConsumption consumption)
        {
            _gears.Add(new GearSimGearSpec(_gears.Count, true, teethCount, false, true, consumption, 1f, 0f, 0f));
            return _gears.Count - 1;
        }

        public int AddShaft()
        {
            _gears.Add(new GearSimGearSpec(_gears.Count, false, 0, false, true, GearSimConsumption.None, 1f, 0f, 0f));
            return _gears.Count - 1;
        }

        // 接続は両方向に張る
        // A connection is registered in both directions
        public void Connect(int a, int b, bool isReverse)
        {
            _connections.Add((a, b, isReverse));
            _connections.Add((b, a, isReverse));
        }

        public GearSimGraph Build()
        {
            // 歯車ごとに接続先の番号昇順・同じ接続先なら反転しない方を先に並べる
            // Per gear: ascending target index, the non-reversing connection first on a tie
            _connections.Sort((x, y) =>
            {
                if (x.from != y.from) return x.from.CompareTo(y.from);
                if (x.to != y.to) return x.to.CompareTo(y.to);
                return x.isReverse.CompareTo(y.isReverse);
            });
            var starts = new int[_gears.Count + 1];
            var targets = new int[_connections.Count];
            var isReverse = new bool[_connections.Count];
            for (var c = 0; c < _connections.Count; c++)
            {
                starts[_connections[c].from + 1]++;
                targets[c] = _connections[c].to;
                isReverse[c] = _connections[c].isReverse;
            }
            for (var g = 0; g < _gears.Count; g++) starts[g + 1] += starts[g];
            return GearSimGraphBuilder.Build(_gears.ToArray(), starts, targets, isReverse);
        }
    }
}
```

- [ ] **Step 9: 需給計算のテストを書く**

`moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/GearSimStepperTest.cs`:

```csharp
using Game.Gear.Common;
using Game.Gear.Simulation;
using NUnit.Framework;

namespace Tests.UnitTest.Game.GearSimulation
{
    public class GearSimStepperTest
    {
        [Test]
        public void 発電機1台と噛み合う歯車は歯数比の回転数で逆向きに回る()
        {
            // 歯10の発電機(10rpm)に歯20の歯車を噛み合わせる
            // A 20-tooth gear meshes with a 10-tooth generator at 10 rpm
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gear = graphs.AddGear(20, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.IsTrue(graph.TryResolveRotation(gear, out var rpm, out var isClockwise));
            Assert.AreEqual(5f, rpm);
            Assert.IsFalse(isClockwise);
            Assert.AreEqual(GearNetworkStopReason.None, graph.NetworkStates[0].StopReason);
            // 要求動力 = 要求トルク(5/10) × 回転数5、供給 = 100 × 10
            // Demand = required torque (5/10) × rpm 5, supply = 100 × 10
            Assert.AreEqual(2.5f, graph.NetworkStates[0].DemandPower);
            Assert.AreEqual(1000f, graph.NetworkStates[0].AvailablePower);
            Assert.AreEqual(0.0025f, graph.NetworkStates[0].NetworkLoadRate);
        }

        [Test]
        public void シャフトは同じ向き同じ回転数で回る()
        {
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var shaft = graphs.AddShaft();
            graphs.Connect(generator, shaft, false);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.IsTrue(graph.TryResolveRotation(shaft, out var rpm, out var isClockwise));
            Assert.AreEqual(10f, rpm);
            Assert.IsTrue(isClockwise);
        }

        [Test]
        public void 発電機の無い網は発電機なしで止まり回転を解決しない()
        {
            var graphs = new GearSimTestGraphs();
            var gearA = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            var gearB = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(gearA, gearB, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.AreEqual(GearNetworkStopReason.NoGenerator, graph.NetworkStates[0].StopReason);
            Assert.IsFalse(graph.NetworkHasOrigin[0]);
            Assert.IsFalse(graph.TryResolveRotation(gearA, out var rpm, out _));
            Assert.AreEqual(0f, rpm);
            Assert.AreEqual(GearNetworkStopReason.NoGenerator, graph.ReadNetworkInfo(0).StopReason);
        }

        [Test]
        public void 出力0の発電機だけの網は供給なしで止まる()
        {
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 0f, 0f);
            var gear = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.AreEqual(GearNetworkStopReason.NoGeneration, graph.NetworkStates[0].StopReason);
            Assert.IsTrue(graph.NetworkStates[0].IsStopped);
        }

        [Test]
        public void 需要が供給を超えると過負荷で止まり回転数は0になる()
        {
            // 供給 0.1 × 10 = 1、需要 (10/10) × 10 = 10
            // Supply 0.1 × 10 = 1, demand (10/10) × 10 = 10
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 0.1f);
            var gear = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.AreEqual(GearNetworkStopReason.OverRequirePower, graph.NetworkStates[0].StopReason);
            Assert.IsTrue(graph.TryResolveRotation(gear, out var rpm, out _));
            Assert.AreEqual(0f, rpm);
            Assert.AreEqual(0f, graph.ReadGear(gear).CurrentTorque);
        }

        [Test]
        public void 入力を変えてdirtyにした網だけが計算し直される()
        {
            // 互いに繋がらない2つの網
            // Two networks that are not connected to each other
            var graphs = new GearSimTestGraphs();
            var generatorA = graphs.AddGenerator(10, 10f, 100f);
            var gearA = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            var generatorB = graphs.AddGenerator(10, 10f, 100f);
            var gearB = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generatorA, gearA, true);
            graphs.Connect(generatorB, gearB, true);
            var graph = graphs.Build();
            GearSimStepper.Step(graph);
            Assert.AreEqual(2, graph.NetworkCount);

            // 網Bの発電機だけ20rpmにし、網Bだけdirtyにする
            // Only network B's generator goes to 20 rpm and only network B is marked dirty
            graph.GearGenerateRpms[generatorB] = 20f;
            graph.NetworkDirty[graph.GearNetworkIndices[generatorB]] = true;
            GearSimStepper.Step(graph);

            Assert.AreEqual(10f, graph.ReadGear(gearA).CurrentRpm);
            Assert.AreEqual(20f, graph.ReadGear(gearB).CurrentRpm);
            Assert.IsFalse(graph.NetworkDirty[0]);
            Assert.IsFalse(graph.NetworkDirty[1]);
        }

        [Test]
        public void 要求倍率は要求動力と消費側の現在トルクに掛かる()
        {
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gear = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            var graph = graphs.Build();
            graph.GearTorqueRequestRates[gear] = 0.5f;

            GearSimStepper.Step(graph);

            // 要求トルク (10/10) × 0.5 = 0.5、要求動力 0.5 × 10 = 5
            // Required torque (10/10) × 0.5 = 0.5, demanded power 0.5 × 10 = 5
            Assert.AreEqual(5f, graph.NetworkStates[0].DemandPower);
            Assert.AreEqual(0.5f, graph.ReadGear(gear).CurrentTorque);
            Assert.AreEqual(100f, graph.ReadGear(generator).CurrentTorque);
            Assert.AreEqual(GearRole.Generator, graph.ReadGear(generator).Role);
            Assert.AreEqual(GearRole.Consumer, graph.ReadGear(gear).Role);
        }

        [Test]
        public void 速い方の発電機が原点になり同じ回転数なら番号の小さい方が原点になる()
        {
            // 同点fixture: 2台とも10rpmなら番号0が原点。番号1を20rpmにすると原点が替わる
            // Tie fixture: with both at 10 rpm index 0 is the origin; raising index 1 to 20 rpm switches the origin
            var graphs = new GearSimTestGraphs();
            var generatorA = graphs.AddGenerator(10, 10f, 100f);
            var generatorB = graphs.AddGenerator(10, 10f, 100f);
            var shaft = graphs.AddShaft();
            graphs.Connect(generatorA, shaft, false);
            graphs.Connect(shaft, generatorB, false);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);
            Assert.IsTrue(graph.NetworkHasOrigin[0]);
            Assert.AreEqual(generatorA, graph.NetworkOriginGears[0]);

            graph.GearGenerateRpms[generatorB] = 20f;
            graph.NetworkDirty[0] = true;
            GearSimStepper.Step(graph);
            Assert.AreEqual(generatorB, graph.NetworkOriginGears[0]);
            Assert.AreEqual(20f, graph.ReadGear(shaft).CurrentRpm);
        }
    }
}
```

- [ ] **Step 10: 探索（ロック停止）のテストを書く**

`moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/GearSimRotationTraversalTest.cs`:

```csharp
using Game.Gear.Common;
using Game.Gear.Simulation;
using NUnit.Framework;

namespace Tests.UnitTest.Game.GearSimulation
{
    public class GearSimRotationTraversalTest
    {
        [Test]
        public void 噛み合いが3つで輪になるとロックで止まる()
        {
            // 発電機→A→B→発電機 と噛み合う奇数の輪は向きが矛盾する
            // An odd meshing cycle generator→A→B→generator contradicts in direction
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gearA = graphs.AddGear(10, GearSimConsumption.None);
            var gearB = graphs.AddGear(10, GearSimConsumption.None);
            graphs.Connect(generator, gearA, true);
            graphs.Connect(gearA, gearB, true);
            graphs.Connect(gearB, generator, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.IsTrue(graph.NetworkHasDirectionConflict[0]);
            Assert.AreEqual(GearNetworkStopReason.Rocked, graph.NetworkStates[0].StopReason);
            Assert.AreEqual(0f, graph.ReadGear(gearA).CurrentRpm);
        }

        [Test]
        public void 歯数比が合わない輪は回転数が閾値を超えるとロックで止まる()
        {
            // 発電機(歯10)→A(歯20)→シャフト→B(歯10)→発電機 の輪。Aは比0.5、Bは発電機から直接だと比1でシャフト経由だと0.5
            // Cycle generator(10)→A(20)→shaft→B(10)→generator: A has ratio 0.5, B is 1 straight from the generator but 0.5 through the shaft
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gearA = graphs.AddGear(20, GearSimConsumption.None);
            var shaft = graphs.AddShaft();
            var gearB = graphs.AddGear(10, GearSimConsumption.None);
            graphs.Connect(generator, gearA, true);
            graphs.Connect(gearA, shaft, false);
            graphs.Connect(shaft, gearB, false);
            graphs.Connect(gearB, generator, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.IsFalse(graph.NetworkHasDirectionConflict[0]);
            Assert.Less(0, graph.NetworkConflictCounts[0]);
            Assert.AreEqual(GearNetworkStopReason.Rocked, graph.NetworkStates[0].StopReason);
        }

        [Test]
        public void 逆向きに発電する発電機が同じ軸に繋がるとロックで止まる()
        {
            // 2台の発電機(どちらも時計回り)を噛み合わせると、相手は反時計回りを求められる
            // Meshing two clockwise generators demands counter-clockwise from the other
            var graphs = new GearSimTestGraphs();
            var generatorA = graphs.AddGenerator(10, 10f, 100f);
            var generatorB = graphs.AddGenerator(10, 10f, 100f);
            graphs.Connect(generatorA, generatorB, true);
            var graph = graphs.Build();

            GearSimStepper.Step(graph);

            Assert.IsTrue(graph.NetworkHasDirectionConflict[0]);
            Assert.AreEqual(GearNetworkStopReason.Rocked, graph.NetworkStates[0].StopReason);
        }

        [Test]
        public void 一方向だけの接続で別の網になった歯車の回転比は上書きされない()
        {
            // 歯車0(消費側)と、発電機1→歯車0 の一方向だけの接続。番号の小さい歯車0が先に起点になり、発電機1は別の網になる
            // Gear 0 (a consumer) and a one-way connection generator 1 → gear 0: gear 0 seeds first, so generator 1 ends up in another network
            var gears = new[]
            {
                new GearSimGearSpec(0, true, 10, false, true, GearSimConsumption.None, 1f, 0f, 0f),
                new GearSimGearSpec(1, true, 10, true, true, GearSimConsumption.None, 1f, 10f, 100f),
            };
            var graph = GearSimGraphBuilder.Build(gears, new[] { 0, 0, 1 }, new[] { 0 }, new[] { true });
            Assert.AreEqual(2, graph.NetworkCount);

            GearSimStepper.Step(graph);

            // 発電機の網の探索は歯車0へ出ていかない。歯車0は発電機なしの網のまま
            // The generator network's walk does not leave for gear 0, which stays in its generator-less network
            Assert.IsFalse(graph.GearHasRotation[0]);
            Assert.AreEqual(GearNetworkStopReason.NoGenerator, graph.NetworkStates[graph.GearNetworkIndices[0]].StopReason);
            Assert.AreEqual(10f, graph.ReadGear(1).CurrentRpm);
        }

        [Test]
        public void 発電機が居なくなった網は古い回転比を残さない()
        {
            // 原点の探索結果を持った網を、発電機なしの状態に戻したときの配列を確かめる(Clear の単体確認)
            // Checks the arrays after a network holding a traversal result is cleared (Clear in isolation)
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gear = graphs.AddGear(20, GearSimConsumption.None);
            graphs.Connect(generator, gear, true);
            var graph = graphs.Build();
            GearSimStepper.Step(graph);
            Assert.AreEqual(-0.5f, graph.GearSignedRatios[gear]);

            GearSimRotationTraversal.Clear(graph, 0);

            Assert.IsFalse(graph.NetworkHasOrigin[0]);
            Assert.IsFalse(graph.GearHasRotation[gear]);
            Assert.AreEqual(0f, graph.GearSignedRatios[gear]);
        }
    }
}
```

- [ ] **Step 11: コンパイルしテストを実行して通ることを確認する**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Tests\.UnitTest\.Game\.GearSimulation\.|Tests\.UnitTest\.ClassLibrary\.DeterministicMathTest"`
Expected: ErrorCount 0 / 18 件 PASS（網の計算 13 件 + 累乗 5 件）

累乗の置き換えが本番の挙動を変えていないことを確かめる（**`GearCharacterizationGolden.cs` は書き換えない**）:

Run: `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Tests\.CombinedTest\.Core\.Gear\.|GearNetworkTest|GearConsumptionFormulaTest|BeltThroughputGearTest|IdlePowerRateTest" --timeout-seconds 1500`
Expected: 全件 PASS（特性テスト4件を含む）。要求トルクを `Mathf.Pow` の結果と完全一致（許容差なし）で比べている既存テストが最下位の桁の差で落ちた場合は、そのアサートに相対 1e-5 の許容差を足す（`Assert.AreEqual(expected, actual, Mathf.Abs(expected) * 1e-5f)`）。値そのものが変わる落ち方（相対 1e-4 を超える差）は累乗の実装の誤りなので、テストでなく実装を直す。

- [ ] **Step 12: コミットする**

```bash
git add moorestech_server/Assets/Scripts/ClassLibrary/DeterministicMath.cs moorestech_server/Assets/Scripts/ClassLibrary/DeterministicMath.cs.meta moorestech_server/Assets/Scripts/Game.Gear/Game.Gear.asmdef moorestech_server/Assets/Scripts/Game.Gear/Simulation moorestech_server/Assets/Scripts/Game.Gear/Simulation.meta moorestech_server/Assets/Scripts/Game.Block/Blocks/Gear/GearConsumptionCalculator.cs moorestech_server/Assets/Scripts/Tests/UnitTest/ClassLibrary moorestech_server/Assets/Scripts/Tests/UnitTest/ClassLibrary.meta moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation.meta
git commit -m "feat(gear): 歯車網の計算をワールドを持たない配列の計算として足し、要求トルクの累乗を自作の関数に置き換える"
```

---

### Task 3: 歯車の全量・差分・複製・ハッシュと通信形を足す

Task 2 の配列の計算の上に、同期の部品（`Game.Fluid/Sync` と同じ4つ組）を足す。まだサーバーにもクライアントにも繋がない。

**Files:**
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/Diff/GearTickDiff.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/Diff/GearNetworkDiffRecorder.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/Diff/GearTickDiffApplier.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/State/GearNetworkSnapshot.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/State/GearNetworkFullState.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/State/GearNetworkFullStateCapture.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/State/GearNetworkStateHash.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/Replica/GearNetworkReplica.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/Replica/GearNetworkReplicaAssembler.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/Message/GearNetworkFullStateMessagePack.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/Message/GearNetworkTickDiffMessagePack.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/Sync/GearNetworkReplicaTest.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/Sync/GearNetworkMessagePackTest.cs`

**Interfaces:**
- Consumes（Task 2）: `GearSimGraph`（公開配列・`TryGetGearIndex`・`ReadGear`）、`GearSimGraphBuilder.Build(GearSimGearSpec[], int[], int[], bool[])`、`GearSimStepper.Step(GearSimGraph)`、`GearSimRotationTraversal.Rebuild(GearSimGraph, int, int)`（public）、`GearSimGearSpec`、`GearSimConsumption`、テスト補助 `GearSimTestGraphs`。`ClassLibrary.ElementHash`（`Begin(uint, int)`・`Add(uint, int|bool|float)`・`Finish(uint)`・`Count(uint, int)`）。
- Produces:
  - `Game.Gear.Sync.Diff.GearTickDiff`（`sealed class`。`int GeneratorOutputCount`・`int[] GeneratorGearIndices`・`float[] GeneratorRpms`・`float[] GeneratorTorques`・`int TorqueRequestRateCount`・`int[] TorqueRequestRateGearIndices`・`float[] TorqueRequestRates`、`void AddGeneratorOutput(int gearIndex, float rpm, float torque)`、`void AddTorqueRequestRate(int gearIndex, float rate)`、`void Clear()`、`bool IsEmpty`）
  - `Game.Gear.Sync.Diff.GearNetworkDiffRecorder`（`void RecordGeneratorOutput(int gearIndex, float rpm, float torque)`、`void RecordTorqueRequestRate(int gearIndex, float rate)`、`GearTickDiff TakeTickDiff()`、`void Clear()`）
  - `static bool Game.Gear.Sync.Diff.GearTickDiffApplier.Apply(GearSimGraph graph, GearTickDiff diff)`
  - `Game.Gear.Sync.State.GearNetworkSnapshot`（`readonly struct { bool IsDirty; bool HasOrigin; int OriginGearIndex; GearNetworkRuntimeState State; }`、同じ順の4引数コンストラクタ。`HasOrigin` が false のとき `OriginGearIndex` は 0 で意味を持たない）
  - `Game.Gear.Sync.State.GearNetworkFullState`（`sealed class { GearSimGearSpec[] Gears; int[] ConnectionStarts; int[] ConnectionTargets; bool[] ConnectionIsReverse; GearNetworkSnapshot[] Networks; }`、同じ順の5引数コンストラクタ）
  - `static GearNetworkFullState Game.Gear.Sync.State.GearNetworkFullStateCapture.Capture(GearSimGraph graph)`
  - `static uint Game.Gear.Sync.State.GearNetworkStateHash.Compute(GearSimGraph graph)`
  - `Game.Gear.Sync.Replica.GearNetworkReplica`（`GearSimGraph Graph`、`bool Tick(GearTickDiff diff)`）
  - `static bool Game.Gear.Sync.Replica.GearNetworkReplicaAssembler.TryAssemble(GearNetworkFullState fullState, out GearNetworkReplica replica)`
  - `Game.Gear.Sync.Message.GearNetworkFullStateMessagePack`（`uint ServerTick`・`uint TickSequenceId`、コンストラクタ `(uint serverTick, uint tickSequenceId, GearNetworkFullState fullState)`、`GearNetworkFullState ToFullState()`）
  - `Game.Gear.Sync.Message.GearNetworkTickDiffMessagePack`（`uint ServerTick`・`uint TickSequenceId`、コンストラクタ `(uint serverTick, uint tickSequenceId, GearTickDiff diff)`、`GearTickDiff ToDiff()`）

**差分の意味（サーバーと複製で共通）:** 1tick分の差分は「前回の Step の後から今回の Step の直前までに変わった外部入力」。適用は `GearTickDiffApplier.Apply`（入力の配列へ書き、その歯車の網を dirty にする）→ `GearSimStepper.Step` の順で、サーバーもこの同じ2つを呼ぶ。入力は絶対値で、同じ歯車が1tickに複数回載ってもよい（記録順に上書きされ最後の値が残る）。

- [ ] **Step 1: 差分の入れ物・記録器・適用を書く**

`moorestech_server/Assets/Scripts/Game.Gear/Sync/Diff/GearTickDiff.cs`:

```csharp
using System;

namespace Game.Gear.Sync.Diff
{
    // 1tick分の外部入力の変化。発電機の出力(回転数・トルク)と、消費側の要求トルク倍率を、歯車番号と値の列で持つ
    // One tick's external input changes: generator outputs (rpm, torque) and consumer torque request rates, as columns of gear index and value
    // 記録器が同じ入れ物を使い回すので、毎tickの記録と取り出しは確保しない(列は足りなくなったときだけ倍に伸びる)
    // The recorder reuses the same instance, so per-tick recording and taking allocate nothing (columns only double when they run out)
    public sealed class GearTickDiff
    {
        private const int InitialCapacity = 16;

        public int GeneratorOutputCount { get; private set; }
        public int[] GeneratorGearIndices { get; private set; } = new int[InitialCapacity];
        public float[] GeneratorRpms { get; private set; } = new float[InitialCapacity];
        public float[] GeneratorTorques { get; private set; } = new float[InitialCapacity];

        public int TorqueRequestRateCount { get; private set; }
        public int[] TorqueRequestRateGearIndices { get; private set; } = new int[InitialCapacity];
        public float[] TorqueRequestRates { get; private set; } = new float[InitialCapacity];

        public bool IsEmpty => GeneratorOutputCount == 0 && TorqueRequestRateCount == 0;

        public void AddGeneratorOutput(int gearIndex, float rpm, float torque)
        {
            if (GeneratorOutputCount == GeneratorGearIndices.Length) GrowGeneratorColumns();
            GeneratorGearIndices[GeneratorOutputCount] = gearIndex;
            GeneratorRpms[GeneratorOutputCount] = rpm;
            GeneratorTorques[GeneratorOutputCount] = torque;
            GeneratorOutputCount++;
        }

        public void AddTorqueRequestRate(int gearIndex, float rate)
        {
            if (TorqueRequestRateCount == TorqueRequestRateGearIndices.Length) GrowTorqueRequestRateColumns();
            TorqueRequestRateGearIndices[TorqueRequestRateCount] = gearIndex;
            TorqueRequestRates[TorqueRequestRateCount] = rate;
            TorqueRequestRateCount++;
        }

        public void Clear()
        {
            GeneratorOutputCount = 0;
            TorqueRequestRateCount = 0;
        }

        private void GrowGeneratorColumns()
        {
            var capacity = GeneratorGearIndices.Length * 2;
            var indices = new int[capacity];
            var rpms = new float[capacity];
            var torques = new float[capacity];
            Array.Copy(GeneratorGearIndices, indices, GeneratorOutputCount);
            Array.Copy(GeneratorRpms, rpms, GeneratorOutputCount);
            Array.Copy(GeneratorTorques, torques, GeneratorOutputCount);
            GeneratorGearIndices = indices;
            GeneratorRpms = rpms;
            GeneratorTorques = torques;
        }

        private void GrowTorqueRequestRateColumns()
        {
            var capacity = TorqueRequestRateGearIndices.Length * 2;
            var indices = new int[capacity];
            var rates = new float[capacity];
            Array.Copy(TorqueRequestRateGearIndices, indices, TorqueRequestRateCount);
            Array.Copy(TorqueRequestRates, rates, TorqueRequestRateCount);
            TorqueRequestRateGearIndices = indices;
            TorqueRequestRates = rates;
        }
    }
}
```

`moorestech_server/Assets/Scripts/Game.Gear/Sync/Diff/GearNetworkDiffRecorder.cs`:

```csharp
namespace Game.Gear.Sync.Diff
{
    // サーバーで起きた外部入力の変化を、次の歯車tickで取り出されるまで溜める
    // Accumulates the external input changes that happened on the server until the next gear tick takes them
    // 入れ物を2つ持って交互に使う。取り出した差分は、次に取り出すまで中身が変わらない
    // Two instances are used alternately; a taken diff keeps its contents until the next take
    public sealed class GearNetworkDiffRecorder
    {
        private GearTickDiff _recording = new();
        private GearTickDiff _taken = new();

        public void RecordGeneratorOutput(int gearIndex, float rpm, float torque)
        {
            _recording.AddGeneratorOutput(gearIndex, rpm, torque);
        }

        public void RecordTorqueRequestRate(int gearIndex, float rate)
        {
            _recording.AddTorqueRequestRate(gearIndex, rate);
        }

        // 溜まった分を1tickの差分として取り出し、記録側を空にする
        // Takes the accumulated records as one tick's diff and empties the recording side
        public GearTickDiff TakeTickDiff()
        {
            var taken = _recording;
            _recording = _taken;
            _recording.Clear();
            _taken = taken;
            return taken;
        }

        // 網を作り直したら、古い歯車番号で溜めた分を捨てる(作り直しは入力の今の値を読むので、捨てた分は全量に入っている)
        // On a rebuild the records taken under the old gear indices are dropped (the rebuild reads the current input values, so the dropped ones are already in the full state)
        public void Clear()
        {
            _recording.Clear();
        }
    }
}
```

`moorestech_server/Assets/Scripts/Game.Gear/Sync/Diff/GearTickDiffApplier.cs`:

```csharp
using Game.Gear.Simulation;
using UnityEngine;

namespace Game.Gear.Sync.Diff
{
    // 差分の外部入力を網の配列へ書き、その歯車の網を計算し直す対象(dirty)にする。サーバーとクライアントの複製が同じ関数を呼ぶ
    // Writes a diff's external inputs into the graph arrays and marks each gear's network for recomputation (dirty); the server and the client replica call this same function
    public static class GearTickDiffApplier
    {
        // 範囲外の歯車番号、発電機でない歯車への出力は、網の形が食い違っている印。falseを返し、呼び手が停止を決める
        // An out-of-range gear index or an output for a non-generator marks a topology mismatch; returns false and the caller decides to stop
        public static bool Apply(GearSimGraph graph, GearTickDiff diff)
        {
            var consistent = true;
            for (var i = 0; i < diff.GeneratorOutputCount; i++)
            {
                var gear = diff.GeneratorGearIndices[i];
                if (gear < 0 || graph.GearCount <= gear || !graph.GearIsGenerator[gear])
                {
                    Debug.LogError($"[GearNetwork] got a generator output for gear {gear} (gears: {graph.GearCount}) that is not a generator in this graph; the graph has diverged from the sender.");
                    consistent = false;
                    continue;
                }
                graph.GearGenerateRpms[gear] = diff.GeneratorRpms[i];
                graph.GearGenerateTorques[gear] = diff.GeneratorTorques[i];
                graph.NetworkDirty[graph.GearNetworkIndices[gear]] = true;
            }

            for (var i = 0; i < diff.TorqueRequestRateCount; i++)
            {
                var gear = diff.TorqueRequestRateGearIndices[i];
                if (gear < 0 || graph.GearCount <= gear)
                {
                    Debug.LogError($"[GearNetwork] got a torque request rate for gear {gear} (gears: {graph.GearCount}); the graph has diverged from the sender.");
                    consistent = false;
                    continue;
                }
                graph.GearTorqueRequestRates[gear] = diff.TorqueRequestRates[i];
                graph.NetworkDirty[graph.GearNetworkIndices[gear]] = true;
            }
            return consistent;
        }
    }
}
```

- [ ] **Step 2: 全量と、その切り出しを書く**

`moorestech_server/Assets/Scripts/Game.Gear/Sync/State/GearNetworkSnapshot.cs`:

```csharp
using Game.Gear.Tick;

namespace Game.Gear.Sync.State
{
    // 全量に載せる網1つの計算結果。回転比は載せず、原点の歯車番号から複製が探索し直す
    // One network's computed state in the full state; ratios are not carried, the replica re-walks them from the origin gear index
    public readonly struct GearNetworkSnapshot
    {
        public readonly bool IsDirty;

        // 原点の発電機があるか、と、その歯車番号。原点が無い網は探索結果を持たず、番号は 0 で意味を持たない
        // Whether the network has an origin generator, and its gear index; a network without one holds no traversal result and the index is a meaningless 0
        public readonly bool HasOrigin;
        public readonly int OriginGearIndex;
        public readonly GearNetworkRuntimeState State;

        public GearNetworkSnapshot(bool isDirty, bool hasOrigin, int originGearIndex, GearNetworkRuntimeState state)
        {
            IsDirty = isDirty;
            HasOrigin = hasOrigin;
            OriginGearIndex = originGearIndex;
            State = state;
        }
    }
}
```

`moorestech_server/Assets/Scripts/Game.Gear/Sync/State/GearNetworkFullState.cs`:

```csharp
using Game.Gear.Simulation;

namespace Game.Gear.Sync.State
{
    // ワールド全体の歯車網のtick境界での全量。添字が歯車番号・網番号で、差分は歯車番号で指す
    // The full state of the world-wide gear networks at a tick boundary; indices are gear and network numbers, and diffs address gears by index
    public sealed class GearNetworkFullState
    {
        public readonly GearSimGearSpec[] Gears;
        public readonly int[] ConnectionStarts;
        public readonly int[] ConnectionTargets;
        public readonly bool[] ConnectionIsReverse;
        public readonly GearNetworkSnapshot[] Networks;

        public GearNetworkFullState(GearSimGearSpec[] gears, int[] connectionStarts, int[] connectionTargets, bool[] connectionIsReverse, GearNetworkSnapshot[] networks)
        {
            Gears = gears;
            ConnectionStarts = connectionStarts;
            ConnectionTargets = connectionTargets;
            ConnectionIsReverse = connectionIsReverse;
            Networks = networks;
        }
    }
}
```

`moorestech_server/Assets/Scripts/Game.Gear/Sync/State/GearNetworkFullStateCapture.cs`:

```csharp
using Game.Gear.Simulation;

namespace Game.Gear.Sync.State
{
    // 網の配列から全量(送受信する形)を切り出す。途中参加と再構築tickの全量送信だけが使う
    // Cuts the full state (the wire form) out of the graph arrays; only the join-time and rebuilt-tick full-state sends use it
    public static class GearNetworkFullStateCapture
    {
        public static GearNetworkFullState Capture(GearSimGraph graph)
        {
            var gears = new GearSimGearSpec[graph.GearCount];
            for (var i = 0; i < gears.Length; i++)
            {
                gears[i] = new GearSimGearSpec(
                    graph.GearBlockInstanceIds[i], graph.GearHasTeeth[i], graph.GearTeethCounts[i], graph.GearIsGenerator[i], graph.GearGenerateIsClockwise[i],
                    graph.GearConsumptions[i], graph.GearTorqueRequestRates[i], graph.GearGenerateRpms[i], graph.GearGenerateTorques[i]);
            }

            var networks = new GearNetworkSnapshot[graph.NetworkCount];
            for (var n = 0; n < networks.Length; n++)
            {
                networks[n] = new GearNetworkSnapshot(graph.NetworkDirty[n], graph.NetworkHasOrigin[n], graph.NetworkOriginGears[n], graph.NetworkStates[n]);
            }

            // 接続の列は網が再構築まで書き換えないが、送信後に受け手が持ち続けるので写して渡す
            // The graph never rewrites the connection columns until a rebuild, but the receiver keeps them, so copies are handed out
            return new GearNetworkFullState(gears, (int[])graph.ConnectionStarts.Clone(), (int[])graph.ConnectionTargets.Clone(), (bool[])graph.ConnectionIsReverse.Clone(), networks);
        }
    }
}
```

- [ ] **Step 3: ハッシュを書く**

`moorestech_server/Assets/Scripts/Game.Gear/Sync/State/GearNetworkStateHash.cs`:

```csharp
using ClassLibrary;
using Game.Gear.Simulation;

namespace Game.Gear.Sync.State
{
    // 歯車網の決定的なハッシュ。歯車・網ごとに独立したハッシュを作り、順序に依存しない加算で畳む(ElementHash。列車・ベルト・流体と同じ部品)
    // Deterministic hash of the gear networks: each gear and network gets an independent hash folded by order-independent addition (ElementHash, shared with train, belt and fluid)
    // 混ぜるのは tick で変わる項目(外部入力・回転比・網の計算結果)と件数だけ。歯数・消費の係数・接続は再構築まで変わらず、全量送信で揃うので載せない
    // Only the fields that change per tick (inputs, ratios, network results) and the counts are mixed; teeth, consumption coefficients and connections stay fixed until a rebuild and are settled by the full-state send
    public static class GearNetworkStateHash
    {
        private const uint GearSeed = 0x67656172;
        private const uint NetworkSeed = 0x676E6574;

        public static uint Compute(GearSimGraph graph)
        {
            unchecked
            {
                var sum = ElementHash.Count(GearSeed, graph.GearCount) + ElementHash.Count(NetworkSeed, graph.NetworkCount);
                for (var i = 0; i < graph.GearCount; i++) sum += GearElement(graph, i);
                for (var n = 0; n < graph.NetworkCount; n++) sum += NetworkElement(graph, n);
                return sum;
            }
        }

        private static uint GearElement(GearSimGraph graph, int gearIndex)
        {
            var hash = ElementHash.Begin(GearSeed, gearIndex);
            hash = ElementHash.Add(hash, graph.GearTorqueRequestRates[gearIndex]);
            hash = ElementHash.Add(hash, graph.GearGenerateRpms[gearIndex]);
            hash = ElementHash.Add(hash, graph.GearGenerateTorques[gearIndex]);
            hash = ElementHash.Add(hash, graph.GearHasRotation[gearIndex]);
            hash = ElementHash.Add(hash, graph.GearSignedRatios[gearIndex]);
            return ElementHash.Finish(hash);
        }

        private static uint NetworkElement(GearSimGraph graph, int networkIndex)
        {
            var state = graph.NetworkStates[networkIndex];
            var hash = ElementHash.Begin(NetworkSeed, networkIndex);
            hash = ElementHash.Add(hash, graph.NetworkDirty[networkIndex]);
            hash = ElementHash.Add(hash, graph.NetworkHasOrigin[networkIndex]);
            hash = ElementHash.Add(hash, graph.NetworkOriginGears[networkIndex]);
            hash = ElementHash.Add(hash, graph.NetworkHasDirectionConflict[networkIndex]);
            hash = ElementHash.Add(hash, state.IsStopped);
            hash = ElementHash.Add(hash, (int)state.StopReason);
            hash = ElementHash.Add(hash, state.DemandPower);
            hash = ElementHash.Add(hash, state.AvailablePower);
            hash = ElementHash.Add(hash, state.NetworkLoadRate);
            hash = ElementHash.Add(hash, state.OriginRpm);
            return ElementHash.Finish(hash);
        }
    }
}
```

- [ ] **Step 4: 複製と、全量からの組み立てを書く**

`moorestech_server/Assets/Scripts/Game.Gear/Sync/Replica/GearNetworkReplica.cs`:

```csharp
using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;

namespace Game.Gear.Sync.Replica
{
    // 全量から組み立てた、ワールドを持たない歯車網の複製。クライアントはこれを毎tick進め、外部入力は差分で与える
    // A replica of the gear networks assembled from the full state without a world; the client ticks it and feeds external inputs from diffs
    public sealed class GearNetworkReplica
    {
        public readonly GearSimGraph Graph;

        public GearNetworkReplica(GearSimGraph graph)
        {
            Graph = graph;
        }

        // サーバーと同じtickを再生する。差分の入力を書いてから1tick計算する。falseは複製がサーバーと食い違った印(理由は適用側がログ済み)
        // Replays the same tick as the server: write the diff's inputs, then compute one tick; false marks a divergence from the server (the applier already logged why)
        public bool Tick(GearTickDiff diff)
        {
            var consistent = GearTickDiffApplier.Apply(Graph, diff);
            GearSimStepper.Step(Graph);
            return consistent;
        }
    }
}
```

`moorestech_server/Assets/Scripts/Game.Gear/Sync/Replica/GearNetworkReplicaAssembler.cs`:

```csharp
using Game.Gear.Simulation;
using Game.Gear.Sync.State;
using UnityEngine;

namespace Game.Gear.Sync.Replica
{
    // 全量から網の配列を作る。歯車と接続をそのままの並びで写し、網はサーバーと同じ関数(GearSimGraphBuilder)で作るので番号が一致する
    // Builds the graph arrays from the full state: gears and connections are copied in order and networks come from the same function as the server (GearSimGraphBuilder), so indices match
    public static class GearNetworkReplicaAssembler
    {
        // 全量が自己矛盾していたら false(理由はログ)。呼び手が同期の停止を決める
        // Returns false (with the reason logged) when the full state contradicts itself; the caller decides to stop the sync
        public static bool TryAssemble(GearNetworkFullState fullState, out GearNetworkReplica replica)
        {
            replica = null;
            if (!IsShapeValid()) return false;

            var graph = GearSimGraphBuilder.Build(fullState.Gears, fullState.ConnectionStarts, fullState.ConnectionTargets, fullState.ConnectionIsReverse);
            if (graph.NetworkCount != fullState.Networks.Length)
            {
                Debug.LogError($"[GearNetwork] full state carries {fullState.Networks.Length} networks but its connections form {graph.NetworkCount}; the full state is inconsistent.");
                return false;
            }

            // 網ごとの計算結果を写し、原点を持つ網は回転比を探索し直す(探索は網の形と原点だけで決まる)
            // Copy each network's result, and re-walk the ratios of networks that have an origin (the walk depends only on topology and origin)
            for (var n = 0; n < graph.NetworkCount; n++)
            {
                var snapshot = fullState.Networks[n];
                var origin = snapshot.OriginGearIndex;
                if (snapshot.HasOrigin && (origin < 0 || graph.GearCount <= origin || !graph.GearIsGenerator[origin] || graph.GearNetworkIndices[origin] != n))
                {
                    Debug.LogError($"[GearNetwork] full state names gear {origin} as the origin of network {n}, which is not a generator of that network; the full state is inconsistent.");
                    return false;
                }
                graph.NetworkDirty[n] = snapshot.IsDirty;
                graph.NetworkStates[n] = snapshot.State;
                if (snapshot.HasOrigin) GearSimRotationTraversal.Rebuild(graph, n, origin);
            }

            replica = new GearNetworkReplica(graph);
            return true;

            #region Internal

            bool IsShapeValid()
            {
                var gearCount = fullState.Gears.Length;
                var connectionCount = fullState.ConnectionTargets.Length;
                if (fullState.ConnectionStarts.Length != gearCount + 1 || fullState.ConnectionStarts[0] != 0 || fullState.ConnectionStarts[gearCount] != connectionCount || fullState.ConnectionIsReverse.Length != connectionCount)
                {
                    Debug.LogError($"[GearNetwork] full state connection columns do not match its {gearCount} gears; the full state is inconsistent.");
                    return false;
                }
                for (var g = 0; g < gearCount; g++)
                {
                    if (fullState.ConnectionStarts[g + 1] < fullState.ConnectionStarts[g] || (0 < g && fullState.Gears[g].BlockInstanceId <= fullState.Gears[g - 1].BlockInstanceId))
                    {
                        Debug.LogError($"[GearNetwork] full state gear {g} breaks the ascending BlockInstanceId or connection range order; the full state is inconsistent.");
                        return false;
                    }
                }
                for (var c = 0; c < connectionCount; c++)
                {
                    if (fullState.ConnectionTargets[c] < 0 || gearCount <= fullState.ConnectionTargets[c])
                    {
                        Debug.LogError($"[GearNetwork] full state connection {c} targets gear {fullState.ConnectionTargets[c]} (gears: {gearCount}); the full state is inconsistent.");
                        return false;
                    }
                }
                return true;
            }

            #endregion
        }
    }
}
```

- [ ] **Step 5: 通信形を書く**

`moorestech_server/Assets/Scripts/Game.Gear/Sync/Message/GearNetworkTickDiffMessagePack.cs`:

```csharp
using System;
using Game.Gear.Sync.Diff;
using MessagePack;

namespace Game.Gear.Sync.Message
{
    // 1tick分の外部入力の変化の通信形。差分が空でも毎tick送られ、クライアントが複製を1tick進める合図になる
    // Wire form of one tick's external input changes; sent every tick even when empty, as the client's cue to advance its replica one tick
    [MessagePackObject]
    public class GearNetworkTickDiffMessagePack
    {
        [Key(0)] public uint ServerTick { get; set; }
        [Key(1)] public uint TickSequenceId { get; set; }

        // 発電機の出力は歯車番号・回転数・トルクの3列、要求倍率は歯車番号・倍率の2列を、同じ添字で対にする
        // Generator outputs pair gear-index, rpm and torque columns by position; request rates pair gear-index and rate columns the same way
        [Key(2)] public int[] GeneratorGearIndices { get; set; }
        [Key(3)] public float[] GeneratorRpms { get; set; }
        [Key(4)] public float[] GeneratorTorques { get; set; }
        [Key(5)] public int[] TorqueRequestRateGearIndices { get; set; }
        [Key(6)] public float[] TorqueRequestRates { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public GearNetworkTickDiffMessagePack() { }

        public GearNetworkTickDiffMessagePack(uint serverTick, uint tickSequenceId, GearTickDiff diff)
        {
            ServerTick = serverTick;
            TickSequenceId = tickSequenceId;

            // 差分の列は使い回しで余りを持つので、件数ぶんだけ写す
            // The diff's columns are reused and carry slack, so only the counted part is copied
            GeneratorGearIndices = new int[diff.GeneratorOutputCount];
            GeneratorRpms = new float[diff.GeneratorOutputCount];
            GeneratorTorques = new float[diff.GeneratorOutputCount];
            Array.Copy(diff.GeneratorGearIndices, GeneratorGearIndices, diff.GeneratorOutputCount);
            Array.Copy(diff.GeneratorRpms, GeneratorRpms, diff.GeneratorOutputCount);
            Array.Copy(diff.GeneratorTorques, GeneratorTorques, diff.GeneratorOutputCount);
            TorqueRequestRateGearIndices = new int[diff.TorqueRequestRateCount];
            TorqueRequestRates = new float[diff.TorqueRequestRateCount];
            Array.Copy(diff.TorqueRequestRateGearIndices, TorqueRequestRateGearIndices, diff.TorqueRequestRateCount);
            Array.Copy(diff.TorqueRequestRates, TorqueRequestRates, diff.TorqueRequestRateCount);
        }

        public GearTickDiff ToDiff()
        {
            var diff = new GearTickDiff();
            for (var i = 0; i < GeneratorGearIndices.Length; i++) diff.AddGeneratorOutput(GeneratorGearIndices[i], GeneratorRpms[i], GeneratorTorques[i]);
            for (var i = 0; i < TorqueRequestRateGearIndices.Length; i++) diff.AddTorqueRequestRate(TorqueRequestRateGearIndices[i], TorqueRequestRates[i]);
            return diff;
        }
    }
}
```

`moorestech_server/Assets/Scripts/Game.Gear/Sync/Message/GearNetworkFullStateMessagePack.cs`:

```csharp
using System;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Game.Gear.Sync.State;
using Game.Gear.Tick;
using MessagePack;

namespace Game.Gear.Sync.Message
{
    // 歯車網の全量の通信形。再構築tickの送信では連番を消費し、途中参加の送信では発行済み最新の連番をウォーターマークとして載せる
    // Wire form of the gear full state; a rebuild-tick send consumes a sequence id, a join-time send carries the latest issued id as a watermark
    // 歯車・接続・網をそれぞれ項目ごとの列で持ち、同じ添字で対にする
    // Gears, connections and networks are carried as per-field columns paired by position
    [MessagePackObject]
    public class GearNetworkFullStateMessagePack
    {
        [Key(0)] public uint ServerTick { get; set; }
        [Key(1)] public uint TickSequenceId { get; set; }

        [Key(2)] public int[] GearBlockInstanceIds { get; set; }
        [Key(3)] public bool[] GearHasTeeth { get; set; }
        [Key(4)] public int[] GearTeethCounts { get; set; }
        [Key(5)] public bool[] GearIsGenerator { get; set; }
        [Key(6)] public bool[] GearGenerateIsClockwise { get; set; }
        [Key(7)] public bool[] GearConsumptionEnabled { get; set; }
        [Key(8)] public float[] GearBaseRpms { get; set; }
        [Key(9)] public float[] GearMinimumRpms { get; set; }
        [Key(10)] public float[] GearBaseTorques { get; set; }
        [Key(11)] public float[] GearTorqueExponentsUnder { get; set; }
        [Key(12)] public float[] GearTorqueExponentsOver { get; set; }
        [Key(13)] public float[] GearTorqueRequestRates { get; set; }
        [Key(14)] public float[] GearGenerateRpms { get; set; }
        [Key(15)] public float[] GearGenerateTorques { get; set; }

        [Key(16)] public int[] ConnectionStarts { get; set; }
        [Key(17)] public int[] ConnectionTargets { get; set; }
        [Key(18)] public bool[] ConnectionIsReverse { get; set; }

        [Key(19)] public bool[] NetworkDirty { get; set; }
        [Key(20)] public bool[] NetworkHasOrigin { get; set; }
        [Key(21)] public int[] NetworkOriginGearIndices { get; set; }
        [Key(22)] public bool[] NetworkIsStopped { get; set; }
        [Key(23)] public GearNetworkStopReason[] NetworkStopReasons { get; set; }
        [Key(24)] public float[] NetworkDemandPowers { get; set; }
        [Key(25)] public float[] NetworkAvailablePowers { get; set; }
        [Key(26)] public float[] NetworkLoadRates { get; set; }
        [Key(27)] public float[] NetworkOriginRpms { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public GearNetworkFullStateMessagePack() { }

        public GearNetworkFullStateMessagePack(uint serverTick, uint tickSequenceId, GearNetworkFullState fullState)
        {
            ServerTick = serverTick;
            TickSequenceId = tickSequenceId;

            var gearCount = fullState.Gears.Length;
            GearBlockInstanceIds = new int[gearCount];
            GearHasTeeth = new bool[gearCount];
            GearTeethCounts = new int[gearCount];
            GearIsGenerator = new bool[gearCount];
            GearGenerateIsClockwise = new bool[gearCount];
            GearConsumptionEnabled = new bool[gearCount];
            GearBaseRpms = new float[gearCount];
            GearMinimumRpms = new float[gearCount];
            GearBaseTorques = new float[gearCount];
            GearTorqueExponentsUnder = new float[gearCount];
            GearTorqueExponentsOver = new float[gearCount];
            GearTorqueRequestRates = new float[gearCount];
            GearGenerateRpms = new float[gearCount];
            GearGenerateTorques = new float[gearCount];
            for (var i = 0; i < gearCount; i++)
            {
                var gear = fullState.Gears[i];
                GearBlockInstanceIds[i] = gear.BlockInstanceId;
                GearHasTeeth[i] = gear.HasTeeth;
                GearTeethCounts[i] = gear.TeethCount;
                GearIsGenerator[i] = gear.IsGenerator;
                GearGenerateIsClockwise[i] = gear.GenerateIsClockwise;
                GearConsumptionEnabled[i] = gear.Consumption.IsEnabled;
                GearBaseRpms[i] = gear.Consumption.BaseRpm;
                GearMinimumRpms[i] = gear.Consumption.MinimumRpm;
                GearBaseTorques[i] = gear.Consumption.BaseTorque;
                GearTorqueExponentsUnder[i] = gear.Consumption.TorqueExponentUnder;
                GearTorqueExponentsOver[i] = gear.Consumption.TorqueExponentOver;
                GearTorqueRequestRates[i] = gear.TorqueRequestRate;
                GearGenerateRpms[i] = gear.GenerateRpm;
                GearGenerateTorques[i] = gear.GenerateTorque;
            }

            ConnectionStarts = fullState.ConnectionStarts;
            ConnectionTargets = fullState.ConnectionTargets;
            ConnectionIsReverse = fullState.ConnectionIsReverse;

            var networkCount = fullState.Networks.Length;
            NetworkDirty = new bool[networkCount];
            NetworkHasOrigin = new bool[networkCount];
            NetworkOriginGearIndices = new int[networkCount];
            NetworkIsStopped = new bool[networkCount];
            NetworkStopReasons = new GearNetworkStopReason[networkCount];
            NetworkDemandPowers = new float[networkCount];
            NetworkAvailablePowers = new float[networkCount];
            NetworkLoadRates = new float[networkCount];
            NetworkOriginRpms = new float[networkCount];
            for (var n = 0; n < networkCount; n++)
            {
                var network = fullState.Networks[n];
                NetworkDirty[n] = network.IsDirty;
                NetworkHasOrigin[n] = network.HasOrigin;
                NetworkOriginGearIndices[n] = network.OriginGearIndex;
                NetworkIsStopped[n] = network.State.IsStopped;
                NetworkStopReasons[n] = network.State.StopReason;
                NetworkDemandPowers[n] = network.State.DemandPower;
                NetworkAvailablePowers[n] = network.State.AvailablePower;
                NetworkLoadRates[n] = network.State.NetworkLoadRate;
                NetworkOriginRpms[n] = network.State.OriginRpm;
            }
        }

        public GearNetworkFullState ToFullState()
        {
            var gears = new GearSimGearSpec[GearBlockInstanceIds.Length];
            for (var i = 0; i < gears.Length; i++)
            {
                var consumption = new GearSimConsumption(GearConsumptionEnabled[i], GearBaseRpms[i], GearMinimumRpms[i], GearBaseTorques[i], GearTorqueExponentsUnder[i], GearTorqueExponentsOver[i]);
                gears[i] = new GearSimGearSpec(GearBlockInstanceIds[i], GearHasTeeth[i], GearTeethCounts[i], GearIsGenerator[i], GearGenerateIsClockwise[i], consumption, GearTorqueRequestRates[i], GearGenerateRpms[i], GearGenerateTorques[i]);
            }

            var networks = new GearNetworkSnapshot[NetworkDirty.Length];
            for (var n = 0; n < networks.Length; n++)
            {
                var state = new GearNetworkRuntimeState(NetworkIsStopped[n], NetworkStopReasons[n], NetworkDemandPowers[n], NetworkAvailablePowers[n], NetworkLoadRates[n], NetworkOriginRpms[n]);
                networks[n] = new GearNetworkSnapshot(NetworkDirty[n], NetworkHasOrigin[n], NetworkOriginGearIndices[n], state);
            }
            return new GearNetworkFullState(gears, ConnectionStarts, ConnectionTargets, ConnectionIsReverse, networks);
        }
    }
}
```

（このファイルは約155行。200行を超えたら、歯車の列の詰め替えを同じフォルダの `GearNetworkFullStateColumns.cs`（`internal static class`）へ分ける。）

- [ ] **Step 6: 複製がサーバー役の網に追従するテストを書く**

`moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/Sync/GearNetworkReplicaTest.cs`:

```csharp
using Game.Gear.Common;
using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.Replica;
using Game.Gear.Sync.State;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using System.Text.RegularExpressions;

namespace Tests.UnitTest.Game.GearSimulation.Sync
{
    public class GearNetworkReplicaTest
    {
        // 発電機(歯10・10rpm)—歯車(歯20)—シャフト、と、離れた発電機なしの歯車2つ
        // generator (10 teeth, 10 rpm) - gear (20 teeth) - shaft, plus two detached gears without a generator
        private static GearSimGraph BuildServerGraph(out int generator, out int gear)
        {
            var graphs = new GearSimTestGraphs();
            generator = graphs.AddGenerator(10, 10f, 100f);
            gear = graphs.AddGear(20, GearSimTestGraphs.LinearConsumption);
            var shaft = graphs.AddShaft();
            var loneA = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            var loneB = graphs.AddGear(10, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            graphs.Connect(gear, shaft, false);
            graphs.Connect(loneA, loneB, true);
            return graphs.Build();
        }

        // サーバー役: 記録した差分を取り出して適用し、1tick計算する(本番の歯車tickと同じ順)
        // The server role: take the recorded diff, apply it, compute one tick (the same order as the production gear tick)
        private static GearTickDiff ServerTick(GearSimGraph server, GearNetworkDiffRecorder recorder)
        {
            var diff = recorder.TakeTickDiff();
            Assert.IsTrue(GearTickDiffApplier.Apply(server, diff));
            GearSimStepper.Step(server);
            return diff;
        }

        [Test]
        public void 計算前の全量から組んだ複製は差分だけでサーバーと同じハッシュを保つ()
        {
            var server = BuildServerGraph(out var generator, out var gear);
            var recorder = new GearNetworkDiffRecorder();
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(GearNetworkFullStateCapture.Capture(server), out var replica));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));

            // tick1: 入力の変化なし(全網の初回計算)
            // tick 1: no input change (the first computation of every network)
            Assert.IsTrue(replica.Tick(ServerTick(server, recorder)));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(5f, replica.Graph.ReadGear(gear).CurrentRpm);

            // tick2: 発電機が止まる
            // tick 2: the generator stops
            recorder.RecordGeneratorOutput(generator, 0f, 0f);
            Assert.IsTrue(replica.Tick(ServerTick(server, recorder)));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(GearNetworkStopReason.NoGeneration, replica.Graph.NetworkStates[0].StopReason);

            // tick3: 発電機が20rpmで再開し、同じtickに消費側の要求倍率が2回変わる(最後の値が残る)
            // tick 3: the generator restarts at 20 rpm and the consumer's rate changes twice in the same tick (the last value stays)
            recorder.RecordGeneratorOutput(generator, 20f, 100f);
            recorder.RecordTorqueRequestRate(gear, 0.9f);
            recorder.RecordTorqueRequestRate(gear, 0.2f);
            Assert.IsTrue(replica.Tick(ServerTick(server, recorder)));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(10f, replica.Graph.ReadGear(gear).CurrentRpm);
            Assert.AreEqual(0.2f, replica.Graph.GearTorqueRequestRates[gear]);
        }

        [Test]
        public void 計算済みで入力待ちのある全量から組んだ複製もサーバーと同じ結果になる()
        {
            // 途中参加の形: サーバーは1tick計算済みで、次のtickへ持ち越す入力が記録器に残っている
            // The join shape: the server has computed one tick and its recorder holds inputs carried into the next tick
            var server = BuildServerGraph(out var generator, out var gear);
            var recorder = new GearNetworkDiffRecorder();
            ServerTick(server, recorder);
            recorder.RecordTorqueRequestRate(gear, 0.5f);

            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(GearNetworkFullStateCapture.Capture(server), out var replica));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(5f, replica.Graph.ReadGear(gear).CurrentRpm);

            Assert.IsTrue(replica.Tick(ServerTick(server, recorder)));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(server.NetworkStates[0].DemandPower, replica.Graph.NetworkStates[0].DemandPower);
            Assert.IsTrue(replica.Graph.NetworkHasOrigin[0]);
            Assert.AreEqual(generator, replica.Graph.NetworkOriginGears[0]);
            // 発電機の無い網は、全量を経ても「原点なし」のまま
            // The generator-less network stays without an origin through the full state
            Assert.IsFalse(replica.Graph.NetworkHasOrigin[1]);
        }

        [Test]
        public void 範囲外の歯車番号の差分は食い違いとしてfalseを返す()
        {
            var server = BuildServerGraph(out _, out _);
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(GearNetworkFullStateCapture.Capture(server), out var replica));
            var diff = new GearTickDiff();
            diff.AddTorqueRequestRate(999, 1f);

            LogAssert.Expect(LogType.Error, new Regex("torque request rate for gear 999"));
            Assert.IsFalse(replica.Tick(diff));
        }

        [Test]
        public void 発電機でない歯車への出力の差分は食い違いとしてfalseを返す()
        {
            var server = BuildServerGraph(out _, out var gear);
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(GearNetworkFullStateCapture.Capture(server), out var replica));
            var diff = new GearTickDiff();
            diff.AddGeneratorOutput(gear, 10f, 10f);

            LogAssert.Expect(LogType.Error, new Regex("generator output for gear"));
            Assert.IsFalse(replica.Tick(diff));
        }

        [Test]
        public void 網の数が接続と合わない全量は組み立てに失敗する()
        {
            var server = BuildServerGraph(out _, out _);
            var captured = GearNetworkFullStateCapture.Capture(server);
            var broken = new GearNetworkFullState(captured.Gears, captured.ConnectionStarts, captured.ConnectionTargets, captured.ConnectionIsReverse, new GearNetworkSnapshot[1]);

            LogAssert.Expect(LogType.Error, new Regex("full state carries 1 networks"));
            Assert.IsFalse(GearNetworkReplicaAssembler.TryAssemble(broken, out var replica));
            Assert.IsNull(replica);
        }

        [Test]
        public void 原点の無い網の原点の歯車番号は必ず0()
        {
            // ハッシュは原点の有無と番号の両方を混ぜる。「無いときの番号は 0」が崩れると、同じ状態でもハッシュが食い違う
            // The hash mixes both the presence and the index of the origin; if "index is 0 when absent" breaks, equal states hash differently
            var server = BuildServerGraph(out var generator, out _);
            AssertOriginIndexIsZeroWhenAbsent(server, "fresh graph");

            GearSimStepper.Step(server);
            AssertOriginIndexIsZeroWhenAbsent(server, "after the first step");
            Assert.IsTrue(server.NetworkHasOrigin[0]);

            // 原点を持った網を捨てた直後(発電機が居なくなった網の扱い)
            // Right after a network that had an origin is cleared (how a network that lost its generators is treated)
            GearSimRotationTraversal.Clear(server, 0);
            AssertOriginIndexIsZeroWhenAbsent(server, "after Clear");
            Assert.AreEqual(0, server.NetworkOriginGears[0]);

            // 全量の切り出しと、そこから組んだ複製
            // The captured full state and the replica assembled from it
            var captured = GearNetworkFullStateCapture.Capture(server);
            foreach (var network in captured.Networks)
            {
                if (!network.HasOrigin) Assert.AreEqual(0, network.OriginGearIndex, "captured snapshot");
            }
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(captured, out var replica));
            AssertOriginIndexIsZeroWhenAbsent(replica.Graph, "assembled replica");
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));

            #region Internal

            static void AssertOriginIndexIsZeroWhenAbsent(GearSimGraph graph, string label)
            {
                for (var n = 0; n < graph.NetworkCount; n++)
                {
                    if (!graph.NetworkHasOrigin[n]) Assert.AreEqual(0, graph.NetworkOriginGears[n], $"{label}: network {n}");
                }
            }

            #endregion
        }

        [Test]
        public void 歯車0個の全量からも空の複製を組めて空の差分で進む()
        {
            // 最小構成: 歯車が1つも無いワールド
            // The minimal case: a world without any gear
            var empty = GearSimGraph.CreateEmpty();
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(GearNetworkFullStateCapture.Capture(empty), out var replica));
            Assert.IsTrue(replica.Tick(new GearTickDiff()));
            Assert.AreEqual(GearNetworkStateHash.Compute(empty), GearNetworkStateHash.Compute(replica.Graph));
        }

        [Test]
        public void 記録器は取り出した差分を次に取り出すまで保ち作り直しで溜めた分を捨てる()
        {
            var recorder = new GearNetworkDiffRecorder();
            recorder.RecordTorqueRequestRate(1, 0.5f);
            var first = recorder.TakeTickDiff();
            recorder.RecordTorqueRequestRate(2, 0.7f);
            Assert.AreEqual(1, first.TorqueRequestRateCount);
            Assert.AreEqual(1, first.TorqueRequestRateGearIndices[0]);

            recorder.Clear();
            Assert.IsTrue(recorder.TakeTickDiff().IsEmpty);
        }
    }
}
```

- [ ] **Step 7: 通信形の往復テストを書く**

`moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/Sync/GearNetworkMessagePackTest.cs`:

```csharp
using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.Message;
using Game.Gear.Sync.Replica;
using Game.Gear.Sync.State;
using MessagePack;
using NUnit.Framework;

namespace Tests.UnitTest.Game.GearSimulation.Sync
{
    public class GearNetworkMessagePackTest
    {
        [Test]
        public void 全量は直列化して戻しても同じハッシュの複製になる()
        {
            var graphs = new GearSimTestGraphs();
            var generator = graphs.AddGenerator(10, 10f, 100f);
            var gear = graphs.AddGear(20, GearSimTestGraphs.LinearConsumption);
            graphs.Connect(generator, gear, true);
            var server = graphs.Build();
            GearSimStepper.Step(server);

            var payload = MessagePackSerializer.Serialize(new GearNetworkFullStateMessagePack(7, 42, GearNetworkFullStateCapture.Capture(server)));
            var message = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(payload);

            Assert.AreEqual(7u, message.ServerTick);
            Assert.AreEqual(42u, message.TickSequenceId);
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(message.ToFullState(), out var replica));
            Assert.AreEqual(GearNetworkStateHash.Compute(server), GearNetworkStateHash.Compute(replica.Graph));
            Assert.AreEqual(5f, replica.Graph.ReadGear(gear).CurrentRpm);
        }

        [Test]
        public void 差分は直列化して戻しても件数と値と順序が同じ()
        {
            var diff = new GearTickDiff();
            diff.AddGeneratorOutput(3, 12.5f, 4f);
            diff.AddTorqueRequestRate(5, 0.25f);
            diff.AddTorqueRequestRate(5, 0.75f);

            var payload = MessagePackSerializer.Serialize(new GearNetworkTickDiffMessagePack(9, 100, diff));
            var restored = MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(payload).ToDiff();

            Assert.AreEqual(1, restored.GeneratorOutputCount);
            Assert.AreEqual(3, restored.GeneratorGearIndices[0]);
            Assert.AreEqual(12.5f, restored.GeneratorRpms[0]);
            Assert.AreEqual(4f, restored.GeneratorTorques[0]);
            Assert.AreEqual(2, restored.TorqueRequestRateCount);
            Assert.AreEqual(0.25f, restored.TorqueRequestRates[0]);
            Assert.AreEqual(0.75f, restored.TorqueRequestRates[1]);
        }

        [Test]
        public void 空の差分は空の列として往復する()
        {
            var payload = MessagePackSerializer.Serialize(new GearNetworkTickDiffMessagePack(1, 2, new GearTickDiff()));
            Assert.IsTrue(MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(payload).ToDiff().IsEmpty);
        }
    }
}
```

- [ ] **Step 8: コンパイルしテストを実行して通ることを確認する**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Tests\.UnitTest\.Game\.GearSimulation\."`
Expected: ErrorCount 0 / 24 件 PASS（Task 2 の網の計算 13 件 + このタスクの 11 件）

`GearNetworkStopReason[]` の MessagePack 直列化がクライアントのコード生成（IL2CPP 向けの事前生成）で落ちる場合は、`NetworkStopReasons` を `int[]` にし、詰め替えで `(int)` / `(GearNetworkStopReason)` キャストする（`TrainUnitTickDiffBundleMessagePack` 等、既存の通信形に enum 配列の前例が無いため）。

- [ ] **Step 9: コミットする**

```bash
git add moorestech_server/Assets/Scripts/Game.Gear/Sync moorestech_server/Assets/Scripts/Game.Gear/Sync.meta moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/Sync moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearSimulation/Sync.meta
git commit -m "feat(gear): 歯車網の全量・差分・複製・ハッシュと通信形を足す"
```

---

### Task 4: サーバーの歯車網を配列の計算へ載せ替える

`GearNetworkDatastore`・`GearNetwork`・`GearTickUpdater` の中身を Task 2・3 の部品に載せ替え、旧い計算（`Tick/` の5ファイルと `Topology/` の3ファイル）を消す。外から見える挙動は変えない（Task 1 の特性テストと既存の歯車テストが通ること）。ブロック状態（`GearStateData`）の通知はこのタスクでは残す（消すのは Task 9）。

**Files:**
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Sync/IGearNetworkLookup.cs`（`Game.Gear/Common/` は既に14ファイルあり、1ディレクトリ10ファイルの上限を超えているので足さない）
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Topology/GearServerNetworkBinding.cs`
- Create: `moorestech_server/Assets/Scripts/Game.Gear/Topology/GearServerNetworkBindingBuilder.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Gear/Common/GearNetwork.cs`（全体を置き換え）
- Modify: `moorestech_server/Assets/Scripts/Game.Gear/Common/GearNetworkDatastore.cs`（全体を置き換え）
- Modify: `moorestech_server/Assets/Scripts/Game.Gear/Common/GearTickUpdater.cs`（全体を置き換え）
- Modify: `moorestech_server/Assets/Scripts/Game.Gear/Common/IGearEnergyTransformer.cs:10-25`
- Modify: `moorestech_server/Assets/Scripts/Game.Gear/Common/IGearNetworkDatastore.cs:13`
- Delete: `moorestech_server/Assets/Scripts/Game.Gear/Tick/GearDemandSnapshot.cs`・`GearDemandSnapshotUpdater.cs`・`GearNetworkPowerCalculator.cs`・`GearNetworkRotationCache.cs`・`GearRotationTraversalBuilder.cs`、`moorestech_server/Assets/Scripts/Game.Gear/Topology/GearConnectedComponentFinder.cs`・`GearNetworkTopologyBuildResult.cs`・`GearNetworkTopologyMap.cs`（各 `.meta` も `git rm` する）
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/Gear/GearEnergyTransformerComponent.cs:28-72`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/Gear/FuelGearGeneratorComponent.cs:76-92`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/GearChainPole/GearChainPoleComponent.cs`（コンストラクタと `GetRequiredTorque` の近く）
- Modify: `moorestech_server/Assets/Scripts/Server.Boot/Composition/GameplayServiceRegistration.cs:112`
- Modify（テスト）: `moorestech_server/Assets/Scripts/Tests/Util/GearNetworkDatastoreReflectionTestUtil.cs`、`moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearTopology/GearNetworkTestDirtyRebuild.cs:78-119`、`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/SimpleGearServiceNotifyStateChangedTest.cs:59`、`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/GearOverloadBreakageTest.cs:155-176`
- Test: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearTopology/GearNetworkOrderIndependenceTest.cs`

**Interfaces:**
- Consumes: Task 2 の `GearSimGraph`（`ReadNetworkInfo` を含む）・`GearSimGraphBuilder.Build`・`GearSimStepper.Step`・`GearSimConsumption.FromMaster`・`GearSimTorqueFormula.CalcConsumerTorque`・`GearSimGearSpec`（`GearConsumptionCalculator.CalcRequiredTorque` は Task 2 で式の1か所へ寄せ済み）、Task 3 の `GearNetworkDiffRecorder`・`GearTickDiff`・`GearTickDiffApplier.Apply`・`GearNetworkFullStateCapture.Capture`・`GearNetworkStateHash.Compute`・`GearNetworkFullState`
- Produces:
  - `Game.Gear.Sync.IGearNetworkLookup { IObservable<Unit> OnTopologyRebuilt { get; } GearNetworkFullState CaptureFullState(); uint ComputeStateHash(); }`（`GearNetworkDatastore` が実装）
  - `IGearEnergyTransformer` に `GearSimConsumption SimConsumption { get; }` と `float TorqueRequestRate { get; }` を追加
  - `IGearNetworkDatastore.NotifyGeneratorOutputChanged(IGearGenerator generator)`（引数の型を `IGearEnergyTransformer` から変更）
  - `GearTickUpdater.OnTickDiffPublished`（`IObservable<GearTickDiff>`）と `void PublishTickDiff()`（呼び出しは Task 5 で `MasterTickUpdater` に足す）
  - `GearNetwork`（`readonly GearNetworkId NetworkId`・`GearNetworkInfo CurrentGearNetworkInfo`・`bool TryResolveRotation(BlockInstanceId, out RPM, out bool)` は今と同じシグネチャ）

**載せ替えの要点:**
- 外部入力（発電機の出力・消費側の要求倍率）の変化は、通知された時点では記録器に溜めるだけで、網の配列へは書かない。歯車tickの先頭で「溜めた分を取り出す → 配列へ書く（`GearTickDiffApplier.Apply`）→ 1tick計算（`GearSimStepper.Step`）」を行う。これでサーバーの網は「最後の Step の時点の入力」だけを持ち、クライアントの複製と tick 境界で同じ状態になる（途中参加の全量・境界のハッシュがそのまま一致する）。
- この形が今と同じ結果になる条件は「歯車コンポーネントが持つ入力の値が変わったら必ず通知する」こと。`FuelGearGeneratorComponent` は今、出力が閾値未満しか動かないtickに通知しない（`FuelGearGeneratorStateService.TryUpdate` の `RateChangeThreshold`）ので、出力の値が実際に変わったtickは必ず通知するように直す。
- 網を作り直したら記録器を空にする（古い歯車番号で溜めた分を捨てる。作り直しは各歯車の今の入力を読むので、捨てた分は新しい網に入っている）。

- [ ] **Step 1: `IGearEnergyTransformer` と `IGearNetworkDatastore` を直す**

`Game.Gear/Common/IGearEnergyTransformer.cs` のインターフェース本体を次にする（`using Game.Gear.Simulation;` を足す。`GearConnect`・`GearNetworkInfo` は変えない）:

```csharp
    public interface IGearEnergyTransformer : IBlockComponent
    {
        public BlockInstanceId BlockInstanceId { get; }

        public RPM CurrentRpm { get; }
        public Torque CurrentTorque { get; }
        public bool IsCurrentClockwise { get; }

        // 要求トルクの式の係数と、今の要求倍率。歯車網の作り直しがこの2つを読んで計算へ写す
        // The required-torque coefficients and the current request rate; a gear network rebuild reads both into the simulation
        public GearSimConsumption SimConsumption { get; }
        public float TorqueRequestRate { get; }

        public Torque GetRequiredTorque(RPM rpm, bool isClockwise);

        // tick計算後、再計算されたnetworkのgearに対しGearTickUpdaterが呼ぶ。クライアントへ状態変化を通知する
        // Called by GearTickUpdater after tick calculation for gears in recalculated networks; notifies clients of the state change
        public void NotifyStateChanged();

        public List<GearConnect> GetGearConnects();
    }
```

`Game.Gear/Common/IGearNetworkDatastore.cs:13`:

```csharp
        void NotifyGeneratorOutputChanged(IGearGenerator generator);
```

- [ ] **Step 2: 読み取り専用の契約 `IGearNetworkLookup` を書く**

`moorestech_server/Assets/Scripts/Game.Gear/Sync/IGearNetworkLookup.cs`:

```csharp
using System;
using Game.Gear.Sync.State;
using UniRx;

namespace Game.Gear.Sync
{
    // 歯車網を読むだけの契約。可変な網そのものは出さず、全量の切り出しと現在のハッシュだけを渡す（流体のIFluidNetworkLookupと同型）
    // Read-only contract for the gear networks; the mutable graph stays hidden, only the full state and the current hash are handed out (same shape as the fluid's IFluidNetworkLookup)
    public interface IGearNetworkLookup
    {
        // 網を作り直した直後に流れる。全量の送信がこれを購読する
        // Fires right after the networks are rebuilt; the full-state send subscribes to it
        IObservable<Unit> OnTopologyRebuilt { get; }
        GearNetworkFullState CaptureFullState();

        // 今の網を走査してハッシュを出す。本物のハッシュを送るtick(4tickに1回)だけ呼ばれる
        // Walks the current graph for its hash; called only on ticks that send a real hash (once per four ticks)
        uint ComputeStateHash();
    }
}
```

- [ ] **Step 3: 生きている歯車と網の配列を結ぶ `GearServerNetworkBinding` を書く**

`moorestech_server/Assets/Scripts/Game.Gear/Topology/GearServerNetworkBinding.cs`:

```csharp
using System;
using Game.Gear.Common;
using Game.Gear.Simulation;

namespace Game.Gear.Topology
{
    // 網の配列と、その歯車番号・網番号に対応するサーバー側の実体(歯車コンポーネント・網の読み口)。作り直しのたびに丸ごと差し替える
    // The graph arrays plus the server objects behind each gear and network index (gear components, network views); swapped whole on every rebuild
    internal sealed class GearServerNetworkBinding
    {
        public readonly GearSimGraph Graph;

        // 歯車番号→歯車コンポーネント、網番号→網の読み口
        // Gear index → gear component, network index → network view
        public readonly IGearEnergyTransformer[] Gears;
        public readonly GearNetwork[] Networks;

        // 毎tick駆動が要る発電機と、その発電機が属する網の番号(網番号昇順・網の中は歯車番号昇順)
        // Generators needing per-tick driving and the network index each belongs to (ascending network, then ascending gear index)
        public readonly IGearGenerator[] ContinuousGenerators;
        public readonly int[] ContinuousGeneratorNetworkIndices;

        // そのtickに計算し直した網の印。状態通知の対象を決めるのに使う
        // Marks of the networks recomputed this tick, used to pick the gears to notify
        public readonly bool[] SteppedNetworks;

        public GearServerNetworkBinding(GearSimGraph graph, IGearEnergyTransformer[] gears, GearNetwork[] networks, IGearGenerator[] continuousGenerators, int[] continuousGeneratorNetworkIndices)
        {
            Graph = graph;
            Gears = gears;
            Networks = networks;
            ContinuousGenerators = continuousGenerators;
            ContinuousGeneratorNetworkIndices = continuousGeneratorNetworkIndices;
            SteppedNetworks = new bool[graph.NetworkCount];
        }

        public static GearServerNetworkBinding CreateEmpty()
        {
            return new GearServerNetworkBinding(GearSimGraph.CreateEmpty(), Array.Empty<IGearEnergyTransformer>(), Array.Empty<GearNetwork>(), Array.Empty<IGearGenerator>(), Array.Empty<int>());
        }
    }
}
```

`moorestech_server/Assets/Scripts/Game.Gear/Topology/GearServerNetworkBindingBuilder.cs`:

```csharp
using System;
using System.Collections.Generic;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using UnityEngine;

namespace Game.Gear.Topology
{
    // 登録済みの歯車から、網の配列と実体の対応を一度に作る。歯車1つにつき接続の列挙は1回だけ
    // Builds the graph arrays and the object binding from the registered gears in one pass; each gear's connections are enumerated exactly once
    internal static class GearServerNetworkBindingBuilder
    {
        public static GearServerNetworkBinding Build(ICollection<IGearEnergyTransformer> registeredGears)
        {
            // 歯車をBlockInstanceId昇順に並べ、その添字を歯車番号にする(登録の履歴に結果が依存しないように)
            // Sort gears by ascending BlockInstanceId and use the index as the gear number, so nothing depends on registration history
            var gears = new IGearEnergyTransformer[registeredGears.Count];
            registeredGears.CopyTo(gears, 0);
            Array.Sort(gears, static (a, b) => a.BlockInstanceId.CompareTo(b.BlockInstanceId));
            var indexById = new Dictionary<BlockInstanceId, int>(gears.Length);
            for (var i = 0; i < gears.Length; i++) indexById.Add(gears[i].BlockInstanceId, i);

            // 歯車ごとに形と今の入力を写し、接続を「接続先の番号昇順・同じ接続先なら反転しない方が先」に並べる
            // Per gear, copy its shape and current inputs, and lay its connections out by ascending target index, non-reversing first on a tie
            var specs = new GearSimGearSpec[gears.Length];
            var connectionStarts = new int[gears.Length + 1];
            var connectionTargets = new List<int>();
            var connectionIsReverse = new List<bool>();
            var gearConnections = new List<(int target, bool isReverse)>();
            for (var i = 0; i < gears.Length; i++)
            {
                specs[i] = CreateSpec(gears[i]);
                gearConnections.Clear();
                foreach (var connect in gears[i].GetGearConnects())
                {
                    // silent-ok: 登録に無い接続先(撤去の途中など)は網に入れない。旧実装の連結成分の探索と同じ扱い / 既存の GearNetworkTestDirtyRebuild が見る
                    if (!indexById.TryGetValue(connect.Transformer.BlockInstanceId, out var target)) continue;
                    gearConnections.Add((target, connect.Self.IsReverse && connect.Target.IsReverse));
                }
                gearConnections.Sort(static (x, y) => x.target != y.target ? x.target.CompareTo(y.target) : x.isReverse.CompareTo(y.isReverse));
                foreach (var connection in gearConnections)
                {
                    connectionTargets.Add(connection.target);
                    connectionIsReverse.Add(connection.isReverse);
                }
                connectionStarts[i + 1] = connectionTargets.Count;
            }

            var targets = connectionTargets.ToArray();
            ReportOneWayConnections(gears, connectionStarts, targets);
            var graph = GearSimGraphBuilder.Build(specs, connectionStarts, targets, connectionIsReverse.ToArray());

            // 網の読み口と、毎tick駆動が要る発電機の並びを作る
            // Create the network views and the list of generators needing per-tick driving
            var networks = new GearNetwork[graph.NetworkCount];
            var continuousGenerators = new List<IGearGenerator>();
            var continuousGeneratorNetworkIndices = new List<int>();
            for (var n = 0; n < graph.NetworkCount; n++)
            {
                networks[n] = new GearNetwork(graph, n);
                for (var m = graph.NetworkGearStarts[n]; m < graph.NetworkGearStarts[n + 1]; m++)
                {
                    if (gears[graph.NetworkGears[m]] is not IGearGenerator generator || !generator.RequiresContinuousTick) continue;
                    continuousGenerators.Add(generator);
                    continuousGeneratorNetworkIndices.Add(n);
                }
            }

            return new GearServerNetworkBinding(graph, gears, networks, continuousGenerators.ToArray(), continuousGeneratorNetworkIndices.ToArray());

            #region Internal

            // 接続は両方向にあるのが前提(コネクタもチェーンも相手側へ同じ接続を張る)。片側だけの接続は網の分かれ方が登録の番号で変わるので、見つけたら開発者へ知らせる
            // Connections are expected in both directions (connectors and chains both mirror the link); a one-way connection makes the network split depend on indices, so report it to developers
            static void ReportOneWayConnections(IGearEnergyTransformer[] gears, int[] connectionStarts, int[] targets)
            {
                for (var from = 0; from < gears.Length; from++)
                {
                    for (var c = connectionStarts[from]; c < connectionStarts[from + 1]; c++)
                    {
                        var to = targets[c];
                        var hasReverse = false;
                        for (var r = connectionStarts[to]; r < connectionStarts[to + 1]; r++)
                        {
                            if (targets[r] == from) hasReverse = true;
                        }
                        if (!hasReverse) Debug.LogError($"[GearNetwork] gear {gears[from].BlockInstanceId} connects to gear {gears[to].BlockInstanceId} but not the other way round. The two may end up in different networks.");
                    }
                }
            }

            static GearSimGearSpec CreateSpec(IGearEnergyTransformer gear)
            {
                var hasTeeth = gear is IGear;
                var teethCount = gear is IGear toothed ? toothed.TeethCount : 0;
                if (gear is IGearGenerator generator)
                {
                    return new GearSimGearSpec(gear.BlockInstanceId.AsPrimitive(), hasTeeth, teethCount, true, generator.GenerateIsClockwise, gear.SimConsumption, gear.TorqueRequestRate, generator.GenerateRpm.AsPrimitive(), generator.GenerateTorque.AsPrimitive());
                }
                return new GearSimGearSpec(gear.BlockInstanceId.AsPrimitive(), hasTeeth, teethCount, false, true, gear.SimConsumption, gear.TorqueRequestRate, 0f, 0f);
            }

            #endregion
        }
    }
}
```

- [ ] **Step 4: `GearNetwork` を網の読み口にする**

`moorestech_server/Assets/Scripts/Game.Gear/Common/GearNetwork.cs` の全体:

```csharp
using Game.Block.Interface;
using Game.Gear.Simulation;

namespace Game.Gear.Common
{
    // 噛み合いでつながったgearの連結成分1つの読み口。値は持たず、網の配列(GearSimGraph)から毎回読む
    // A read view of one connected component of meshed gears; holds no values and reads the graph arrays (GearSimGraph) each time
    public class GearNetwork
    {
        public readonly GearNetworkId NetworkId;

        private readonly GearSimGraph _graph;
        private readonly int _networkIndex;

        internal GearNetwork(GearSimGraph graph, int networkIndex)
        {
            _graph = graph;
            _networkIndex = networkIndex;

            // 網の中の歯車は番号昇順(=BlockInstanceId昇順)なので、先頭が最小のブロックID
            // Members are in ascending index (= ascending BlockInstanceId), so the first is the smallest block id
            var rootGear = graph.NetworkGears[graph.NetworkGearStarts[networkIndex]];
            NetworkId = GearNetworkId.FromComponentRootBlock(new BlockInstanceId(graph.GearBlockInstanceIds[rootGear]));
        }

        // 現在の需給集約情報。直近のtick計算の結果から組み立てる
        // Current aggregate supply-demand info, assembled from the latest tick result
        public GearNetworkInfo CurrentGearNetworkInfo => _graph.ReadNetworkInfo(_networkIndex);

        // gearの実RPMと絶対回転方向を導出する。停止時はRPM0（向きは維持）。未計算・探索外・generator不在なら false
        // Derives a gear's actual RPM and absolute direction; RPM is 0 while stopped (direction kept). Returns false when uncomputed, outside the traversal, or without a generator
        public bool TryResolveRotation(BlockInstanceId blockInstanceId, out RPM rpm, out bool isClockwise)
        {
            rpm = new RPM(0);
            isClockwise = true;
            if (!_graph.TryGetGearIndex(blockInstanceId.AsPrimitive(), out var gearIndex)) return false;
            var resolved = _graph.TryResolveRotation(gearIndex, out var rpmValue, out isClockwise);
            rpm = new RPM(rpmValue);
            return resolved;
        }
    }
}
```

- [ ] **Step 5: `GearNetworkDatastore` を載せ替える**

`moorestech_server/Assets/Scripts/Game.Gear/Common/GearNetworkDatastore.cs` の全体:

```csharp
using System;
using System.Collections.Generic;
using Game.Block.Interface;
using Game.Gear.Simulation;
using Game.Gear.Sync;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.State;
using Game.Gear.Tick;
using Game.Gear.Topology;
using UniRx;
using UnityEngine;

namespace Game.Gear.Common
{
    // 歯車の登録と、tick境界で作り直す網(配列の計算)を持つ。外部入力の変化は記録器に溜め、歯車tickの先頭でまとめて網へ書く
    // Holds gear registration and the graph rebuilt at tick boundaries; external input changes accumulate in the recorder and are written to the graph together at the head of the gear tick
    public class GearNetworkDatastore : IGearNetworkDatastore, IGearNetworkLookup
    {
        private readonly Dictionary<BlockInstanceId, IGearEnergyTransformer> _registeredGears = new();
        private readonly HashSet<IGearOverloadTickTarget> _overloadTickTargets = new();
        private readonly GearNetworkDiffRecorder _diffRecorder = new();
        private readonly Subject<Unit> _onTopologyRebuilt = new();
        private GearServerNetworkBinding _binding = GearServerNetworkBinding.CreateEmpty();
        private bool _isTopologyDirty = true;

        public IObservable<Unit> OnTopologyRebuilt => _onTopologyRebuilt;

        public void AddGear(IGearEnergyTransformer gear)
        {
            _registeredGears[gear.BlockInstanceId] = gear;
            _isTopologyDirty = true;
        }

        public void RemoveGear(IGearEnergyTransformer gear)
        {
            _registeredGears.Remove(gear.BlockInstanceId);
            _isTopologyDirty = true;
        }

        public void MarkTopologyDirty()
        {
            _isTopologyDirty = true;
        }

        public void RebuildIfDirty()
        {
            if (!_isTopologyDirty) return;

            // 登録済みの歯車から網を丸ごと作り直す。古い歯車番号で溜めた入力は捨てる(作り直しが今の値を読んでいる)
            // Rebuild the whole graph from the registered gears; inputs recorded under old gear indices are dropped (the rebuild read the current values)
            _binding = GearServerNetworkBindingBuilder.Build(_registeredGears.Values);
            _diffRecorder.Clear();
            _isTopologyDirty = false;
            _onTopologyRebuilt.OnNext(Unit.Default);
        }

        public void RegisterOverloadTickTarget(IGearOverloadTickTarget target)
        {
            _overloadTickTargets.Add(target);
        }

        public void UnregisterOverloadTickTarget(IGearOverloadTickTarget target)
        {
            _overloadTickTargets.Remove(target);
        }

        public void NotifyGeneratorOutputChanged(IGearGenerator generator)
        {
            // silent-ok: まだ網に入っていない歯車(設置したtickの末尾まで)の変化は記録しない。網の作り直しが今の値を読む / 特性テストの再構築の場面
            if (!_binding.Graph.TryGetGearIndex(generator.BlockInstanceId.AsPrimitive(), out var gearIndex)) return;
            _diffRecorder.RecordGeneratorOutput(gearIndex, generator.GenerateRpm.AsPrimitive(), generator.GenerateTorque.AsPrimitive());
        }

        public void NotifyConsumerDemandChanged(IGearEnergyTransformer consumer)
        {
            // silent-ok: まだ網に入っていない歯車の変化は記録しない。網の作り直しが今の値を読む / 特性テストの再構築の場面
            if (!_binding.Graph.TryGetGearIndex(consumer.BlockInstanceId.AsPrimitive(), out var gearIndex)) return;
            _diffRecorder.RecordTorqueRequestRate(gearIndex, consumer.TorqueRequestRate);
        }

        public bool TryGetGearNetwork(BlockInstanceId blockInstanceId, out GearNetwork network)
        {
            network = null;
            var graph = _binding.Graph;
            if (!graph.TryGetGearIndex(blockInstanceId.AsPrimitive(), out var gearIndex)) return false;
            network = _binding.Networks[graph.GearNetworkIndices[gearIndex]];
            return true;
        }

        public GearNetwork GetGearNetwork(BlockInstanceId blockInstanceId)
        {
            if (TryGetGearNetwork(blockInstanceId, out var network)) return network;
            throw new KeyNotFoundException($"Gear {blockInstanceId} is not a member of any applied gear network.");
        }

        public GearNetworkFullState CaptureFullState()
        {
            return GearNetworkFullStateCapture.Capture(_binding.Graph);
        }

        public uint ComputeStateHash()
        {
            return GearNetworkStateHash.Compute(_binding.Graph);
        }

        // 溜めた入力を取り出して網へ書き、1tick計算する。返した差分はクライアントへ送る1tick分
        // Takes the accumulated inputs, writes them into the graph and computes one tick; the returned diff is that tick's send
        internal GearTickDiff StepWithPendingInputs()
        {
            var graph = _binding.Graph;
            var diff = _diffRecorder.TakeTickDiff();
            if (!GearTickDiffApplier.Apply(graph, diff)) Debug.LogError("[GearNetwork] the server recorded a gear input that its own graph cannot take; the gear diff of this tick is inconsistent.");
            Array.Copy(graph.NetworkDirty, _binding.SteppedNetworks, graph.NetworkCount);
            GearSimStepper.Step(graph);
            return diff;
        }

        // 需給確定後の過負荷判定。破断は予約されるだけなので、反復中に集合は変わらない
        // Overload checks on settled values; breakage is only reserved, so the set never changes during iteration
        internal void TickOverloadChecks()
        {
            foreach (var target in _overloadTickTargets) target.TickOverloadCheck();
        }

        // 毎tick駆動が要る発電機へ、確定済みの負荷率を渡して燃料消費と出力更新を進める
        // Feeds the settled load rate to generators needing per-tick driving, advancing fuel and output
        internal void ConsumeContinuousGeneratorTicks()
        {
            var generators = _binding.ContinuousGenerators;
            var networkIndices = _binding.ContinuousGeneratorNetworkIndices;
            var states = _binding.Graph.NetworkStates;
            for (var i = 0; i < generators.Length; i++) generators[i].ConsumeGeneratorTick(states[networkIndices[i]].NetworkLoadRate);
        }

        // このtickに計算し直した網の歯車へ、状態変化の通知を促す
        // Prompts state-change notification on the gears of networks recomputed this tick
        internal void NotifySteppedGearStates()
        {
            var graph = _binding.Graph;
            for (var n = 0; n < graph.NetworkCount; n++)
            {
                if (!_binding.SteppedNetworks[n]) continue;
                for (var m = graph.NetworkGearStarts[n]; m < graph.NetworkGearStarts[n + 1]; m++) _binding.Gears[graph.NetworkGears[m]].NotifyStateChanged();
            }
        }
    }
}
```

- [ ] **Step 6: `GearTickUpdater` を載せ替える**

`moorestech_server/Assets/Scripts/Game.Gear/Common/GearTickUpdater.cs` の全体:

```csharp
using System;
using Game.Gear.Sync.Diff;
using UniRx;

namespace Game.Gear.Common
{
    // 歯車tickの唯一の入口。溜まった外部入力を網へ書いて需給を計算し、過負荷判定・発電機の毎tick駆動・状態通知を順に行う
    // Sole entry point of the gear tick: writes accumulated inputs into the graph and settles supply-demand, then overload checks, per-tick generator driving and state notification
    public class GearTickUpdater
    {
        private readonly GearNetworkDatastore _gearNetworkDatastore;
        private readonly Subject<GearTickDiff> _onTickDiffPublished = new();

        // このtickの計算に使った外部入力の変化。記録器の入れ物をそのまま持つので、次のUpdateまで有効
        // The input changes used by this tick's computation; it is the recorder's own instance, valid until the next Update
        private GearTickDiff _tickDiff = new();

        // tick本体の最後に1回流れる。差分を送る側はこれを購読し、連番つきで送る
        // Fires once at the end of the tick body; the sender subscribes and sends the diff with a sequence id
        public IObservable<GearTickDiff> OnTickDiffPublished => _onTickDiffPublished;

        public GearTickUpdater(GearNetworkDatastore gearNetworkDatastore)
        {
            _gearNetworkDatastore = gearNetworkDatastore;
        }

        public void Update()
        {
            // 網は前tickの末尾で作り直し済み。ここでは適用済みの網だけを計算する
            // Networks were rebuilt at the previous tick end; only applied networks are computed here
            _tickDiff = _gearNetworkDatastore.StepWithPendingInputs();

            // 需給確定後に過負荷を判定し、発電機の燃料消費と出力更新を進める(ここでの出力変化は次tickの差分に載る)
            // Check overloads on settled values, then advance generator fuel and output (output changes here ride the next tick's diff)
            _gearNetworkDatastore.TickOverloadChecks();
            _gearNetworkDatastore.ConsumeContinuousGeneratorTicks();
            _gearNetworkDatastore.NotifySteppedGearStates();
        }

        public void PublishTickDiff()
        {
            _onTickDiffPublished.OnNext(_tickDiff);
        }
    }
}
```

- [ ] **Step 7: 旧い計算のファイルを消す**

```bash
git rm moorestech_server/Assets/Scripts/Game.Gear/Tick/GearDemandSnapshot.cs moorestech_server/Assets/Scripts/Game.Gear/Tick/GearDemandSnapshot.cs.meta \
  moorestech_server/Assets/Scripts/Game.Gear/Tick/GearDemandSnapshotUpdater.cs moorestech_server/Assets/Scripts/Game.Gear/Tick/GearDemandSnapshotUpdater.cs.meta \
  moorestech_server/Assets/Scripts/Game.Gear/Tick/GearNetworkPowerCalculator.cs moorestech_server/Assets/Scripts/Game.Gear/Tick/GearNetworkPowerCalculator.cs.meta \
  moorestech_server/Assets/Scripts/Game.Gear/Tick/GearNetworkRotationCache.cs moorestech_server/Assets/Scripts/Game.Gear/Tick/GearNetworkRotationCache.cs.meta \
  moorestech_server/Assets/Scripts/Game.Gear/Tick/GearRotationTraversalBuilder.cs moorestech_server/Assets/Scripts/Game.Gear/Tick/GearRotationTraversalBuilder.cs.meta \
  moorestech_server/Assets/Scripts/Game.Gear/Topology/GearConnectedComponentFinder.cs moorestech_server/Assets/Scripts/Game.Gear/Topology/GearConnectedComponentFinder.cs.meta \
  moorestech_server/Assets/Scripts/Game.Gear/Topology/GearNetworkTopologyBuildResult.cs moorestech_server/Assets/Scripts/Game.Gear/Topology/GearNetworkTopologyBuildResult.cs.meta \
  moorestech_server/Assets/Scripts/Game.Gear/Topology/GearNetworkTopologyMap.cs moorestech_server/Assets/Scripts/Game.Gear/Topology/GearNetworkTopologyMap.cs.meta
```

`Tick/` に残るのは `GearNetworkRuntimeState.cs` と `IGearOverloadTickTarget.cs`。

- [ ] **Step 8: 歯車コンポーネントを直す**

`Game.Block/Blocks/Gear/GearEnergyTransformerComponent.cs`（`using Game.Gear.Simulation;` を足す）。フィールド `_torqueRequestRate` を消し、次の2つのプロパティを足す:

```csharp
        public GearSimConsumption SimConsumption { get; }

        // 具体コンポーネントから変更要求される要求トルク倍率
        // Torque request rate pushed by concrete components
        public float TorqueRequestRate { get; private set; } = 1f;
```

コンストラクタの `_consumption = consumption;` の次の行に `SimConsumption = GearSimConsumption.FromMaster(consumption);` を足す。`SetTorqueRequestRate`・`GetRequiredTorque`・`GetCurrentOperatingRate` を次にする:

```csharp
        public void SetTorqueRequestRate(float rate)
        {
            // 倍率が変わったときのみ所属networkへ需要変化を通知し再計算をスケジュールする
            // Notify the owning network of the demand change only when the rate actually changes, scheduling recalculation
            if (Mathf.Approximately(TorqueRequestRate, rate)) return;
            TorqueRequestRate = rate;
            ServerContext.GetService<IGearNetworkDatastore>().NotifyConsumerDemandChanged(this);
        }
```

```csharp
        // 歯車網の計算と同じ式・同じ係数・同じ倍率で要求トルクを出す(overrideさせない。網の計算と食い違うため)
        // The required torque from the same formula, coefficients and rate as the gear simulation (not overridable, or it would disagree with the simulation)
        public Torque GetRequiredTorque(RPM rpm, bool isClockwise)
        {
            return new Torque(GearSimTorqueFormula.CalcConsumerTorque(SimConsumption, rpm.AsPrimitive(), TorqueRequestRate));
        }

        // 現在のRPMとトルクに対する出力倍率を計算する
        // Calculate output scaling for the current RPM and torque
        public virtual float GetCurrentOperatingRate()
        {
            return _consumption == null ? 0f : GearConsumptionCalculator.CalcOperatingRate(_consumption, CurrentRpm, CurrentTorque, TorqueRequestRate);
        }
```

`Game.Block/Blocks/GearChainPole/GearChainPoleComponent.cs`（`using Game.Gear.Simulation;` を足す）。このファイルは今 198 行なので、足す行と同じだけ `GetRequiredTorque` を縮めて 200 行以内に収める。コンストラクタの `_param = param;` の次の行に `SimConsumption = GearSimConsumption.FromMaster(param.GearConsumption);` を足し、今の `GetRequiredTorque`（コメント2行を含む6行）を次の4行に置き換える:

```csharp
        // チェーンポールは要求倍率を持たない(常に1)。要求トルクはマスタの gearConsumption の式どおり
        // A chain pole has no request rate (always 1); its required torque follows the master gearConsumption formula
        public GearSimConsumption SimConsumption { get; }
        public float TorqueRequestRate => 1f;
        public Torque GetRequiredTorque(RPM rpm, bool isClockwise) => new(GearSimTorqueFormula.CalcConsumerTorque(SimConsumption, rpm.AsPrimitive(), TorqueRequestRate));
```

書き換えた後に `wc -l moorestech_server/Assets/Scripts/Game.Block/Blocks/GearChainPole/GearChainPoleComponent.cs` で 200 以下を確かめる（足すのは using 1行・コンストラクタ1行・上の5行、減るのは元の `GetRequiredTorque` の6行と、その直前後の空行のうち余る分）。200 を超える場合は、`GetGearConnects` の中のコメント2行（「コネクタ経由の隣接接続にチェーン接続を加えて返す」）を、メソッド名から読める説明なので消して収める。

`Game.Block/Blocks/Gear/FuelGearGeneratorComponent.cs` の `ConsumeGeneratorTick`:

```csharp
        public void ConsumeGeneratorTick(float networkLoadRate)
        {
            BlockException.CheckDestroy(this);

            var changed = _stateService.TryUpdate(networkLoadRate, out var newRpm, out var newTorque);

            // 出力の値が実際に動いたtickは必ず網へ知らせる。網は知らされた値だけで計算するので、閾値未満の変化も落とさない
            // Every tick the output value actually moves is reported to the network; the network computes only from reported values, so sub-threshold moves are not dropped
            var outputMoved = newRpm.AsPrimitive() != GenerateRpm.AsPrimitive() || newTorque.AsPrimitive() != GenerateTorque.AsPrimitive();
            GenerateRpm = newRpm;
            GenerateTorque = newTorque;
            if (outputMoved) ServerContext.GetService<IGearNetworkDatastore>().NotifyGeneratorOutputChanged(this);

            if (changed || newRpm.AsPrimitive() > 0f)
            {
                _onChangeBlockState.OnNext(Unit.Default);
            }
        }
```

`ElectricToGearGeneratorComponent`・`SimpleGearGeneratorComponent`・テスト用の `SimpleGearGeneratorExtension` は `NotifyGeneratorOutputChanged(this)` / `(component)` の引数が `IGearGenerator` を実装しているので変更なしでコンパイルが通る。

- [ ] **Step 9: DI に `IGearNetworkLookup` を足す**

`Server.Boot/Composition/GameplayServiceRegistration.cs` の 112 行（`IGearNetworkDatastore` の登録）の次の行に足す（`using Game.Gear.Sync;` を足す）:

```csharp
            services.AddSingleton<IGearNetworkLookup>(provider => provider.GetRequiredService<GearNetworkDatastore>());
```

- [ ] **Step 10: テスト補助と既存テストを新しい内部構造に合わせる**

`Tests/Util/GearNetworkDatastoreReflectionTestUtil.cs` の `InstanceFlags`・`GetTopologyMap`・`GetNetworksWithoutFlush` を次にする（他のメソッドは変えない）:

```csharp
        private const BindingFlags InstanceFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        // 適用済みの網(網の配列と実体の対応)。作り直しのたびに別の個体になる
        // The applied binding (graph arrays plus object binding); a different instance after every rebuild
        public static object GetTopologyMap(GearNetworkDatastore datastore)
        {
            return GetRequiredField<object>(datastore, "_binding");
        }

        public static IReadOnlyDictionary<GearNetworkId, GearNetwork> GetNetworksWithoutFlush(GearNetworkDatastore datastore)
        {
            var networks = GetRequiredField<GearNetwork[]>(GetTopologyMap(datastore), "Networks");
            return networks.ToDictionary(network => network.NetworkId);
        }
```

`Tests/UnitTest/Game/GearTopology/GearNetworkTestDirtyRebuild.cs` の `FakeGear`（`using Game.Gear.Simulation;` と `using Mooresmaster.Model.GearConnectOptionModule;` を足す）。接続の向きの情報を網の作り直しが読むようになったので、`default`（null）でなく実体を渡す。インターフェースに足した2つも実装する:

```csharp
            public static void ConnectEachOther(FakeGear a, FakeGear b)
            {
                a._connections.Add(new GearConnect(b, new GearConnectOption(false, null), new GearConnectOption(false, null)));
                b._connections.Add(new GearConnect(a, new GearConnectOption(false, null), new GearConnectOption(false, null)));
            }

            public GearSimConsumption SimConsumption => GearSimConsumption.None;
            public float TorqueRequestRate => 1f;
```

`Tests/CombinedTest/Core/Gear/SimpleGearServiceNotifyStateChangedTest.cs:59`: `NotifyGeneratorOutputChanged` の引数の型が `IGearGenerator` になったので、渡す値の取り方を替える（このテストは Task 9 で消すが、このタスクのコミット時点でコンパイルが通る形にする）:

```csharp
            var generator = generatorBlock.GetComponent<IGearGenerator>();
```

`Tests/CombinedTest/Core/Gear/GearOverloadBreakageTest.cs` の `FixedCurrentGearTransformer`（`IGearEnergyTransformer` の偽物）に、インターフェースへ足した2つを実装する（`using Game.Gear.Simulation;` を足す）。`GetRequiredTorque` の行の次に足す:

```csharp
            public GearSimConsumption SimConsumption => GearSimConsumption.None;
            public float TorqueRequestRate => 1f;
```

`uloop compile` がほかの `IGearEnergyTransformer` の実装（テストの偽物）を報告したら、同じ2行を足す。

- [ ] **Step 10a: 接続が両方向であることを確かめる**

新しい計算は「接続は両方向にある」ことを前提にしている（片側だけだと、網の分かれ方が歯車の番号で変わる。Task 2 で、別の網へ出ていく接続をたどらない歯止めと、作り直し時のエラーログを入れてある）。本番の接続の張り方を読んで確かめる:

- コネクタ経由: `grep -rn "ConnectedTargets" moorestech_server/Assets/Scripts/Game.Block/Component --include=*.cs` で `BlockConnectorComponent` が接続を足す・外す箇所を開き、ブロックAの `ConnectedTargets` にBを足すとき、Bの `ConnectedTargets` にもAを足しているか（設置・撤去の両方）。
- チェーン: `GearChainPoleComponent.TryAddChainConnection` の呼び出し元（`Server.Protocol/PacketResponse/Util/GearChain/GearChainSystemUtil.cs`）が両方の柱に対して呼んでいるか。`GearChainPoleComponent.Destroy` は相手側の接続も外している（`targetPole.TryRemoveChainConnection(BlockInstanceId, out _)`）。

両方向になっていれば、確かめた箇所（ファイルと行）をこのタスクのコミットメッセージの本文に書く。片側だけになる経路が見つかった場合は、歯車網の作り直しで `[GearNetwork] gear … connects to gear … but not the other way round` のエラーログが出る。その経路を直すのはこの計画の範囲外なので、見つけた経路を報告して止まる（黙って接続を補わない。補うと旧実装と網の分かれ方が変わる）。

- [ ] **Step 10b: 登録順・接続の追加順に結果が依存しないことのテストを書く**

`moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearTopology/GearNetworkOrderIndependenceTest.cs`:

```csharp
using System.Collections.Generic;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Mooresmaster.Model.GearConnectOptionModule;
using NUnit.Framework;

namespace Tests.UnitTest.Game.GearTopology
{
    // 同じ世界を、歯車の登録順と接続の追加順を変えて作っても、回転比とハッシュが同じになることを確かめる(Dictionary・HashSet の列挙順に結果が依存しない)
    // Verifies the same world built with different gear registration and connection insertion orders yields the same ratios and hash (no dependence on Dictionary or HashSet enumeration order)
    public class GearNetworkOrderIndependenceTest
    {
        [Test]
        public void 登録順と接続の追加順を変えても回転比とハッシュが同じ()
        {
            var forward = BuildAndTick(false);
            var reversed = BuildAndTick(true);

            Assert.AreEqual(forward.hash, reversed.hash, "state hash");
            CollectionAssert.AreEqual(forward.rpms, reversed.rpms, "rpm of each gear by id");
            CollectionAssert.AreEqual(forward.clockwise, reversed.clockwise, "direction of each gear by id");
            // 場面が空振りでないこと(輪の中の歯車が実際に回っている)
            // The scenario is not a no-op (gears in the cycle actually turn)
            Assert.AreEqual(10f, forward.rpms[2]);
        }

        // 発電機(1)—歯車(2)—歯車(3)—歯車(4)—発電機(1) の噛み合いの輪(偶数なので矛盾しない)と、歯車(3)から伸びるシャフト(5)、離れた歯車(6)
        // A meshing cycle generator(1) - gear(2) - gear(3) - gear(4) - generator(1) (even, so consistent), a shaft(5) off gear(3), and a detached gear(6)
        private static (uint hash, float[] rpms, bool[] clockwise) BuildAndTick(bool reverseOrder)
        {
            var gears = new Dictionary<int, OrderTestTransformer>
            {
                [1] = new OrderTestGenerator(1),
                [2] = new OrderTestGear(2),
                [3] = new OrderTestGear(3),
                [4] = new OrderTestGear(4),
                [5] = new OrderTestTransformer(5),
                [6] = new OrderTestGear(6),
            };

            var links = new List<(int a, int b, bool isReverse)> { (1, 2, true), (2, 3, true), (3, 4, true), (4, 1, true), (3, 5, false) };
            if (reverseOrder) links.Reverse();
            foreach (var (a, b, isReverse) in links)
            {
                // 逆順のときは、接続を張る向きも入れ替える(各歯車の接続リストの並びが変わる)
                // In reverse order the direction of adding is swapped too (the order inside each gear's connection list changes)
                if (reverseOrder) Connect(gears[b], gears[a], isReverse);
                else Connect(gears[a], gears[b], isReverse);
            }

            var datastore = new GearNetworkDatastore();
            var ids = new List<int> { 1, 2, 3, 4, 5, 6 };
            if (reverseOrder) ids.Reverse();
            foreach (var id in ids) datastore.AddGear(gears[id]);
            datastore.RebuildIfDirty();
            new GearTickUpdater(datastore).Update();

            var rpms = new float[7];
            var clockwise = new bool[7];
            for (var id = 1; id <= 6; id++)
            {
                Assert.IsTrue(datastore.TryGetGearNetwork(new BlockInstanceId(id), out var network));
                network.TryResolveRotation(new BlockInstanceId(id), out var rpm, out clockwise[id]);
                rpms[id] = rpm.AsPrimitive();
            }
            return (datastore.ComputeStateHash(), rpms, clockwise);
        }

        private static void Connect(OrderTestTransformer a, OrderTestTransformer b, bool isReverse)
        {
            a.Connections.Add(new GearConnect(b, new GearConnectOption(isReverse, null), new GearConnectOption(isReverse, null)));
            b.Connections.Add(new GearConnect(a, new GearConnectOption(isReverse, null), new GearConnectOption(isReverse, null)));
        }

        // 歯の無い歯車(シャフト)。歯車・発電機の偽物の土台でもある
        // A toothless gear (a shaft); also the base of the fake gear and generator
        private class OrderTestTransformer : IGearEnergyTransformer
        {
            public readonly List<GearConnect> Connections = new();

            public OrderTestTransformer(int id)
            {
                BlockInstanceId = new BlockInstanceId(id);
            }

            public BlockInstanceId BlockInstanceId { get; }
            public RPM CurrentRpm => new(0);
            public Torque CurrentTorque => new(0);
            public bool IsCurrentClockwise => true;
            public bool IsDestroy { get; private set; }
            public GearSimConsumption SimConsumption => GearSimConsumption.None;
            public float TorqueRequestRate => 1f;
            public Torque GetRequiredTorque(RPM rpm, bool isClockwise) => new(0);
            public void NotifyStateChanged() { }
            public List<GearConnect> GetGearConnects() => Connections;
            public void Destroy() => IsDestroy = true;
        }

        // 歯10の歯車
        // A 10-tooth gear
        private class OrderTestGear : OrderTestTransformer, IGear
        {
            public OrderTestGear(int id) : base(id) { }
            public int TeethCount => 10;
        }

        // 歯10・10rpm・トルク100 の発電機
        // A 10-tooth generator at 10 rpm and torque 100
        private sealed class OrderTestGenerator : OrderTestGear, IGearGenerator
        {
            public OrderTestGenerator(int id) : base(id) { }
            public RPM GenerateRpm => new(10f);
            public Torque GenerateTorque => new(100f);
            public bool GenerateIsClockwise => true;
            public bool RequiresContinuousTick => false;
            public void ConsumeGeneratorTick(float networkLoadRate) { }
        }
    }
}
```

（期待値: 番号2と4は 10rpm・反時計回り、番号3と5は 10rpm・時計回り、番号6は発電機の無い網で 0rpm。）

- [ ] **Step 11: コンパイルし、特性テストと歯車まわりの既存テストが通ることを確認する**

Run: `uloop compile --project-path ./moorestech_client`
Expected: ErrorCount 0

Run（特性テスト。正解は Task 1 で固定したもの。**`GearCharacterizationGolden.cs` を書き換えてはいけない**）:
`uloop run-tests --project-path ./moorestech_client --filter-type class --filter-value "Tests.CombinedTest.Core.Gear.Characterization.GearCharacterizationTest"`
Expected: 4 件 PASS

Run（歯車・歯車ベルト・歯車機械・変換機・リプレイ決定性）:
`uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Gear|BeltThroughput|SnapshotReplay|IdlePowerRate|PumpDrainingSteadyState" --timeout-seconds 1500`
Expected: 全件 PASS（`GearNetworkOrderIndependenceTest` を含む）。歯車網の作り直しで `[GearNetwork] gear … connects to gear … but not the other way round` のエラーログが出てテストが落ちた場合は、Step 10a の「片側だけになる経路が見つかった場合」として扱う

特性テストが落ちた場合は、落ちた行（`expected '…' but was '…'`）から旧実装との差を突き止めて Task 2・このタスクのコードを直す。正解の側を直さない。どうしても旧実装と同じ値にできない差が見つかったら、その行と原因を報告して止まる。

- [ ] **Step 12: コミットする**

```bash
git add -A moorestech_server/Assets/Scripts/Game.Gear moorestech_server/Assets/Scripts/Game.Block/Blocks/Gear moorestech_server/Assets/Scripts/Game.Block/Blocks/GearChainPole/GearChainPoleComponent.cs moorestech_server/Assets/Scripts/Server.Boot/Composition/GameplayServiceRegistration.cs moorestech_server/Assets/Scripts/Tests/Util/GearNetworkDatastoreReflectionTestUtil.cs moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearTopology moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear
git commit -m "refactor(gear): サーバーの歯車網を配列の計算へ載せ替える"
```

---

### Task 5: 歯車の差分・全量を送り、列車の束に歯車ハッシュを載せる

**Files:**
- Modify: `moorestech_server/Assets/Scripts/Server.Event/Server.Event.asmdef`（`references` に `"Game.Gear"` を足す）
- Create: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/GearNetworkSync/GearNetworkTickEventPacket.cs`
- Create: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/GearNetworkSync/GearNetworkFullSnapshotEventPacket.cs`
- Modify: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/TrainUnitTickDiffBundleEventPacket.cs:14-63,78-86,118-133`
- Modify: `moorestech_server/Assets/Scripts/Server.Util/MessagePack/TrainUnitTickDiffBundleMessagePack.cs:24-48`
- Modify: `moorestech_server/Assets/Scripts/Server.Boot/MasterTickUpdater.cs:20-21,120-122,139-140`
- Modify: `moorestech_server/Assets/Scripts/Server.Boot/Composition/SaveAndEventServiceRegistration.cs:83,170`
- Modify（テスト）: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/BeltTransportSync/BeltSyncPacketTestUtil.cs:84-131`、`BeltTransportSync/BeltTransportTickEventPacketTest.cs:98`、`FluidNetworkSync/FluidNetworkTickEventPacketTest.cs:97`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/GearNetworkSync/GearSyncPacketTestUtil.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/GearNetworkSync/GearNetworkTickEventPacketTest.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/GearNetworkSync/GearNetworkFullSnapshotEventPacketTest.cs`

**Interfaces:**
- Consumes: `Game.Gear.Sync.IGearNetworkLookup`（Task 4）、`GearTickUpdater.OnTickDiffPublished`・`PublishTickDiff()`（Task 4）、`GearNetworkTickDiffMessagePack`・`GearNetworkFullStateMessagePack`（Task 3）、`TrainUpdateService.GetCurrentTick()`・`NextTickSequenceId()`・`GetCurrentTickSequenceId()`・`IsHashBroadcastTick(uint)`、`EventProtocolProvider.AddBroadcastEvent(string, byte[])`・`AddEvent(int, string, byte[])`・`OnPlayerEventStreamRegistered`
- Produces:
  - `Server.Event.EventReceive.GearNetworkSync.GearNetworkTickEventPacket`（`const string TickDiffEventTag = "va:event:gearNetworkTickDiff"`、`const string RebuiltFullStateEventTag = "va:event:gearNetworkRebuiltFullState"`）
  - `Server.Event.EventReceive.GearNetworkSync.GearNetworkFullSnapshotEventPacket`（`const string EventTag = "va:event:gearNetworkFullSnapshot"`）
  - `TrainUnitTickDiffBundleMessagePack.GearNetworkHash`（`[Key(8)] uint`）。コンストラクタは `(uint serverTick, uint hashTickSequenceId, uint diffTickSequenceId, uint unitsHash, uint railGraphHash, uint beltTransportHash, uint fluidNetworkHash, uint gearNetworkHash, IReadOnlyList<TrainUpdateService.TrainTickDiffData> diffs)`
  - 1tickの連番: 列車diff=1・ベルト差分=2・流体差分=3・歯車差分=4・列車hash=5（作り直したtickは、ハッシュの前に作り直した系統の全量が1つずつ入る）
  - 登録時pushの並び: 列車の全量・レール・ベルトの全量・流体の全量・歯車の全量（5件。歯車は添字4）

**送る位置（`MasterTickUpdater`）:** 歯車の差分は、歯車tick（tick本体の先頭側）で取り出したものを、tick本体の最後・流体の差分の直後に送る。中身は歯車tickの時点で確定しており、送る位置を後ろにしても内容は変わらない（歯車tickの後に起きた入力の変化は記録器のもう一方の入れ物へ入り、次tickの差分になる）。流体の後ろに置くのは、既存の連番（列車diff=1・ベルト=2・流体=3）を動かさないため。

- [ ] **Step 1: `Server.Event` から `Game.Gear` を参照できるようにし、歯車の2つのイベントパケットを書く**

`moorestech_server/Assets/Scripts/Server.Event/Server.Event.asmdef` の `references` の配列に `"Game.Gear"` を足す（`"Game.Fluid"` の行の次。今は `Game.Gear` への参照が無く、下の2ファイルがコンパイルできない）:

```json
    "Game.Fluid",
    "Game.Gear",
```

`"Game.Fluid"` の行が配列の最後（後ろにカンマが無い）なら、`"Game.Fluid",` にしてから `"Game.Gear"` を最後に足す。

`moorestech_server/Assets/Scripts/Server.Event/EventReceive/GearNetworkSync/GearNetworkTickEventPacket.cs`:

```csharp
using Game.Context;
using Game.Gear.Common;
using Game.Gear.Sync;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.Message;
using Game.Train.Unit;
using MessagePack;
using UniRx;

namespace Server.Event.EventReceive.GearNetworkSync
{
    // tick本体の最後に、そのtickの歯車の外部入力の変化を列車の連番を1つ使って全員へ送る。差分が空でも送り、クライアントが複製を1tick進める合図になる
    // At the end of the tick body, broadcasts that tick's gear input changes under one train sequence id; sent even when empty, as the client's cue to advance its replica one tick
    // 網をtick末尾で作り直したら、境界ハッシュより前に作り直し後の全量を次の連番で送る。クライアントは同tickの差分を再生した後にこの全量で複製を組み直す
    // When the networks are rebuilt at the tick end, the rebuilt full state goes out under the next sequence id before the boundary hash; the client replays that tick's diff, then re-assembles its replica from this full state
    public sealed class GearNetworkTickEventPacket : IBootInitializable
    {
        public const string TickDiffEventTag = "va:event:gearNetworkTickDiff";
        public const string RebuiltFullStateEventTag = "va:event:gearNetworkRebuiltFullState";

        private readonly EventProtocolProvider _eventProtocolProvider;
        private readonly IGearNetworkLookup _gearNetworkLookup;
        private readonly GearTickUpdater _gearTickUpdater;
        private readonly TrainUpdateService _trainUpdateService;

        public GearNetworkTickEventPacket(
            EventProtocolProvider eventProtocolProvider,
            IGearNetworkLookup gearNetworkLookup,
            GearTickUpdater gearTickUpdater,
            TrainUpdateService trainUpdateService)
        {
            _eventProtocolProvider = eventProtocolProvider;
            _gearNetworkLookup = gearNetworkLookup;
            _gearTickUpdater = gearTickUpdater;
            _trainUpdateService = trainUpdateService;
        }

        public void Load()
        {
            _gearTickUpdater.OnTickDiffPublished.Subscribe(OnTickDiffPublished);
            _gearNetworkLookup.OnTopologyRebuilt.Subscribe(_ => OnTopologyRebuilt());

            #region Internal

            void OnTopologyRebuilt()
            {
                var message = new GearNetworkFullStateMessagePack(_trainUpdateService.GetCurrentTick(), _trainUpdateService.NextTickSequenceId(), _gearNetworkLookup.CaptureFullState());
                _eventProtocolProvider.AddBroadcastEvent(RebuiltFullStateEventTag, MessagePackSerializer.Serialize(message));
            }

            #endregion
        }

        // 連番はそれぞれ1つ消費する。割り当てた連番は必ず送る(送らないと欠番になりクライアントが止まる)
        // Each send consumes one sequence id, and an issued id is always sent (an unsent one is a gap that stops the client)
        private void OnTickDiffPublished(GearTickDiff diff)
        {
            // 差分の入れ物は次の歯車tickで使い回されるので、この場で通信形へ写す
            // The diff instance is reused at the next gear tick, so it is copied into the wire form right here
            var message = new GearNetworkTickDiffMessagePack(_trainUpdateService.GetCurrentTick(), _trainUpdateService.NextTickSequenceId(), diff);
            _eventProtocolProvider.AddBroadcastEvent(TickDiffEventTag, MessagePackSerializer.Serialize(message));
        }
    }
}
```

`moorestech_server/Assets/Scripts/Server.Event/EventReceive/GearNetworkSync/GearNetworkFullSnapshotEventPacket.cs`:

```csharp
using Game.Context;
using Game.Gear.Sync;
using Game.Gear.Sync.Message;
using Game.Train.Unit;
using MessagePack;
using UniRx;

namespace Server.Event.EventReceive.GearNetworkSync
{
    // 接続登録時に、歯車網の全量をその接続へ送る。列車・ベルト・流体の全量と同じく、連番は消費せず発行済み最新の値をウォーターマークとして載せる(他の接続に欠番を作らない)
    // On connection registration, pushes the gear full state to that connection; like the train, belt and fluid snapshots it consumes no sequence id and carries the latest issued id as a watermark (no gaps for other connections)
    // 登録はtick末尾(入力の一括適用の中)で起きる。その時点の網は直前の歯車tickを終えた状態で、溜まっている入力は次tickの差分で届く
    // Registration happens at the tick end (inside the batched input apply); the graph is then the state after the last gear tick, and the pending inputs arrive with the next tick's diff
    public sealed class GearNetworkFullSnapshotEventPacket : IBootInitializable
    {
        public const string EventTag = "va:event:gearNetworkFullSnapshot";

        private readonly EventProtocolProvider _eventProtocolProvider;
        private readonly IGearNetworkLookup _gearNetworkLookup;
        private readonly TrainUpdateService _trainUpdateService;

        public GearNetworkFullSnapshotEventPacket(
            EventProtocolProvider eventProtocolProvider,
            IGearNetworkLookup gearNetworkLookup,
            TrainUpdateService trainUpdateService)
        {
            _eventProtocolProvider = eventProtocolProvider;
            _gearNetworkLookup = gearNetworkLookup;
            _trainUpdateService = trainUpdateService;
        }

        public void Load()
        {
            _eventProtocolProvider.OnPlayerEventStreamRegistered.Subscribe(PushFullSnapshot);
        }

        private void PushFullSnapshot(int playerId)
        {
            var message = new GearNetworkFullStateMessagePack(_trainUpdateService.GetCurrentTick(), _trainUpdateService.GetCurrentTickSequenceId(), _gearNetworkLookup.CaptureFullState());
            _eventProtocolProvider.AddEvent(playerId, EventTag, MessagePackSerializer.Serialize(message));
        }
    }
}
```

- [ ] **Step 2: 列車の束に歯車ハッシュを足す**

`Server.Util/MessagePack/TrainUnitTickDiffBundleMessagePack.cs`: `FluidNetworkHash` の下にプロパティを足し、コンストラクタの引数 `fluidNetworkHash` の次に `uint gearNetworkHash` を足して代入する:

```csharp
        // 歯車網の全量ハッシュ。流体と同じtickの値で、間引きtickはuint.MaxValueのダミー
        // The gear network full-state hash for the same tick as the fluid; uint.MaxValue as a dummy on skipped ticks
        [Key(8)] public uint GearNetworkHash { get; set; }
```

```csharp
            uint fluidNetworkHash,
            uint gearNetworkHash,
            IReadOnlyList<TrainUpdateService.TrainTickDiffData> diffs)
        {
            ServerTick = serverTick;
            HashTickSequenceId = hashTickSequenceId;
            DiffTickSequenceId = diffTickSequenceId;
            UnitsHash = unitsHash;
            RailGraphHash = railGraphHash;
            BeltTransportHash = beltTransportHash;
            FluidNetworkHash = fluidNetworkHash;
            GearNetworkHash = gearNetworkHash;
            Diffs = BuildDiffs(diffs);
        }
```

`Server.Event/EventReceive/TrainUnitTickDiffBundleEventPacket.cs`（`using Game.Gear.Sync;` を足す）: フィールド `private readonly IGearNetworkLookup _gearNetworkLookup;` と、コンストラクタの末尾の引数 `IGearNetworkLookup gearNetworkLookup`（代入 `_gearNetworkLookup = gearNetworkLookup;`）を足す。クラス先頭のコメントの「列車・レール・ベルト・流体」を「列車・レール・ベルト・流体・歯車」（英語は `train, rail, belt, fluid and gear`）にする。`OnHashTick`・束の生成・`HashTickState` を次にする:

```csharp
        private void OnHashTick(TrainUpdateService.HashStateEventData hashStateEventData)
        {
            var hashTickSequenceId = _trainUpdateService.NextTickSequenceId();

            // 間引きtickはベルト・流体・歯車もダミー。本物のtickだけ今の組と網をその場でハッシュする
            // A skipped tick is a dummy for the belt, fluid and gear too; only a real tick hashes the current assembly and networks on the spot
            var isRealHashTick = TrainUpdateService.IsHashBroadcastTick(hashStateEventData.Tick);
            var beltTransportHash = isRealHashTick ? _beltTransportLookup.ComputeStateHash() : TrainUnitHashStateMessagePack.DummyHash;
            var fluidNetworkHash = isRealHashTick ? _fluidNetworkLookup.CurrentStateHash : TrainUnitHashStateMessagePack.DummyHash;
            var gearNetworkHash = isRealHashTick ? _gearNetworkLookup.ComputeStateHash() : TrainUnitHashStateMessagePack.DummyHash;
            _hashStatesByTick[hashStateEventData.Tick] = new HashTickState(
                hashStateEventData.UnitsHash,
                hashStateEventData.RailGraphHash,
                beltTransportHash,
                fluidNetworkHash,
                gearNetworkHash,
                hashTickSequenceId);
        }
```

```csharp
            var messagePack = new TrainUnitTickDiffBundleMessagePack(
                diffTick,
                hashState.HashTickSequenceId,
                diffTickSequenceId,
                hashState.UnitsHash,
                hashState.RailGraphHash,
                hashState.BeltTransportHash,
                hashState.FluidNetworkHash,
                hashState.GearNetworkHash,
                diffs);
```

```csharp
        private readonly struct HashTickState
        {
            public uint UnitsHash { get; }
            public uint RailGraphHash { get; }
            public uint BeltTransportHash { get; }
            public uint FluidNetworkHash { get; }
            public uint GearNetworkHash { get; }
            public uint HashTickSequenceId { get; }

            public HashTickState(uint unitsHash, uint railGraphHash, uint beltTransportHash, uint fluidNetworkHash, uint gearNetworkHash, uint hashTickSequenceId)
            {
                UnitsHash = unitsHash;
                RailGraphHash = railGraphHash;
                BeltTransportHash = beltTransportHash;
                FluidNetworkHash = fluidNetworkHash;
                GearNetworkHash = gearNetworkHash;
                HashTickSequenceId = hashTickSequenceId;
            }
        }
```

（クライアントの `TrainUnitTickDiffBundleEventNetworkHandler` と `TickSyncClientRig` は束の新しいプロパティをまだ読まないが、コンストラクタを呼んでいないのでコンパイルは通る。読む側は Task 6。）

- [ ] **Step 3: `MasterTickUpdater` に送信位置を足し、DI に登録する**

`Server.Boot/MasterTickUpdater.cs` の `_fluidTickUpdater.PublishTickDiff();` の直後に足す:

```csharp
            // 歯車の差分は歯車tickで取り出し済み。流体の差分の後に送り、既存の連番(列車diff・ベルト・流体)の並びを動かさない
            // The gear diff was already taken at the gear tick; it is sent after the fluid diff so the existing id order (train diff, belt, fluid) stays put
            _gearTickUpdater.PublishTickDiff();
```

同じファイルのコメント2か所を直す。クラス先頭（20〜21行）の「…ブロック更新→ベルト搬送)」は変えず、139〜140行の境界のコメントを次にする:

```csharp
            // 境界: 操作の適用と再構築まで終えた状態で列車・レール・ベルト・流体・歯車のハッシュを出し、tick番号を進める。再構築したベルト・流体・歯車の全量はハッシュより前に送られている
            // Boundary: emit the train, rail, belt, fluid and gear hashes from the state after input and rebuilds, and advance the tick; rebuilt belt, fluid and gear full states were already sent before the hash
```

`Server.Boot/Composition/SaveAndEventServiceRegistration.cs`: 83 行の次に `using Server.Event.EventReceive.GearNetworkSync;` を足し、`services.AddSingleton<FluidNetworkFullSnapshotEventPacket>();` の次の2行に足す（登録時pushは登録順に飛ぶので、歯車の全量は流体の全量の後・5件目になる）:

```csharp
            services.AddSingleton<GearNetworkTickEventPacket>();
            services.AddSingleton<GearNetworkFullSnapshotEventPacket>();
```

- [ ] **Step 4: 既存の同期テストの連番数と登録push数を5系統に合わせる**

`Tests/CombinedTest/Server/PacketTest/Event/BeltTransportSync/BeltSyncPacketTestUtil.cs`（`using Game.Gear.Sync.Message;` と `using Server.Event.EventReceive.GearNetworkSync;` を足す）。`CollectSequenceIds` の流体の2つの分岐の後に足す:

```csharp
                else if (eventMessagePack.Tag == GearNetworkTickEventPacket.TickDiffEventTag)
                {
                    var diff = MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(eventMessagePack.Payload);
                    Add(diff.ServerTick, diff.TickSequenceId);
                }
                else if (eventMessagePack.Tag == GearNetworkTickEventPacket.RebuiltFullStateEventTag)
                {
                    var full = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(eventMessagePack.Payload);
                    Add(full.ServerTick, full.TickSequenceId);
                }
```

同じファイルの定数とそのコメント:

```csharp
        // 毎tickの連番は列車diff・ベルト差分・流体差分・歯車差分・列車hashの5つ。作り直したtickは作り直した系統の全量が1つずつ足される
        // Every tick issues five ids (train diff, belt diff, fluid diff, gear diff, train hash); a rebuilt tick adds one full state per rebuilt system
        public const int SequenceIdsPerTick = 5;
```

`BeltTransportSync/BeltTransportTickEventPacketTest.cs:98` と `FluidNetworkSync/FluidNetworkTickEventPacketTest.cs:97` の `Assert.AreEqual(4, initial.Count, "initial pushes");` を `Assert.AreEqual(5, initial.Count, "initial pushes");` にする（その次の行の `initial[2]` / `initial[3]` は変えない。ベルトと流体の位置は動かない）。

ベルト・流体の2つの連番テスト（`EveryTickSendsOne…`）は、作り直したtickの全量の数を `AssertNoSequenceGaps(sequenceIdsByTick, rebuiltTicks, 1)` で渡している。ベルト・パイプの設置は歯車の登録を変えないので歯車の全量は増えず、`1` のままでよい。流体のテストは世界に歯車ポンプと発電機を含むが、作り直しを起こすのはパイプの設置だけなので同じ。

- [ ] **Step 5: 歯車の同期テスト用の世界を書く**

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/GearNetworkSync/GearSyncPacketTestUtil.cs`:

```csharp
using System;
using Core.Master;
using Core.Update;
using Game.Block.Blocks.Gear;
using Game.Block.Interface;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using Game.Gear.Sync.Replica;
using Game.Gear.Sync.State;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Boot.Loop;
using Server.Event;
using Server.Event.EventReceive.GearNetworkSync;
using Tests.Module.TestMod;
using Tests.Util;
using UnityEngine;

namespace Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync
{
    // 歯車の同期テストが共有する世界: 歯車機械と発電機(入力が変わる網)と、発電機—シャフト—大歯車—小歯車(作り直す網)
    // The world shared by the gear sync tests: a gear machine with a generator (the network whose inputs change) and generator - shaft - big gear - small gear (the network that gets rebuilt)
    public static class GearSyncPacketTestUtil
    {
        public const int WarmUpTicks = 8;
        public static readonly Vector3Int ShaftPosition = new(10, 0, 1);

        public static ServiceProvider CreateServer()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            return serviceProvider;
        }

        // 返り値は、入力を変える側の発電機
        // Returns the generator whose output the tests change
        public static SimpleGearGeneratorComponent BuildGearWorldAndWarmUp()
        {
            Place(ForUnitTestModBlockId.GearMachine, Vector3Int.zero);
            var generator = Place(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(0, 0, 1)).GetComponent<SimpleGearGeneratorComponent>();
            Place(ForUnitTestModBlockId.InfinityTorqueSimpleGearGenerator, new Vector3Int(10, 0, 0));
            Place(ForUnitTestModBlockId.Shaft, ShaftPosition);
            Place(ForUnitTestModBlockId.BigGear, new Vector3Int(9, -1, 2));
            Place(ForUnitTestModBlockId.Teeth10RequireTorqueTestGear, new Vector3Int(12, 0, 2));
            generator.SetGenerateRpm(10f);
            generator.SetGenerateTorque(100f);
            for (var i = 0; i < WarmUpTicks; i++) GameUpdater.UpdateOneTick();
            Assert.Greater(generator.CurrentRpm.AsPrimitive(), 0f, "the machine network is turning after the warm-up");
            return generator;
        }

        public static GearNetworkFullState CaptureServer()
        {
            return ServerContext.GetService<GearNetworkDatastore>().CaptureFullState();
        }

        public static uint ServerHash()
        {
            return ServerContext.GetService<GearNetworkDatastore>().ComputeStateHash();
        }

        public static uint HashOf(GearNetworkReplica replica)
        {
            return GearNetworkStateHash.Compute(replica.Graph);
        }

        public static bool IsGearTickEvent(EventMessagePack eventMessagePack)
        {
            return eventMessagePack.Tag == GearNetworkTickEventPacket.TickDiffEventTag || eventMessagePack.Tag == GearNetworkTickEventPacket.RebuiltFullStateEventTag;
        }

        private static IBlock Place(BlockId blockId, Vector3Int position)
        {
            Assert.IsTrue(ServerContext.WorldBlockDatastore.TryAddBlock(blockId, position, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var block), $"placed {blockId} at {position}");
            return block;
        }

        // tick末尾(別スレッド処理の流し込み)でシャフトを撤去または置き直し、歯車網の作り直しを起こす
        // Removes or re-places the shaft at the tick end (the other-thread drain), triggering a gear network rebuild
        public sealed class ToggleShaftAtTickEnd : IServerThreadAction
        {
            private readonly bool _remove;

            public ToggleShaftAtTickEnd(bool remove)
            {
                _remove = remove;
            }

            public void Run()
            {
                if (_remove) ServerContext.WorldBlockDatastore.RemoveBlock(ShaftPosition, BlockRemoveReason.ManualRemove);
                else Place(ForUnitTestModBlockId.Shaft, ShaftPosition);
            }

            public void OnServerStopped() { }
        }
    }
}
```

- [ ] **Step 6: 歯車の差分・全量・ハッシュのテストを書く**

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/GearNetworkSync/GearNetworkTickEventPacketTest.cs`:

```csharp
using System.Collections.Generic;
using System.Linq;
using Core.Update;
using Game.Block.Blocks.Gear;
using Game.Gear.Sync.Message;
using Game.Gear.Sync.Replica;
using Game.Train.Unit;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot.Loop;
using Server.Event;
using Server.Event.EventReceive;
using Server.Event.EventReceive.GearNetworkSync;
using Server.Util.MessagePack;
using Tests.CombinedTest.Server.PacketTest.Event.BeltTransportSync;
using Tests.Util;
using static Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync.GearSyncPacketTestUtil;

namespace Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync
{
    // 歯車の差分が毎tick1件・連番の欠番なしで送られ、tick末尾で作り直したtickは差分の後・ハッシュの前に全量が続き、イベントだけで進む複製がサーバーと列車束のハッシュに一致するか
    // Whether per-tick gear diffs go out once per tick with gapless sequence ids, a tick rebuilt at its end follows the diff with a full state before the hash, and a replica driven only by events matches the server and the train bundle hashes
    public class GearNetworkTickEventPacketTest
    {
        private const int PlayerId = 1;
        private const int TickCount = 60;

        // 12回目: 発電機を止める / 20回目: 発電機を再開 / 24回目: シャフト撤去(作り直し) / 41回目: シャフトを置き直す(作り直し)
        // Iteration 12 stops the generator, 20 restarts it, 24 removes the shaft (rebuild), 41 re-places it (rebuild)
        private const int StopIteration = 12;
        private const int RestartIteration = 20;
        private const int RemoveIteration = 24;
        private const int ReplaceIteration = 41;

        [Test]
        public void EveryTickSendsOneGearDiffWithGaplessSequenceIdsAndRebuiltFullStateBeforeHash()
        {
            var serviceProvider = CreateServer();
            var generator = BuildGearWorldAndWarmUp();
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();
            var actionQueue = serviceProvider.GetService<ServerThreadActionQueue>();
            var sink = EventTestUtil.RegisterCaptureSink(serviceProvider, PlayerId);

            var sequenceIdsByTick = new Dictionary<uint, List<uint>>();
            var expectedRebuiltTicks = new List<uint>();
            var rebuiltTicks = new List<uint>();
            var diffsWithGeneratorOutputs = 0;
            for (var i = 1; i <= TickCount; i++)
            {
                DriveIteration(i, generator, trainUpdateService, actionQueue, expectedRebuiltTicks);
                GameUpdater.UpdateOneTick();
                var tick = trainUpdateService.GetCurrentTick() - 1;
                var events = sink.TakeAll();
                BeltSyncPacketTestUtil.CollectSequenceIds(events, sequenceIdsByTick);

                // 毎tick差分が1件、そのtickの番号で届く。作り直したtickだけ、その後に作り直し後の全量が続く
                // Each tick carries exactly one diff stamped with that tick; only a rebuilt tick follows it with the rebuilt full state
                var gearEvents = events.Where(IsGearTickEvent).ToList();
                Assert.AreEqual(GearNetworkTickEventPacket.TickDiffEventTag, gearEvents[0].Tag, $"diff first at tick {tick}");
                if (gearEvents.Count == 2)
                {
                    Assert.AreEqual(GearNetworkTickEventPacket.RebuiltFullStateEventTag, gearEvents[1].Tag, $"full state after the diff at tick {tick}");
                    var full = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(gearEvents[1].Payload);
                    Assert.AreEqual(tick, full.ServerTick, "rebuilt full state tick");
                    Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(full.ToFullState(), out var rebuilt), "rebuilt full state assembles");
                    Assert.AreEqual(ServerHash(), HashOf(rebuilt), "rebuilt full state equals the server");
                    rebuiltTicks.Add(tick);
                }
                else Assert.AreEqual(1, gearEvents.Count, $"gear events at tick {tick}");
                var diffMessage = MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(gearEvents[0].Payload);
                Assert.AreEqual(tick, diffMessage.ServerTick, "diff tick");
                if (0 < diffMessage.GeneratorGearIndices.Length) diffsWithGeneratorOutputs++;
            }

            CollectionAssert.AreEqual(expectedRebuiltTicks, rebuiltTicks, "rebuilt ticks");
            Assert.AreEqual(2, diffsWithGeneratorOutputs, "the stop and the restart are each sent once");

            // 各tickは列車のdiff・ベルト差分・流体差分・歯車差分・列車のhashの5つ。シャフトの増減は歯車網だけを作り直すので、作り直したtickは歯車の全量だけを足した6つ
            // Each tick holds five ids (train diff, belt diff, fluid diff, gear diff, train hash); adding or removing the shaft rebuilds only the gear networks, so a rebuilt tick holds six with only the gear full state
            Assert.AreEqual(TickCount - 1, BeltSyncPacketTestUtil.AssertNoSequenceGaps(sequenceIdsByTick, rebuiltTicks, 1), "fully observed ticks");
        }

        [Test]
        public void ReplicaDrivenOnlyByEventsMatchesServerAndBundleGearHashes()
        {
            var serviceProvider = CreateServer();
            var generator = BuildGearWorldAndWarmUp();
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();
            var actionQueue = serviceProvider.GetService<ServerThreadActionQueue>();

            // 登録時のpushを捨てずに受け、5件目の歯車全量から複製を組む
            // Keep the registration push and assemble the replica from the fifth event, the gear full state
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(PlayerId, sink);
            var initial = sink.TakeAll();
            Assert.AreEqual(5, initial.Count, "initial pushes");
            Assert.AreEqual(GearNetworkFullSnapshotEventPacket.EventTag, initial[4].Tag);
            var snapshot = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(initial[4].Payload);
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(snapshot.ToFullState(), out var replica));
            // 登録時の全量は直前のtickを終えた状態。水位のtickは次に回るtickなので、複製のハッシュはその1つ前に対応する
            // The registration full state is the state after the previous tick; its watermark tick is the one about to run, so the replica hash belongs to the tick before
            var replicaHashByTick = new Dictionary<uint, uint> { [snapshot.ServerTick - 1] = HashOf(replica) };

            var expectedRebuiltTicks = new List<uint>();
            var rebuilds = 0;
            var realHashesChecked = 0;
            var dummyHashesChecked = 0;
            for (var i = 1; i <= TickCount; i++)
            {
                DriveIteration(i, generator, trainUpdateService, actionQueue, expectedRebuiltTicks);
                GameUpdater.UpdateOneTick();
                foreach (var eventMessagePack in sink.TakeAll()) Apply(eventMessagePack);

                var tick = trainUpdateService.GetCurrentTick() - 1;
                Assert.IsTrue(replicaHashByTick.ContainsKey(tick), $"replica advanced to tick {tick}");
                Assert.AreEqual(ServerHash(), replicaHashByTick[tick], $"replica hash at tick {tick}");
            }

            Assert.AreEqual(expectedRebuiltTicks.Count, rebuilds, "replica re-assembled once per rebuild");
            Assert.Greater(realHashesChecked, 0, "real gear hashes compared");
            Assert.Greater(dummyHashesChecked, 0, "dummy gear hashes compared");

            #region Internal

            void Apply(EventMessagePack eventMessagePack)
            {
                if (eventMessagePack.Tag == TrainUnitTickDiffBundleEventPacket.EventTag) CheckBundleHash(MessagePackSerializer.Deserialize<TrainUnitTickDiffBundleMessagePack>(eventMessagePack.Payload));
                else if (eventMessagePack.Tag == GearNetworkTickEventPacket.TickDiffEventTag) ApplyDiff(MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(eventMessagePack.Payload));
                else if (eventMessagePack.Tag == GearNetworkTickEventPacket.RebuiltFullStateEventTag) Reassemble(MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(eventMessagePack.Payload));
            }

            // 束はtick n-1の歯車ハッシュを載せる。間引きtickはダミー、本物は複製がtick n-1を処理した直後のハッシュと一致する
            // A bundle carries the gear hash of tick n-1; a skipped tick is the dummy, a real one equals the replica hash right after it processed tick n-1
            void CheckBundleHash(TrainUnitTickDiffBundleMessagePack bundle)
            {
                var hashTick = bundle.ServerTick - 1;
                if (!TrainUpdateService.IsHashBroadcastTick(hashTick))
                {
                    Assert.AreEqual(uint.MaxValue, bundle.GearNetworkHash, $"dummy gear hash for tick {hashTick}");
                    dummyHashesChecked++;
                    return;
                }
                Assert.IsTrue(replicaHashByTick.ContainsKey(hashTick), $"replica processed tick {hashTick} before its hash bundle");
                Assert.AreEqual(replicaHashByTick[hashTick], bundle.GearNetworkHash, $"gear hash for tick {hashTick}");
                realHashesChecked++;
            }

            void ApplyDiff(GearNetworkTickDiffMessagePack message)
            {
                Assert.IsTrue(replica.Tick(message.ToDiff()), $"replica consistent at tick {message.ServerTick}");
                replicaHashByTick[message.ServerTick] = HashOf(replica);
            }

            void Reassemble(GearNetworkFullStateMessagePack message)
            {
                Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(message.ToFullState(), out replica), "rebuilt full state assembles");
                replicaHashByTick[message.ServerTick] = HashOf(replica);
                rebuilds++;
            }

            #endregion
        }

        // 場面を進める: 発電機の停止・再開(入力の差分)と、シャフトの撤去・置き直し(作り直し)
        // Drives the scenario: stopping and restarting the generator (input diffs) and removing and re-placing the shaft (rebuilds)
        private static void DriveIteration(int iteration, SimpleGearGeneratorComponent generator, TrainUpdateService trainUpdateService, ServerThreadActionQueue actionQueue, List<uint> expectedRebuiltTicks)
        {
            if (iteration == StopIteration) generator.SetGenerateRpm(0f);
            if (iteration == RestartIteration) generator.SetGenerateRpm(10f);
            if (iteration != RemoveIteration && iteration != ReplaceIteration) return;
            Assert.IsTrue(actionQueue.TryEnqueue(new ToggleShaftAtTickEnd(iteration == RemoveIteration)), "shaft change queued for the tick end");
            expectedRebuiltTicks.Add(trainUpdateService.GetCurrentTick());
        }
    }
}
```

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/GearNetworkSync/GearNetworkFullSnapshotEventPacketTest.cs`:

```csharp
using System.Linq;
using Core.Update;
using Game.Gear.Sync.Message;
using Game.Gear.Sync.Replica;
using Game.Train.Unit;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Event;
using Server.Event.EventReceive.GearNetworkSync;
using static Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync.GearSyncPacketTestUtil;

namespace Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync
{
    // 接続登録時に歯車の全量がその接続にだけ1件届き、連番を消費しないか
    // Whether registration pushes exactly one gear full state to that connection only, consuming no sequence id
    public class GearNetworkFullSnapshotEventPacketTest
    {
        private const int OtherPlayerId = 1;
        private const int JoiningPlayerId = 2;

        [Test]
        public void RegistrationPushesOneCurrentGearSnapshotToThatPlayerOnly()
        {
            var serviceProvider = CreateServer();
            BuildGearWorldAndWarmUp();
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();
            var other = EventTestUtil.RegisterCaptureSink(serviceProvider, OtherPlayerId);

            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(JoiningPlayerId, sink);

            var snapshots = sink.Events.Where(e => e.Tag == GearNetworkFullSnapshotEventPacket.EventTag).ToList();
            Assert.AreEqual(1, snapshots.Count, "gear snapshots pushed to the joining player");
            var message = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(snapshots[0].Payload);
            Assert.AreEqual(6, message.GearBlockInstanceIds.Length, "all six gears of the world are in the snapshot");
            Assert.IsTrue(GearNetworkReplicaAssembler.TryAssemble(message.ToFullState(), out var replica));
            Assert.AreEqual(ServerHash(), HashOf(replica), "the snapshot equals the server");
            Assert.AreEqual(trainUpdateService.GetCurrentTick(), message.ServerTick, "server tick");
            Assert.AreEqual(trainUpdateService.GetCurrentTickSequenceId(), message.TickSequenceId, "watermark");
            Assert.IsFalse(other.Events.Any(e => e.Tag == GearNetworkFullSnapshotEventPacket.EventTag), "other players get no snapshot");
        }

        [Test]
        public void RegistrationPushDoesNotConsumeSequenceId()
        {
            var serviceProvider = CreateServer();
            BuildGearWorldAndWarmUp();
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();

            // tickの境界では連番は0に戻っている。登録pushはそれを進めず、次tickの番号付け(列車diff=1・ベルト=2・流体=3・歯車=4)もずれない
            // At the tick boundary the counter is back at 0; the registration push does not advance it, and the next tick's numbering (train diff 1, belt 2, fluid 3, gear 4) is unshifted
            Assert.AreEqual(0u, trainUpdateService.GetCurrentTickSequenceId(), "no id issued at the boundary");
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(JoiningPlayerId, sink);

            Assert.AreEqual(1, sink.Events.Count(e => e.Tag == GearNetworkFullSnapshotEventPacket.EventTag), "gear snapshot pushed");
            Assert.AreEqual(0u, trainUpdateService.GetCurrentTickSequenceId(), "sequence id after the push");
            sink.TakeAll();
            GameUpdater.UpdateOneTick();
            var gearEvent = sink.Events.Single(IsGearTickEvent);
            Assert.AreEqual(GearNetworkTickEventPacket.TickDiffEventTag, gearEvent.Tag, "a non-rebuilding tick sends only the diff");
            Assert.AreEqual(4u, MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(gearEvent.Payload).TickSequenceId, "gear diff takes sequence id 4");
        }
    }
}
```

（`EventTestUtil`・`CapturedEventSink` の名前空間は `Tests.CombinedTest.Server.PacketTest.Event`。このフォルダはその子なので `using` は要らない。）

- [ ] **Step 7: コンパイルしテストを実行して通ることを確認する**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Tests\.CombinedTest\.Server\.PacketTest\.Event\.(GearNetworkSync|FluidNetworkSync|BeltTransportSync)\." --timeout-seconds 1500`
Expected: ErrorCount 0 / 全件 PASS（歯車 4 件を含む）

- [ ] **Step 8: コミットしない（Task 6 と1つのコミットにする）**

この時点では、クライアントの順序待ちキューが歯車の連番（4）を受け取る口を持たないので、クライアント側の既存の同期テスト（`Client.Tests.BeltTransport`・`Client.Tests.FluidNetwork`）が落ちる。途中のコミットを赤にしないため、**ここではコミットせず、続けて Task 6 を実装し、Task 6 の最後のステップで Task 5 の変更も一緒にコミットする。**

---

### Task 6: クライアントで歯車の複製を受け取り、検証器に歯車ハッシュを通す

**Files:**
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/GearNetworkClientCache.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/Network/GearNetworkEventNetworkHandler.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/Network/GearNetworkTickDiffBufferedEvent.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/Network/GearNetworkRebuiltFullStateBufferedEvent.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Train/Network/TrainTickHashState.cs`（全体を置き換え）
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Train/Network/TrainUnitFutureMessageBuffer.cs:52,70`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Train/Network/TrainUnitTickDiffBundleEventNetworkHandler.cs:57-63`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Train/View/TrainUnitHashVerifier.cs:1-40,73-110`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Train/Network/Diagnostics/TrainSynchronizationDiagnosticReport.cs:28-55`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Train/Network/Diagnostics/TrainSynchronizationDiagnostics.cs:105`
- Create: `moorestech_client/Assets/Scripts/Client.Starter/Registration/TickSyncReplicaRegistration.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Starter/Registration/MainGameInteractionRegistration.cs:193-211`（tick同期の登録の塊を上の新ファイルへ移す）
- Modify: `moorestech_client/Assets/Scripts/Client.Starter/Registration/MainGameModelRegistration.cs:133`
- Modify（テスト）: `moorestech_client/Assets/Scripts/Client.Tests/BeltTransport/TickSyncClientRig.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/GearNetwork/GearNetworkEventNetworkHandlerTest.cs`

**Interfaces:**
- Consumes: Task 3 の `GearNetworkReplica`・`GearNetworkReplicaAssembler.TryAssemble`・`GearNetworkStateHash.Compute`・`GearTickDiff`・`GearNetworkFullState`・`GearNetworkFullStateMessagePack`・`GearNetworkTickDiffMessagePack`、Task 2 の `GearSimGraph.TryGetGearIndex`・`ReadGear`・`GearRotationReading`、Task 5 の `GearNetworkTickEventPacket.TickDiffEventTag`・`RebuiltFullStateEventTag`・`GearNetworkFullSnapshotEventPacket.EventTag`・`TrainUnitTickDiffBundleMessagePack.GearNetworkHash`。既存の `TrainUnitFutureMessageBuffer.EnqueueEvent(uint, uint, ITrainTickBufferedEvent)`・`StopRetainingFutureMessages(string)`、`TrainSynchronizationDiagnostics.RecordReceived(string, uint, uint)`・`RecordReplicaDivergence(ulong, string)`、`TrainTickUnifiedIdUtility.CreateTickUnifiedId(uint, uint)`、`IInitialEventApplyWaitTarget.WaitForInitialApplyAsync()`
- Produces:
  - `Client.Game.InGame.GearNetwork.GearNetworkClientCache`（`GearNetworkReplica Replica { get; private set; }`、`int ReplicaVersion`、`int ReplicaTickVersion`、`GearNetworkReplica ReadableReplica`（最後に計算を済ませた複製。「計算済みか」はこれ1本で表す。計算済みの複製がまだ無い間は null。網を作り直した直後の、まだ計算していない複製はここに出さない。表示とUIの読み出しは必ずこちらを読む）、`IObservable<int> OnReplicaVersionChanged`、`bool ApplyFullState(GearNetworkFullState fullState)`、`bool ApplyTickDiff(GearTickDiff diff)`、`uint ComputeCurrentHash()`、`bool TryReadGear(BlockInstanceId blockInstanceId, out GearRotationReading reading)`、`bool TryReadNetwork(BlockInstanceId blockInstanceId, out GearNetworkInfo info)`）
  - `Client.Game.InGame.GearNetwork.Network.GearNetworkEventNetworkHandler`（コンストラクタ `(IVanillaApiEvent vanillaApiEvent, GearNetworkClientCache cache, TrainUnitFutureMessageBuffer futureMessageBuffer, TrainUnitTickState tickState, TrainSynchronizationDiagnostics diagnostics)`、`IInitializable, IDisposable, IInitialEventApplyWaitTarget`）
  - `TrainUnitFutureMessageBuffer.EnqueueHash(uint unitsHash, uint railGraphHash, uint beltTransportHash, uint fluidNetworkHash, uint gearNetworkHash, uint serverTick, uint tickSequenceId)`
  - `TrainTickHashState(uint unitsHash, uint railGraphHash, uint beltTransportHash, uint fluidNetworkHash, uint gearNetworkHash, uint serverTick, uint tickSequenceId)`・`GearNetworkHash`
  - `TrainSynchronizationHashComparison(uint localTrain, uint serverTrain, uint localRail, uint serverRail, uint localBelt, uint serverBelt, uint localFluid, uint serverFluid, uint localGear, uint serverGear)`・`LocalGearHash`・`ServerGearHash`
  - `TrainUnitHashVerifier` のコンストラクタ: `fluidNetworkCache` の次に `GearNetworkClientCache gearNetworkCache`
  - `TickSyncClientRig.GearCache`・`GearHandler`・`GearRebuiltFullStatesReceived`、`GearSnapshotPushIndex = 4`、`RegistrationPushCount = 5`

**止まり方（列車・ベルト・流体と同じ）:**
- 差分の再生が食い違った（`ApplyTickDiff` が false）→ 診断を残して `StopRetainingFutureMessages("GearNetworkReplicaDiverged")`。再同期しない。
- 作り直し後の全量が自己矛盾（`ApplyFullState` が false）→ 同じく `StopRetainingFutureMessages("GearNetworkRebuiltFullStateInconsistent")`。
- 4tickごとのハッシュが合わない → 既存の `TrainUnitHashVerifier` の経路で止まる（受信済みtickとの差が 200 を超えたら恒久停止）。
- 途中参加の全量が壊れている・組めない → 初回適用の完了通知を失敗にし `StopRetainingFutureMessages("GearNetworkInitialSnapshotFailed")` / `("GearNetworkInitialApplyFailed")`。

- [ ] **Step 1: `GearNetworkClientCache` を書く**

`moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/GearNetworkClientCache.cs`:

```csharp
using System;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.Replica;
using Game.Gear.Sync.State;
using UniRx;

namespace Client.Game.InGame.GearNetwork
{
    // クライアントが持つ歯車網の複製。全量で組み、毎tickの差分で進め、照合用のハッシュを出す
    // The client's replica of the gear networks: assembled from a full state, advanced by per-tick diffs, hashed for verification
    public sealed class GearNetworkClientCache
    {
        // 途中参加の全量が届くまでは無い。順序待ちの仕組みがその前のイベントを流さないので、差分が先に来ることは無い
        // Absent until the join-time full state arrives; the ordered buffer flushes nothing before it, so no diff can come first
        public GearNetworkReplica Replica { get; private set; }

        // 組み直しとtickで進む版。UIはこの版の変化で読み直す
        // Advances on re-assembly and tick; the UI re-reads on its change
        public int ReplicaVersion { get; private set; }

        // 差分で1tick計算した回だけ進む版。回転の表示はこの版の変化で値を押し込む
        // Advances only when a diff computed one tick; the rotation display pushes values on its change
        public int ReplicaTickVersion { get; private set; }

        // 表示とUIが読む複製。最後に計算を済ませた複製を指し、作り直し直後の計算前の複製(全部の網が回転数0)には差し替えない。作り直しが何tick続いても、毎tickの差分で計算した直後の複製がここに入る
        // The replica the views and UI read: the last one that has computed, never swapped to an uncomputed one right after a rebuild (every network at rpm 0); however many ticks rebuilds continue, each tick's just-computed replica lands here
        public GearNetworkReplica ReadableReplica { get; private set; }

        public IObservable<int> OnReplicaVersionChanged => _replicaVersionChanged;
        private readonly Subject<int> _replicaVersionChanged = new();

        // 全量が自己矛盾していたら複製を差し替えず false を返す(理由は組み立て側がログ済み)
        // Leaves the replica untouched and returns false when the full state contradicts itself (the assembler already logged why)
        public bool ApplyFullState(GearNetworkFullState fullState)
        {
            if (!GearNetworkReplicaAssembler.TryAssemble(fullState, out var replica)) return false;
            Replica = replica;
            ReplicaVersion++;
            _replicaVersionChanged.OnNext(ReplicaVersion);
            return true;
        }

        // サーバーと同じtickを再生する。falseは複製がサーバーと食い違った印
        // Replays the same tick as the server; false marks the replica as diverged from the server
        public bool ApplyTickDiff(GearTickDiff diff)
        {
            var consistent = Replica.Tick(diff);
            ReadableReplica = Replica;
            ReplicaVersion++;
            ReplicaTickVersion++;
            _replicaVersionChanged.OnNext(ReplicaVersion);
            return consistent;
        }

        public uint ComputeCurrentHash()
        {
            return GearNetworkStateHash.Compute(Replica.Graph);
        }

        // 歯車1つの今の回転。複製が無い間、歯車でないブロックは false
        // One gear's current rotation; false without a replica or for a block that is not a gear
        public bool TryReadGear(BlockInstanceId blockInstanceId, out GearRotationReading reading)
        {
            reading = GearRotationReading.Stopped;
            // silent-ok: 計算済みの複製がまだ無い間・歯車でないブロックは「歯車ではない」と答える / 複製の版の通知で読み手が読み直す
            if (ReadableReplica == null || !ReadableReplica.Graph.TryGetGearIndex(blockInstanceId.AsPrimitive(), out var gearIndex)) return false;
            reading = ReadableReplica.Graph.ReadGear(gearIndex);
            return true;
        }

        // 歯車が属する網の集計(需要・供給・稼働率・停止理由)。複製が無い間、歯車でないブロックは false
        // The aggregate (demand, supply, load rate, stop reason) of the network a gear belongs to; false without a replica or for a non-gear block
        public bool TryReadNetwork(BlockInstanceId blockInstanceId, out GearNetworkInfo info)
        {
            info = GearNetworkInfo.CreateEmpty();
            // silent-ok: 計算済みの複製がまだ無い間・歯車でないブロックは網に属さない / 複製の版の通知で読み手が読み直す
            if (ReadableReplica == null || !ReadableReplica.Graph.TryGetGearIndex(blockInstanceId.AsPrimitive(), out var gearIndex)) return false;
            info = ReadableReplica.Graph.ReadNetworkInfo(ReadableReplica.Graph.GearNetworkIndices[gearIndex]);
            return true;
        }
    }
}
```

- [ ] **Step 2: 順序待ちキューに載せる2つのイベントを書く**

`moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/Network/GearNetworkTickDiffBufferedEvent.cs`:

```csharp
using Client.Game.InGame.Train.Network;
using Client.Game.InGame.Train.Network.Diagnostics;
using Game.Gear.Sync.Diff;

namespace Client.Game.InGame.GearNetwork.Network
{
    // 列車の順序待ちキューに載る、1tick分の歯車差分。流された時点で複製をそのtickぶん進める
    // One tick's gear diff on the train's ordered buffer; advances the replica by that tick when flushed
    public sealed class GearNetworkTickDiffBufferedEvent : ITrainTickBufferedEvent
    {
        private readonly GearNetworkClientCache _cache;
        private readonly TrainUnitFutureMessageBuffer _futureMessageBuffer;
        private readonly TrainSynchronizationDiagnostics _diagnostics;
        private readonly ulong _tickUnifiedId;
        private readonly GearTickDiff _diff;

        public GearNetworkTickDiffBufferedEvent(GearNetworkClientCache cache, TrainUnitFutureMessageBuffer futureMessageBuffer, TrainSynchronizationDiagnostics diagnostics, ulong tickUnifiedId, GearTickDiff diff)
        {
            _cache = cache;
            _futureMessageBuffer = futureMessageBuffer;
            _diagnostics = diagnostics;
            _tickUnifiedId = tickUnifiedId;
            _diff = diff;
        }

        public void Apply()
        {
            // 再現できない入力は複製の食い違い。再同期はせず、列車と同じ恒久停止に入る(理由は適用側がログ済み)
            // An input the replica cannot take is a divergence; no resync, the same permanent stop as the train (the applier logged the reason)
            if (_cache.ApplyTickDiff(_diff)) return;
            _diagnostics.RecordReplicaDivergence(_tickUnifiedId, "GearNetwork");
            _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkReplicaDiverged");
        }
    }
}
```

`moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/Network/GearNetworkRebuiltFullStateBufferedEvent.cs`:

```csharp
using Client.Game.InGame.Train.Network;
using Client.Game.InGame.Train.Network.Diagnostics;
using Game.Gear.Sync.State;

namespace Client.Game.InGame.GearNetwork.Network
{
    // 列車の順序待ちキューに載る、網を作り直したtickの全量。流された時点で複製を全量から組み直す(そのtickの差分は先に再生済み)
    // The rebuilt tick's full state on the train's ordered buffer; re-assembles the replica from it when flushed (that tick's diff was already replayed)
    public sealed class GearNetworkRebuiltFullStateBufferedEvent : ITrainTickBufferedEvent
    {
        private readonly GearNetworkClientCache _cache;
        private readonly TrainUnitFutureMessageBuffer _futureMessageBuffer;
        private readonly TrainSynchronizationDiagnostics _diagnostics;
        private readonly ulong _tickUnifiedId;
        private readonly GearNetworkFullState _fullState;

        public GearNetworkRebuiltFullStateBufferedEvent(GearNetworkClientCache cache, TrainUnitFutureMessageBuffer futureMessageBuffer, TrainSynchronizationDiagnostics diagnostics, ulong tickUnifiedId, GearNetworkFullState fullState)
        {
            _cache = cache;
            _futureMessageBuffer = futureMessageBuffer;
            _diagnostics = diagnostics;
            _tickUnifiedId = tickUnifiedId;
            _fullState = fullState;
        }

        public void Apply()
        {
            // 自己矛盾した全量からは複製を組めない。古い複製のまま進めると次の差分の歯車番号がずれるので、列車と同じ恒久停止に入る
            // A self-contradicting full state cannot be assembled; going on with the old replica would shift the next diff's gear indices, so enter the same permanent stop as the train
            if (_cache.ApplyFullState(_fullState)) return;
            _diagnostics.RecordReplicaDivergence(_tickUnifiedId, "GearNetwork");
            _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkRebuiltFullStateInconsistent");
        }
    }
}
```

- [ ] **Step 3: 受信口 `GearNetworkEventNetworkHandler` を書く**

`moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/Network/GearNetworkEventNetworkHandler.cs`:

```csharp
using System;
using Client.Game.Common;
using Client.Game.InGame.Train.Network;
using Client.Game.InGame.Train.Network.Diagnostics;
using Client.Game.InGame.Train.Unit;
using Client.Network.API;
using Cysharp.Threading.Tasks;
using Game.Gear.Sync.Message;
using MessagePack;
using Server.Event.EventReceive.GearNetworkSync;
using VContainer.Unity;
using Debug = UnityEngine.Debug;

namespace Client.Game.InGame.GearNetwork.Network
{
    // 歯車網の3イベントを受ける。途中参加の全量は即時に複製を組み、毎tickの差分と作り直しの全量は列車の順序待ちキューへ載せて連番どおりに流す
    // Receives the three gear network events: the join-time full state assembles the replica at once, the per-tick diff and the rebuilt full state ride the train's ordered buffer and flush in sequence order
    // 連番の水位と列車tickの初期化は列車の全量ハンドラが持つ。歯車の全量は同じ登録pushで同じ水位を載せて届くので、ここでは初回同期の完了だけを告げる
    // The train's full snapshot handler owns the watermark and tick initialization; the gear full state arrives in the same registration push with the same watermark, so this only reports initial sync completion
    public sealed class GearNetworkEventNetworkHandler : IInitializable, IDisposable, IInitialEventApplyWaitTarget
    {
        private readonly IVanillaApiEvent _vanillaApiEvent;
        private readonly GearNetworkClientCache _cache;
        private readonly TrainUnitFutureMessageBuffer _futureMessageBuffer;
        private readonly TrainUnitTickState _tickState;
        private readonly TrainSynchronizationDiagnostics _diagnostics;
        private IDisposable _fullSnapshotSubscription;
        private IDisposable _tickDiffSubscription;
        private IDisposable _rebuiltFullStateSubscription;

        // 適用完了の通知口。列車・ベルト・流体と同じく、途中参加の全量の適用で満了・失敗で失格になる
        // Completion source for the apply; as with the train, belt and fluid, fulfilled by the join-time full state apply and failed on error
        private readonly UniTaskCompletionSource _initialApplyCompletion = new();

        public GearNetworkEventNetworkHandler(
            IVanillaApiEvent vanillaApiEvent,
            GearNetworkClientCache cache,
            TrainUnitFutureMessageBuffer futureMessageBuffer,
            TrainUnitTickState tickState,
            TrainSynchronizationDiagnostics diagnostics)
        {
            _vanillaApiEvent = vanillaApiEvent;
            _cache = cache;
            _futureMessageBuffer = futureMessageBuffer;
            _tickState = tickState;
            _diagnostics = diagnostics;
        }

        public void Initialize()
        {
            _fullSnapshotSubscription = _vanillaApiEvent.SubscribeEventResponse(GearNetworkFullSnapshotEventPacket.EventTag, HandleFullSnapshot);
            _tickDiffSubscription = _vanillaApiEvent.SubscribeEventResponse(GearNetworkTickEventPacket.TickDiffEventTag, HandleTickDiff);
            _rebuiltFullStateSubscription = _vanillaApiEvent.SubscribeEventResponse(GearNetworkTickEventPacket.RebuiltFullStateEventTag, HandleRebuiltFullState);
        }

        public UniTask WaitForInitialApplyAsync()
        {
            return _initialApplyCompletion.Task;
        }

        private void HandleFullSnapshot(byte[] payload)
        {
            // 外部境界: ネットワーク受信payloadのデシリアライズだけを隔離する。失敗は完了ソースへ畳み(畳まないと起動待ちが終わらない)、列車ごと同期を止める
            // External boundary isolating only the deserialization of the received payload; a failure is folded into the completion source (or the startup wait never ends) and stops the sync together with the train
            GearNetworkFullStateMessagePack message;
            try
            {
                message = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(payload);
            }
            catch (Exception deserializeException)
            {
                _initialApplyCompletion.TrySetException(deserializeException);
                Debug.LogError($"[GearNetworkSync] 途中参加の全量のデシリアライズに失敗しました: {deserializeException}");
                _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkInitialSnapshotFailed");
                return;
            }
            _diagnostics.RecordReceived("GearNetworkFullSnapshot", message.ServerTick, message.TickSequenceId);
            _tickState.SetMaxBufferedTickUnifiedId(TrainTickUnifiedIdUtility.CreateTickUnifiedId(message.ServerTick, message.TickSequenceId));
            if (!CanApplyInitialSnapshot()) return;

            // 自己矛盾した全量は組めない。複製が無いまま順序適用とハッシュ照合が進むと落ち続けるので、列車ごと同期を止める
            // A self-contradicting full state cannot be assembled; ordered applies and hash checks would keep failing without a replica, so stop the sync together with the train
            if (!_cache.ApplyFullState(message.ToFullState()))
            {
                _initialApplyCompletion.TrySetException(new InvalidOperationException("The join-time gear full state is inconsistent."));
                Debug.LogError("[GearNetworkSync] 途中参加の全量から複製を組み立てられませんでした（全量が自己矛盾。理由は直前のログ）");
                _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkInitialApplyFailed");
                return;
            }
            _initialApplyCompletion.TrySetResult();

            #region Internal

            bool CanApplyInitialSnapshot()
            {
                if (_initialApplyCompletion.Task.Status == UniTaskStatus.Pending) return true;
                // 失敗・恒久停止の理由は通知済み。完了済みの全量の再適用だけを説明する
                // Failure and permanent-stop reasons were already logged; explain only completed full-state rejection
                if (_initialApplyCompletion.Task.Status == UniTaskStatus.Succeeded && !_tickState.IsPermanentlyWaiting)
                    Debug.LogWarning("[GearNetworkSync] Ignored join-time full state after initial synchronization completed.");
                return false;
            }

            #endregion
        }

        private void HandleTickDiff(byte[] payload)
        {
            // 外部境界: 受信payloadのデシリアライズだけを隔離する。壊れた差分は黙って落とさず、列車ごと同期を止めて理由を残す
            // External boundary isolating only the deserialization of the received payload; a corrupt diff is not dropped silently but stops the sync together with the train, leaving the reason
            GearNetworkTickDiffMessagePack message;
            try
            {
                message = MessagePackSerializer.Deserialize<GearNetworkTickDiffMessagePack>(payload);
            }
            catch (Exception deserializeException)
            {
                Debug.LogError($"[GearNetworkSync] 歯車差分のデシリアライズに失敗しました: {deserializeException}");
                _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkTickDiffDeserializeFailed");
                return;
            }
            var tickUnifiedId = TrainTickUnifiedIdUtility.CreateTickUnifiedId(message.ServerTick, message.TickSequenceId);
            _futureMessageBuffer.EnqueueEvent(message.ServerTick, message.TickSequenceId, new GearNetworkTickDiffBufferedEvent(_cache, _futureMessageBuffer, _diagnostics, tickUnifiedId, message.ToDiff()));
        }

        private void HandleRebuiltFullState(byte[] payload)
        {
            // 外部境界: 受信payloadのデシリアライズだけを隔離する(HandleTickDiff と同じ扱い)
            // External boundary isolating only the deserialization of the received payload (handled like HandleTickDiff)
            GearNetworkFullStateMessagePack message;
            try
            {
                message = MessagePackSerializer.Deserialize<GearNetworkFullStateMessagePack>(payload);
            }
            catch (Exception deserializeException)
            {
                Debug.LogError($"[GearNetworkSync] 作り直し後の全量のデシリアライズに失敗しました: {deserializeException}");
                _futureMessageBuffer.StopRetainingFutureMessages("GearNetworkRebuiltFullStateDeserializeFailed");
                return;
            }
            var tickUnifiedId = TrainTickUnifiedIdUtility.CreateTickUnifiedId(message.ServerTick, message.TickSequenceId);
            _futureMessageBuffer.EnqueueEvent(message.ServerTick, message.TickSequenceId, new GearNetworkRebuiltFullStateBufferedEvent(_cache, _futureMessageBuffer, _diagnostics, tickUnifiedId, message.ToFullState()));
        }

        public void Dispose()
        {
            _fullSnapshotSubscription?.Dispose();
            _tickDiffSubscription?.Dispose();
            _rebuiltFullStateSubscription?.Dispose();
        }
    }
}
```

- [ ] **Step 4: 歯車ハッシュを5つ目として通す**

`Client.Game/InGame/Train/Network/TrainTickHashState.cs` の全体:

```csharp
namespace Client.Game.InGame.Train.Network
{
    // サーバーが1つの連番位置に載せた列車・レール・ベルト・流体・歯車のハッシュ。間引きtickは5つともダミー
    // The train, rail, belt, fluid and gear hashes the server put at one sequence position; a skipped tick carries the dummy for all five
    public readonly struct TrainTickHashState
    {
        public readonly uint UnitsHash;
        public readonly uint RailGraphHash;
        public readonly uint BeltTransportHash;
        public readonly uint FluidNetworkHash;
        public readonly uint GearNetworkHash;
        public readonly uint ServerTick;
        public readonly uint TickSequenceId;

        public TrainTickHashState(uint unitsHash, uint railGraphHash, uint beltTransportHash, uint fluidNetworkHash, uint gearNetworkHash, uint serverTick, uint tickSequenceId)
        {
            UnitsHash = unitsHash;
            RailGraphHash = railGraphHash;
            BeltTransportHash = beltTransportHash;
            FluidNetworkHash = fluidNetworkHash;
            GearNetworkHash = gearNetworkHash;
            ServerTick = serverTick;
            TickSequenceId = tickSequenceId;
        }

        public bool IsDummy =>
            UnitsHash == TrainUnitFutureMessageBuffer.DummyHash &&
            RailGraphHash == TrainUnitFutureMessageBuffer.DummyHash &&
            BeltTransportHash == TrainUnitFutureMessageBuffer.DummyHash &&
            FluidNetworkHash == TrainUnitFutureMessageBuffer.DummyHash &&
            GearNetworkHash == TrainUnitFutureMessageBuffer.DummyHash;
    }
}
```

`TrainUnitFutureMessageBuffer.cs`: `EnqueueHash` のシグネチャと、末尾の `new TrainTickHashState(` を次にする（本体のほかの行は変えない）:

```csharp
        public void EnqueueHash(uint unitsHash, uint railGraphHash, uint beltTransportHash, uint fluidNetworkHash, uint gearNetworkHash, uint serverTick, uint tickSequenceId)
```

```csharp
            _futureHashStates[messageTickUnifiedId] = new TrainTickHashState(unitsHash, railGraphHash, beltTransportHash, fluidNetworkHash, gearNetworkHash, serverTick, tickSequenceId);
```

`TrainUnitTickDiffBundleEventNetworkHandler.cs` の `EnqueueHash` 呼び出し:

```csharp
                _futureMessageBuffer.EnqueueHash(
                    bundleMessage.UnitsHash,
                    bundleMessage.RailGraphHash,
                    bundleMessage.BeltTransportHash,
                    bundleMessage.FluidNetworkHash,
                    bundleMessage.GearNetworkHash,
                    hashTick,
                    bundleMessage.HashTickSequenceId);
```

`Diagnostics/TrainSynchronizationDiagnosticReport.cs` の `TrainSynchronizationHashComparison`:

```csharp
    public sealed class TrainSynchronizationHashComparison
    {
        public readonly uint LocalTrainHash;
        public readonly uint ServerTrainHash;
        public readonly uint LocalRailHash;
        public readonly uint ServerRailHash;
        public readonly uint LocalBeltHash;
        public readonly uint ServerBeltHash;
        public readonly uint LocalFluidHash;
        public readonly uint ServerFluidHash;
        public readonly uint LocalGearHash;
        public readonly uint ServerGearHash;

        public bool HasMismatch =>
            LocalTrainHash != ServerTrainHash || LocalRailHash != ServerRailHash || LocalBeltHash != ServerBeltHash || LocalFluidHash != ServerFluidHash || LocalGearHash != ServerGearHash;

        public TrainSynchronizationHashComparison(uint localTrain, uint serverTrain, uint localRail, uint serverRail, uint localBelt, uint serverBelt, uint localFluid, uint serverFluid, uint localGear, uint serverGear)
        {
            LocalTrainHash = localTrain;
            ServerTrainHash = serverTrain;
            LocalRailHash = localRail;
            ServerRailHash = serverRail;
            LocalBeltHash = localBelt;
            ServerBeltHash = serverBelt;
            LocalFluidHash = localFluid;
            ServerFluidHash = serverFluid;
            LocalGearHash = localGear;
            ServerGearHash = serverGear;
        }
    }
```

`Diagnostics/TrainSynchronizationDiagnostics.cs:105` の警告文の末尾に歯車を足す:

```csharp
                var comparison = hashes == null ? "" : $", train(client={hashes.LocalTrainHash}, server={hashes.ServerTrainHash}), rail(client={hashes.LocalRailHash}, server={hashes.ServerRailHash}), belt(client={hashes.LocalBeltHash}, server={hashes.ServerBeltHash}), fluid(client={hashes.LocalFluidHash}, server={hashes.ServerFluidHash}), gear(client={hashes.LocalGearHash}, server={hashes.ServerGearHash})";
```

`Train/View/TrainUnitHashVerifier.cs`（`using Client.Game.InGame.GearNetwork;` を足す）: フィールド `private readonly GearNetworkClientCache _gearNetworkCache;`、コンストラクタ引数（`fluidNetworkCache` の次）`GearNetworkClientCache gearNetworkCache`、代入 `_gearNetworkCache = gearNetworkCache;` を足す。クラス先頭のコメントを「Train/Rail/Belt/Fluid/Gearのhash gate判定を担当する」「Handles train/rail/belt/fluid/gear hash gate checks.」にする。`ResolveComparison` の末尾と `IsSameServerHash` を次にする:

```csharp
                return new TrainSynchronizationHashComparison(
                    _trainCache.ComputeCurrentHash(), message.UnitsHash,
                    _railGraphCache.ComputeCurrentHash(), message.RailGraphHash,
                    _beltTransportCache.ComputeCurrentHash(), message.BeltTransportHash,
                    _fluidNetworkCache.CurrentHash, message.FluidNetworkHash,
                    _gearNetworkCache.ComputeCurrentHash(), message.GearNetworkHash);
```

```csharp
            static bool IsSameServerHash(in TrainTickHashState a, in TrainTickHashState b)
            {
                return a.UnitsHash == b.UnitsHash && a.RailGraphHash == b.RailGraphHash && a.BeltTransportHash == b.BeltTransportHash && a.FluidNetworkHash == b.FluidNetworkHash && a.GearNetworkHash == b.GearNetworkHash;
            }
```

- [ ] **Step 5: DI に登録する**

`Client.Starter/Registration/MainGameInteractionRegistration.cs` は今 215 行で、200 行の上限を既に超えている。ここへ足さず、tick同期（列車・ベルト・流体・歯車の複製と、その受け口・表示）の登録の塊を新しいファイルへ移し、歯車の登録はそこへ足す。

`moorestech_client/Assets/Scripts/Client.Starter/Registration/TickSyncReplicaRegistration.cs` を作り、`MainGameInteractionRegistration.cs` の 193〜211 行（`builder.Register<TrainUnitClientCache>(Lifetime.Singleton);` から `builder.Register<TrainUnitHashVerifier>(Lifetime.Singleton).As<ITrainUnitHashTickGate>();` までの連続した19行。間のコメントも含む）を、順番を変えずにそのまま `Register` の中へ移す。歯車の1行は流体の2行の後に足す:

```csharp
using VContainer;
using VContainer.Unity;

namespace Client.Starter.Registration
{
    // tick同期(列車・ベルト・流体・歯車の複製と、順序待ち・検証器・表示)のDI登録。MainGameInteractionRegistration から呼ぶ
    // DI registration of the tick sync (train, belt, fluid and gear replicas plus the ordered buffer, verifier and views); called from MainGameInteractionRegistration
    public static class TickSyncReplicaRegistration
    {
        public static void Register(IContainerBuilder builder)
        {
            builder.Register<TrainUnitClientCache>(Lifetime.Singleton);
            builder.Register<BeltSegmentExitStatisticsTable>(Lifetime.Singleton);
            builder.Register<BeltTransportClientCache>(Lifetime.Singleton);
            builder.Register<AddressableBeltItemObjectFactory>(Lifetime.Singleton).As<IBeltItemObjectFactory>().As<ISkitEntityObjectControl>();
            builder.Register<CameraBeltItemViewpoint>(Lifetime.Singleton).As<IBeltItemViewpoint>();
            builder.Register<BeltItemObjectPresenter>(Lifetime.Singleton);
            builder.Register<BlockGameObjectBeltMergeCellCoverFactory>(Lifetime.Singleton).As<IBeltMergeCellCoverFactory>();
            builder.Register<BeltMergeCellCoverPresenter>(Lifetime.Singleton);
            builder.Register<FluidNetworkClientCache>(Lifetime.Singleton);
            builder.Register<FluidPipeWaterLevelPresenter>(Lifetime.Singleton);
            builder.Register<GearNetworkClientCache>(Lifetime.Singleton);
            builder.Register<TrainUnitTickState>(Lifetime.Singleton);
            builder.Register<Client.Game.InGame.Entity.Removal.TrainCarRemovalRequests>(Lifetime.Singleton);
            builder.RegisterInstance(new TrainSynchronizationDiagnosticWriter(TrainSynchronizationDiagnosticDirectory.Resolve()));
            builder.Register<TrainSynchronizationDiagnostics>(Lifetime.Singleton);
            builder.Register<TrainUnitFutureMessageBuffer>(Lifetime.Singleton);
            builder.Register<TrainUnitSnapshotApplier>(Lifetime.Singleton);
            builder.Register<TrainUnitVisualUpdateSystem>(Lifetime.Singleton);
            builder.Register<TrainUnitClientSimulator>(Lifetime.Singleton).AsSelf().As<ITickable>();
            builder.Register<TrainUnitHashVerifier>(Lifetime.Singleton).As<ITrainUnitHashTickGate>();
        }
    }
}
```

（`Register` の中身は、元の19行をそのままの順で移し、`FluidPipeWaterLevelPresenter` の次に `GearNetworkClientCache` の1行を足したもの。元の19行のどこかに上と違う行・コメントがあれば、実ファイルの行を正として移す。移した行が使う `using`（`Client.Game.InGame.Train.*`・`Client.Game.InGame.BeltTransport.*`・`Client.Game.InGame.FluidNetwork.*` など）を `MainGameInteractionRegistration.cs` から写し、`using Client.Game.InGame.GearNetwork;` を足す。元のファイルで未使用になった `using` は消す。）

`MainGameInteractionRegistration.cs` の移した19行の位置には、次の1行だけを置く（`PauseMenuGameUiRegistration.Register(builder);` と同じ呼び方）:

```csharp
            TickSyncReplicaRegistration.Register(builder);
```

`wc -l moorestech_client/Assets/Scripts/Client.Starter/Registration/MainGameInteractionRegistration.cs` で 200 以下（215 − 19 + 1 = 197 前後）を確かめる。登録の順番は変わらない（同じ位置で同じ順に登録される）。

`Client.Starter/Registration/MainGameModelRegistration.cs`（`using Client.Game.InGame.GearNetwork.Network;` を足し、`builder.RegisterEntryPoint<FluidNetworkEventNetworkHandler>();` の次の行に）:

```csharp
            builder.RegisterEntryPoint<GearNetworkEventNetworkHandler>();
```

`IInitialEventApplyWaitTarget` の待ち合わせは、`FluidNetworkEventNetworkHandler` が `RegisterEntryPoint` だけで拾われているのと同じ経路で拾われる。`grep -rn "IInitialEventApplyWaitTarget" moorestech_client/Assets/Scripts --include=*.cs` で待ち合わせ側を確かめ、`FluidNetworkEventNetworkHandler` を名指しで列挙している箇所があれば、その列挙に `GearNetworkEventNetworkHandler` を同じ形で足す（列挙でなく `IEnumerable<IInitialEventApplyWaitTarget>` / `IReadOnlyList<…>` の注入なら何も足さない）。

- [ ] **Step 6: クライアントの同期テスト用リグを5系統にする**

`Client.Tests/BeltTransport/TickSyncClientRig.cs`（`using Client.Game.InGame.GearNetwork;`・`using Client.Game.InGame.GearNetwork.Network;`・`using Server.Event.EventReceive.GearNetworkSync;` を足す）を次のように直す。

定数・フィールド:

```csharp
        // 登録pushの並び: 列車の全量・レール・ベルトの全量・流体の全量・歯車の全量
        // Registration push order: train snapshot, rail, belt full state, fluid full state, gear full state
        public const int BeltSnapshotPushIndex = 2;
        public const int FluidSnapshotPushIndex = 3;
        public const int GearSnapshotPushIndex = 4;
        public const int RegistrationPushCount = 5;
```

```csharp
        public readonly FluidNetworkClientCache FluidCache = new();
        public readonly GearNetworkClientCache GearCache = new();
```

```csharp
        public readonly FluidNetworkEventNetworkHandler FluidHandler;
        public readonly GearNetworkEventNetworkHandler GearHandler;
```

```csharp
        public int FluidRebuiltFullStatesReceived { get; private set; }
        public int GearRebuiltFullStatesReceived { get; private set; }
```

コンストラクタ（`FluidHandler.Initialize();` の後と、検証器の生成）:

```csharp
            GearHandler = new GearNetworkEventNetworkHandler(ApiEvent, GearCache, FutureMessageBuffer, TickState, diagnostics);
            GearHandler.Initialize();
            var railGraphCache = RailGraphClientCache.CreateForEditorTest();
            Verifier = new TrainUnitHashVerifier(FutureMessageBuffer, new TrainUnitClientCache(railGraphCache), railGraphCache, Cache, FluidCache, GearCache, TickState, diagnostics);
```

`Join`（流体の後に歯車を足す）:

```csharp
            Assert.AreEqual(GearNetworkFullSnapshotEventPacket.EventTag, registrationPushes[GearSnapshotPushIndex].Tag);
```

```csharp
            ApiEvent.Dispatch(registrationPushes[GearSnapshotPushIndex].Tag, registrationPushes[GearSnapshotPushIndex].Payload);
```

```csharp
            Assert.AreEqual(UniTaskStatus.Succeeded, GearHandler.WaitForInitialApplyAsync().Status, "gear initial apply completed");
```

`Receive` と `IsTickSyncEvent`:

```csharp
            if (eventMessagePack.Tag == GearNetworkTickEventPacket.RebuiltFullStateEventTag) GearRebuiltFullStatesReceived++;
```

```csharp
        private static bool IsTickSyncEvent(string tag)
        {
            return tag == BeltTransportTickEventPacket.TickDiffEventTag || tag == BeltTransportTickEventPacket.RebuiltFullStateEventTag
                || tag == FluidNetworkTickEventPacket.TickDiffEventTag || tag == FluidNetworkTickEventPacket.RebuiltFullStateEventTag
                || tag == GearNetworkTickEventPacket.TickDiffEventTag || tag == GearNetworkTickEventPacket.RebuiltFullStateEventTag;
        }
```

`ReceiveTrainBundle` の `EnqueueHash`:

```csharp
            FutureMessageBuffer.EnqueueHash(bundle.UnitsHash, bundle.RailGraphHash, bundle.BeltTransportHash, bundle.FluidNetworkHash, bundle.GearNetworkHash, hashTick, bundle.HashTickSequenceId);
```

クラス先頭のコメントの「ベルトと流体の複製」を「ベルト・流体・歯車の複製」（英語は `belt, fluid and gear replicas`）にする。

- [ ] **Step 7: 受信口から検証器までの通しテストを書く**

`moorestech_client/Assets/Scripts/Client.Tests/GearNetwork/GearNetworkEventNetworkHandlerTest.cs`:

```csharp
using System.Collections.Generic;
using Client.Tests.BeltTransport;
using Core.Update;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.State;
using Game.Train.Unit;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot.Loop;
using Server.Event;
using Tests.CombinedTest.Server.PacketTest.Event;
using Tests.Util;
using static Tests.CombinedTest.Server.PacketTest.Event.GearNetworkSync.GearSyncPacketTestUtil;

namespace Client.Tests.GearNetwork
{
    // サーバーが送った途中参加の全量・毎tickの差分・作り直しの全量を、クライアントの受信口から列車の順序待ちキューへ通して流し、歯車の複製がサーバーと一致し、検証器が列車束の歯車ハッシュを通すか
    // Whether the server's join-time full state, per-tick diffs and rebuilt full states, fed through the client receive port into the train's ordered buffer, keep the gear replica equal to the server and pass the verifier against the gear hash on the train bundle
    public class GearNetworkEventNetworkHandlerTest
    {
        private const int PlayerId = 1;
        private const int TickCount = 60;
        private const int StopIteration = 12;
        private const int RestartIteration = 20;
        private const int RemoveIteration = 24;
        private const int ReplaceIteration = 41;

        [Test]
        public void ReplicaFedThroughTheOrderedBufferMatchesServerAndPassesTheVerifier()
        {
            var serviceProvider = CreateServer();
            var generator = BuildGearWorldAndWarmUp();
            var trainUpdateService = serviceProvider.GetService<TrainUpdateService>();
            var actionQueue = serviceProvider.GetService<ServerThreadActionQueue>();
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(PlayerId, sink);

            var rig = new TickSyncClientRig();
            rig.Join(sink.TakeAll());
            Assert.AreEqual(ServerHash(), rig.GearCache.ComputeCurrentHash(), "replica hash right after the join-time full state");

            var rebuilds = 0;
            for (var i = 1; i <= TickCount; i++)
            {
                if (i == StopIteration) generator.SetGenerateRpm(0f);
                if (i == RestartIteration) generator.SetGenerateRpm(10f);
                if (i == RemoveIteration || i == ReplaceIteration)
                {
                    Assert.IsTrue(actionQueue.TryEnqueue(new ToggleShaftAtTickEnd(i == RemoveIteration)), "shaft change queued for the tick end");
                    rebuilds++;
                }
                GameUpdater.UpdateOneTick();
                foreach (var eventMessagePack in sink.TakeAll()) rig.Receive(eventMessagePack);
                rig.FlushLikeTheSimulator();

                // 毎tick、前tickのハッシュを検証器が通し、歯車の連番まで流れた複製はサーバーと同じ状態
                // Every tick the verifier passes the previous tick's hash, and once flushed up to the gear's sequence id the replica equals the server
                var tick = trainUpdateService.GetCurrentTick() - 1;
                Assert.AreEqual(tick, rig.TickState.GetTick(), $"client reached tick {tick}");
                Assert.AreEqual(ServerHash(), rig.GearCache.ComputeCurrentHash(), $"replica hash at tick {tick}");
            }

            Assert.AreEqual(rebuilds, rig.GearRebuiltFullStatesReceived, "one rebuilt full state per shaft change");
            Assert.AreEqual(TickCount, rig.TrainDiffsFlushed, "train diffs flushed once per tick");
            Assert.IsFalse(rig.TickState.IsPermanentlyWaiting, "no stop");
            Assert.AreEqual(TickCount, rig.GearCache.ReplicaTickVersion, "the replica computed once per tick");
        }

        [Test]
        public void ReplicaOneTickAheadFailsTheNextRealHash()
        {
            var serviceProvider = CreateServer();
            var generator = BuildGearWorldAndWarmUp();
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(PlayerId, sink);
            var rig = new TickSyncClientRig();
            rig.Join(sink.TakeAll());

            // 本物のハッシュを持つtickまで進め、そのハッシュが届く前に歯車の複製だけへサーバーに無い入力(発電機の停止)を入れて1tick余分に進める
            // Advance to a tick that carries a real hash and, before that hash arrives, feed the gear replica alone an input the server never had (the generator stopping) for one extra tick
            while (!TrainUpdateService.IsHashBroadcastTick(rig.TickState.GetTick())) AdvanceServerOneTick();
            var stoppedAtTick = rig.TickState.GetTick();
            Assert.IsTrue(rig.GearCache.Replica.Graph.TryGetGearIndex(generator.BlockInstanceId.AsPrimitive(), out var generatorIndex));
            var forged = new GearTickDiff();
            forged.AddGeneratorOutput(generatorIndex, 0f, 0f);
            Assert.IsTrue(rig.GearCache.ApplyTickDiff(forged), "the extra tick itself is consistent");

            // 次tickに届く歯車ハッシュで不一致になり、列車tickは止まる
            // The gear hash arriving next tick mismatches and the train tick stops advancing
            AdvanceServerOneTick();
            AdvanceServerOneTick();
            Assert.AreEqual(stoppedAtTick, rig.TickState.GetTick(), "client tick no longer advances");

            #region Internal

            void AdvanceServerOneTick()
            {
                GameUpdater.UpdateOneTick();
                foreach (var eventMessagePack in sink.TakeAll()) rig.Receive(eventMessagePack);
                rig.FlushLikeTheSimulator();
            }

            #endregion
        }

        [Test]
        public void RebuiltFullStateThatContradictsItselfStopsTheClient()
        {
            var serviceProvider = CreateServer();
            BuildGearWorldAndWarmUp();
            var sink = new CapturedEventSink();
            serviceProvider.GetService<EventProtocolProvider>().RegisterPlayer(PlayerId, sink);
            var rig = new TickSyncClientRig();
            rig.Join(sink.TakeAll());

            // 網の数が接続と合わない全量は複製を差し替えず false を返す(順序待ちのイベントはこれを受けて恒久停止に入る)
            // A full state whose network count disagrees with its connections leaves the replica untouched and returns false (the buffered event then enters the permanent stop)
            var before = rig.GearCache.Replica;
            var captured = CaptureServer();
            var broken = new GearNetworkFullState(captured.Gears, captured.ConnectionStarts, captured.ConnectionTargets, captured.ConnectionIsReverse, new GearNetworkSnapshot[1]);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Error, new System.Text.RegularExpressions.Regex("full state carries 1 networks"));
            Assert.IsFalse(rig.GearCache.ApplyFullState(broken));
            Assert.AreSame(before, rig.GearCache.Replica);
        }
    }
}
```

- [ ] **Step 8: コンパイルしテストを実行して通ることを確認する**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Client\.Tests\.(GearNetwork|FluidNetwork|BeltTransport)\." --timeout-seconds 1500`
Expected: ErrorCount 0 / 全件 PASS（歯車 3 件を含む。Task 5 の時点で落ちていたベルト・流体のクライアントテストもここで通る）

サーバー側（Task 5）のテストも、同じ状態でもう一度通ることを確かめる:

Run: `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Tests\.CombinedTest\.Server\.PacketTest\.Event\.(GearNetworkSync|FluidNetworkSync|BeltTransportSync)\." --timeout-seconds 1500`
Expected: 全件 PASS

- [ ] **Step 9: Task 5 と Task 6 を1つのコミットにする**

```bash
git add moorestech_server/Assets/Scripts/Server.Event moorestech_server/Assets/Scripts/Server.Util/MessagePack/TrainUnitTickDiffBundleMessagePack.cs moorestech_server/Assets/Scripts/Server.Boot/MasterTickUpdater.cs moorestech_server/Assets/Scripts/Server.Boot/Composition/SaveAndEventServiceRegistration.cs moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event
git add moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork.meta moorestech_client/Assets/Scripts/Client.Game/InGame/Train moorestech_client/Assets/Scripts/Client.Starter/Registration moorestech_client/Assets/Scripts/Client.Tests/BeltTransport/TickSyncClientRig.cs moorestech_client/Assets/Scripts/Client.Tests/GearNetwork moorestech_client/Assets/Scripts/Client.Tests/GearNetwork.meta
git commit -m "feat(gear): 歯車の差分と全量を送り、クライアントで複製を受け取って検証器に歯車ハッシュを通す"
```

---

### Task 7: 歯車の回転アニメと蒸気機関のエフェクトを複製から回す

回転の表示は、ブロック状態（`GearStateData`）を読むのをやめ、歯車の複製が1tick進むたびに `GearRotationPresenter` が各ブロックの受け口（`IGearRotationReceiver`）へ値を押し込む形にする（パイプの水位 `FluidPipeWaterLevelPresenter` と同じ形）。50m の範囲外は今までどおり回転処理を止める（`GearRotationCullingManager` は変えない。値の押し込みは範囲外でも続き、範囲内へ戻ったとき最新値で再開する）。

**Files:**
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/View/IGearRotationReceiver.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/View/GearRotationPresenter.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/GearStateChangeProcessor.cs`（全体を置き換え）
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/Gear/RotationInfo.cs:17`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/Gear/TransformRotationInfo.cs:27-36`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/Gear/AnimatorRotationInfo.cs:37-46`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/Gear/GearStateChangeProcessorSimulator.cs:75-81`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/GearBeltConveyorStateChangeProcessor.cs`（全体を置き換え）
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/SteamEngineEffectStateChangeProcessor.cs`（全体を置き換え）
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/BeltTransport/Cover/BlockGameObjectBeltMergeCellCoverFactory.cs:57`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/TickSync/TickSyncedViewPresenters.cs`（`Client.Game/InGame/Train/Unit/` は既に10ファイルあるので足さない。ベルト・流体・歯車の表示の束ねで列車固有でもない）
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Train/Unit/TrainUnitClientSimulator.cs:2-4,49-51,62-78,156-166`（今 203 行。表示の呼び出しを上の新ファイルへ出して 200 行以内にする）
- Modify: `moorestech_client/Assets/Scripts/Client.Starter/Registration/TickSyncReplicaRegistration.cs`（Task 6 で作ったファイル）
- Modify: `moorestech_client/Assets/Scripts/Editor/Inspector/GearStateChangeProcessorInspector.cs:33-41`
- Modify: `moorestech_client/Assets/Scripts/Editor/Inspector/GearStateChangeProcessorSimulatorInspector.cs:88-97`
- Modify（テスト）: `moorestech_client/Assets/Scripts/Client.Tests/Gear/TransformRotationInfoTest.cs:69,82`、`moorestech_client/Assets/Scripts/Client.Tests/Gear/GearPrefabFourDirectionConsistencyTest.cs:78`、`moorestech_client/Assets/Scripts/Client.Tests/Gear/GearRotationCullingTargetTest.cs:74,94-99`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Gear/GearRotationPresenterTest.cs`
- Modify（録画シナリオ）: `.agents/skills/unity-playmode-recorded-playtest/scenarios/misc/block-state-tick-bundle.cs:42`、`.agents/skills/unity-playmode-recorded-playtest/scenarios/graphics-quality/quality-reviewed-lifecycle.cs:53,61`

**Interfaces:**
- Consumes: `Game.Gear.Simulation.GearRotationReading`（Task 2。`IsClockwise`・`CurrentRpm`・`CurrentTorque`・`Role`、コンストラクタ `(bool isClockwise, float currentRpm, float currentTorque, GearRole role)`）、`Client.Game.InGame.GearNetwork.GearNetworkClientCache`（Task 6。`GearNetworkReplica ReadableReplica`・`int ReplicaTickVersion`・`bool TryReadGear(BlockInstanceId blockInstanceId, out GearRotationReading reading)`）、`BlockGameObjectDataStore.TryGetBlockGameObject(BlockInstanceId, out BlockGameObject)`（既存）
- Produces:
  - `Client.Game.InGame.GearNetwork.View.IGearRotationReceiver { void SetGearRotation(GearRotationReading reading); }`
  - `Client.Game.InGame.GearNetwork.View.GearRotationPresenter`（コンストラクタ `(GearNetworkClientCache cache, BlockGameObjectDataStore blockGameObjectDataStore)`、`void UpdateAll()`）
  - `Client.Game.InGame.TickSync.TickSyncedViewPresenters`（コンストラクタ `(BeltItemObjectPresenter beltItemObjectPresenter, BeltMergeCellCoverPresenter beltMergeCellCoverPresenter, FluidPipeWaterLevelPresenter fluidPipeWaterLevelPresenter, GearRotationPresenter gearRotationPresenter)`、`void UpdateAll()`）。`TrainUnitClientSimulator` のコンストラクタは、3つの presenter の代わりにこれ1つを取る
  - `GearStateChangeProcessor.SetGearRotation(GearRotationReading)`・`Rotate(GearRotationReading gearRotation, float deltaTime)`・（`#if UNITY_EDITOR`）`DebugHasGearRotation`・`DebugCurrentGearRotation`
  - `RotationInfo.Rotate(GearRotationReading gearRotation, float deltaTime)`

**表示の約束:**
- 値を押し込むのは「複製が差分で1tick進んだ回」（`ReplicaTickVersion` が進んだ回）で、読むのは必ず「最後に計算を済ませた複製」（`ReadableReplica`）。網を作り直したtickは、`TrainUnitClientSimulator` が同じtickの連番（歯車の差分→作り直し後の全量）を全部流してから表示を呼ぶので、キャッシュの `Replica` は「計算前（全部の網が原点なし・回転数0）」になっているが、`ReadableReplica` はその tick の差分で計算した直後の複製を指したままなので、0 は出ない（歯車を1個置くたびにワールド中の歯車が1tick止まって見えるのを避ける）。作り直しが何tick続いても（連続設置・連続撤去）、毎tick、その tick に計算した値が押し込まれる。「計算済みかどうか」で表示を止める関門は置かない。
- 新しく置いた歯車は、次に複製が1tick進んだ回に最初の値を受け取る。それまでは回らない。
- 受け口の検索（`GetComponentsInChildren`）は BlockInstanceId ごとに1回だけ行い、網を作り直しても使い回す。

- [ ] **Step 1: 受け口のインターフェースを書く**

`moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/View/IGearRotationReceiver.cs`:

```csharp
using Game.Gear.Simulation;

namespace Client.Game.InGame.GearNetwork.View
{
    // 歯車の今の回転を受け取る表示部品。値は歯車の複製を見る GearRotationPresenter が押し込む
    // A display part that receives a gear's current rotation; GearRotationPresenter pushes the value from the gear replica
    public interface IGearRotationReceiver
    {
        void SetGearRotation(GearRotationReading reading);
    }
}
```

- [ ] **Step 2: `GearRotationPresenter` を書く**

`moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/View/GearRotationPresenter.cs`:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.Block;
using Game.Block.Interface;
using Game.Gear.Sync.Replica;

namespace Client.Game.InGame.GearNetwork.View
{
    // 歯車の複製が1tick進んだ回だけ、各歯車の回転をそのブロックの表示部品へ押し込む。tick間の補間はしない(回転角は表示部品が毎フレーム進める)
    // Whenever the gear replica has advanced one tick, pushes each gear's rotation into that block's display parts; no interpolation between ticks (the parts advance the angle every frame)
    // 呼び出しは購読でなく、パイプの水位と同じ場所(TrainUnitClientSimulator)から毎フレーム明示的に行う
    // Not driven by a subscription: TrainUnitClientSimulator calls this every frame in the same explicit order as the pipe water level
    public sealed class GearRotationPresenter
    {
        private static readonly IGearRotationReceiver[] NoReceivers = Array.Empty<IGearRotationReceiver>();

        private readonly GearNetworkClientCache _cache;
        private readonly BlockGameObjectDataStore _blockGameObjectDataStore;

        // BlockInstanceId→受け口。網を作り直しても使い回し、ブロックが消えた分は作り直しのたびに落とす
        // BlockInstanceId → receivers; reused across rebuilds, entries of removed blocks are dropped at each rebind
        private Dictionary<int, GearBlockReceivers> _receiversByBlockInstanceId = new();

        // 歯車番号→受け口。複製を組み直すたびに作り直す。表示物がまだ無い番号は null のまま、見つかるまで毎回引き直す
        // Gear index → receivers, rebuilt per replica assembly; an index whose block object does not exist yet stays null and is looked up again until found
        private GearNetworkReplica _boundReplica;
        private GearBlockReceivers[] _receiversByGear = Array.Empty<GearBlockReceivers>();
        private int _shownReplicaTickVersion;

        public GearRotationPresenter(GearNetworkClientCache cache, BlockGameObjectDataStore blockGameObjectDataStore)
        {
            _cache = cache;
            _blockGameObjectDataStore = blockGameObjectDataStore;
        }

        // 計算済みの複製がまだ無い間と、前回の表示から1tickも進んでいない間は何もしない。読むのは最後に計算を済ませた複製だけ
        // Does nothing while no computed replica exists yet or no tick has advanced since the last display; only the last computed replica is read
        public void UpdateAll()
        {
            var replica = _cache.ReadableReplica;
            if (replica == null || _cache.ReplicaTickVersion == _shownReplicaTickVersion) return;
            _shownReplicaTickVersion = _cache.ReplicaTickVersion;

            var graph = replica.Graph;
            if (!ReferenceEquals(_boundReplica, replica)) Rebind();

            for (var i = 0; i < graph.GearCount; i++)
            {
                var receivers = ResolveReceivers(i);
                if (receivers == null) continue;
                var reading = graph.ReadGear(i);
                foreach (var receiver in receivers.Receivers) receiver.SetGearRotation(reading);
            }

            #region Internal

            // 新しい複製の歯車番号へ、覚えている受け口を BlockInstanceId で引き直す
            // Re-map remembered receivers onto the new replica's gear indices by BlockInstanceId
            void Rebind()
            {
                _boundReplica = replica;
                _receiversByGear = new GearBlockReceivers[graph.GearCount];
                var survivors = new Dictionary<int, GearBlockReceivers>(graph.GearCount);
                for (var i = 0; i < graph.GearCount; i++)
                {
                    var blockInstanceId = graph.GearBlockInstanceIds[i];
                    // 撤去済みのブロックの受け口は Unity の null 判定で外れ、次の引き直しで新しい表示に繋がる
                    // Receivers of a destroyed block drop out through Unity's null check and bind to the new object on the next lookup
                    if (!_receiversByBlockInstanceId.TryGetValue(blockInstanceId, out var remembered) || remembered.Block == null) continue;
                    _receiversByGear[i] = remembered;
                    survivors.Add(blockInstanceId, remembered);
                }
                _receiversByBlockInstanceId = survivors;
            }

            GearBlockReceivers ResolveReceivers(int gearIndex)
            {
                var receivers = _receiversByGear[gearIndex];
                if (receivers != null && receivers.Block != null) return receivers;

                // silent-ok: 表示物がまだ無い歯車(設置イベントの到着前)は次に複製が進んだ回に引き直す / 録画テストの歯車の回転で気づく
                var blockInstanceId = graph.GearBlockInstanceIds[gearIndex];
                if (!_blockGameObjectDataStore.TryGetBlockGameObject(new BlockInstanceId(blockInstanceId), out var block)) return null;
                var found = block.GetComponentsInChildren<IGearRotationReceiver>(true);
                receivers = new GearBlockReceivers(block, found.Length == 0 ? NoReceivers : found);
                _receiversByGear[gearIndex] = receivers;
                _receiversByBlockInstanceId[blockInstanceId] = receivers;
                return receivers;
            }

            #endregion
        }

        // 歯車ブロック1つの表示物と、その子にある受け口
        // One gear block's object and the receivers among its children
        private sealed class GearBlockReceivers
        {
            public readonly BlockGameObject Block;
            public readonly IGearRotationReceiver[] Receivers;

            public GearBlockReceivers(BlockGameObject block, IGearRotationReceiver[] receivers)
            {
                Block = block;
                Receivers = receivers;
            }
        }
    }
}
```

- [ ] **Step 3: `GearStateChangeProcessor` を受け口にする**

`moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/GearStateChangeProcessor.cs` の全体を次に置き換える（クラス名・`[SerializeReference] rotationInfos` は変えない。Prefab の参照が切れないようにするため）:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.GearNetwork.View;
using Game.Gear.Simulation;
using UnityEngine;

namespace Client.Game.InGame.BlockSystem.StateProcessor
{
    // 歯車の回転表示。回転数と向きは歯車の複製から GearRotationPresenter が押し込み、ここは毎フレーム角度を進める
    // The gear rotation display; GearRotationPresenter pushes rpm and direction from the gear replica, and this advances the angle every frame
    [RequireComponent(typeof(GearStateChangeProcessorSimulator))]
    public class GearStateChangeProcessor : MonoBehaviour, IGearRotationReceiver
    {
        public IReadOnlyList<RotationInfo> RotationInfos => rotationInfos;
        [SerializeReference, SubclassSelector] private List<RotationInfo> rotationInfos = new();

        private GearRotationReading _currentGearRotation;
        private bool _hasGearRotation;

        public void SetGearRotation(GearRotationReading reading)
        {
            _currentGearRotation = reading;
            _hasGearRotation = true;
        }

        private void Update()
        {
            if (!_hasGearRotation) return;
            Rotate(_currentGearRotation, Time.deltaTime);
        }

        public void SetRotationWithinRange(bool withinRange)
        {
            // 停止中の最新RPMを進行再開より先に反映する
            // Apply the latest received RPM before resuming progression
            if (withinRange && _hasGearRotation) Rotate(_currentGearRotation, 0f);
            foreach (var rotationInfo in rotationInfos)
            {
                if (rotationInfo == null) continue; // silent-ok: 未設定の回転枠は対象なし / Prefabの回転リストで確認する
                rotationInfo.SetRotationEnabled(withinRange);
            }
            enabled = withinRange;
        }

        public void Rotate(GearRotationReading gearRotation, float deltaTime)
        {
            foreach (var rotationInfo in rotationInfos)
            {
                if (rotationInfo == null) continue;
                rotationInfo.Rotate(gearRotation, deltaTime);
            }
        }

#if UNITY_EDITOR
        public bool DebugHasGearRotation => _hasGearRotation;
        public GearRotationReading DebugCurrentGearRotation => _currentGearRotation;
#endif
    }
}
```

- [ ] **Step 4: 回転枠の引数の型を替える**

次の3ファイルで、`using Game.Gear.Common;` を `using Game.Gear.Simulation;` に替え、`Rotate` の第1引数の型と名前を替える（本体の `gearStateDetail.CurrentRpm`・`gearStateDetail.IsClockwise` は `gearRotation.CurrentRpm`・`gearRotation.IsClockwise` にする。式は変えない）。

`Gear/RotationInfo.cs`:

```csharp
        public abstract void Rotate(GearRotationReading gearRotation, float deltaTime);
```

`Gear/TransformRotationInfo.cs`:

```csharp
        public override void Rotate(GearRotationReading gearRotation, float deltaTime)
        {
            if (rotationTransform == null) return;
            // RPMからこのフレームの回転角を計算し、方向符号を掛ける
            // Compute this frame's rotation angle from RPM and apply the direction sign
            var angle = gearRotation.CurrentRpm / 60 * deltaTime * 360 * rotationSpeed;
            angle *= isReverse ? -1 : 1;
            angle *= CalculateDirectionSign(gearRotation.IsClockwise);
            rotationTransform.Rotate(GearWorldRotationSign.ToAxisVector(rotationAxis) * angle);
        }
```

`Gear/AnimatorRotationInfo.cs`:

```csharp
        public override void Rotate(GearRotationReading gearRotation, float deltaTime)
        {
            if (animator == null) return;
            // 速度の大きさはAnimator.speed、方向はSpeed Multiplierパラメータに分離する(負のAnimator.speedは非サポートのため)
            // Split magnitude into Animator.speed and direction into the multiplier parameter (negative Animator.speed is unsupported)
            var rpmRate = gearRotation.CurrentRpm / 60f;
            animator.speed = Mathf.Abs(rpm60Speed * rpmRate);
            var direction = CalculateDirection(gearRotation.IsClockwise, directionMode, isReverse, defaultPlayDirection);
            if (HasDirectionParameter()) animator.SetFloat(DirectionParameterName, direction);
        }
```

`Gear/GearStateChangeProcessorSimulator.cs` の 75〜81 行（`using Game.Gear.Common;` は `GearRole` のために残し、`using Game.Gear.Simulation;` を足す）:

```csharp
                    var state = new GearRotationReading(
                        simulator.simulateIsClockwise,
                        simulator.simulateRpm,
                        0,
                        GearRole.Consumer
                    );
                    simulator.targetProcessor.Rotate(state, deltaTime);
```

- [ ] **Step 5: ベルコンと蒸気機関の表示部品を直す**

`GearBeltConveyorStateChangeProcessor.cs`（受け取った歯車の状態をどこにも使っていなかったので、読むのをやめる。Prefab が参照している `meshRenderer`・`speed` はそのまま残す）:

```csharp
using Client.Game.InGame.Block;
using Server.Event.EventReceive;
using UnityEngine;

namespace Client.Game.InGame.BlockSystem.StateProcessor
{
    public class GearBeltConveyorStateChangeProcessor : MonoBehaviour, IBlockStateChangeProcessor
    {
        [SerializeField] private MeshRenderer meshRenderer;
        [SerializeField] private float speed = 1;

        public void Initialize(BlockGameObject blockGameObject) { }

        // ベルト面の動きはベルトの複製が決めるので、ブロック状態からは何も読まない
        // The belt surface is driven by the belt replica, so nothing is read from the block state
        public void OnChangeState(BlockStateMessagePack blockState) { }
    }
}
```

`SteamEngineEffectStateChangeProcessor.cs`:

```csharp
using System;
using Client.Game.InGame.Block;
using Client.Game.InGame.GearNetwork.View;
using Game.Gear.Simulation;
using Mooresmaster.Model.BlocksModule;
using UnityEngine;
using UnityEngine.VFX;

namespace Client.Game.InGame.BlockSystem.StateProcessor
{
    // 蒸気機関のエフェクト。回転数は歯車の複製から GearRotationPresenter が押し込む
    // The steam engine effects; GearRotationPresenter pushes the rpm from the gear replica
    public class SteamEngineEffectStateChangeProcessor : MonoBehaviour, IBlockGameObjectInnerComponent, IGearRotationReceiver
    {
        [SerializeField] private EffectSettings[] effectSettings;

        private FuelGearGeneratorBlockParam _blockParam;
        private GearRotationReading _currentGearRotation;
        private bool _hasGearRotation;

        public void Initialize(BlockGameObject blockGameObject)
        {
            _blockParam = (FuelGearGeneratorBlockParam)blockGameObject.BlockMasterElement.BlockParam;
        }

        public void SetGearRotation(GearRotationReading reading)
        {
            _currentGearRotation = reading;
            _hasGearRotation = true;
        }

        private void Update()
        {
            if (!_hasGearRotation) return;

            var rpmRate = _currentGearRotation.CurrentRpm / _blockParam.GenerateMaxRpm;
            foreach (var effectSetting in effectSettings)
            {
                var effectValue = Mathf.Lerp(effectSetting.MinValue, effectSetting.MaxValue, effectSetting.RateCurve.Evaluate(rpmRate));
                effectSetting.VisualEffect.SetFloat(effectSetting.Name, effectValue);
            }
        }
    }

    [Serializable]
    public class EffectSettings
    {
        public string Name;
        public VisualEffect VisualEffect;
        public float MinValue;
        public float MaxValue;
        public AnimationCurve RateCurve = AnimationCurve.Linear(0, 0, 1, 1);
    }
}
```

`BlockGameObjectBeltMergeCellCoverFactory.cs:57`（覆い用に複製した見た目から、歯車の受け口も外す。`using Client.Game.InGame.GearNetwork.View;` を足す）:

```csharp
                    if (behaviour is IBlockStateChangeProcessor || behaviour is IGearRotationReceiver || behaviour is BlockGameObject || behaviour is BlockGameObjectChild) Object.Destroy(behaviour);
```

- [ ] **Step 6: 毎フレームの呼び出しと DI 登録を足す**

`TrainUnitClientSimulator.cs` は今 203 行で、200 行の上限を既に超えている。複製を見る表示（ベルトのアイテム・合流マスの覆い・パイプの水位）の呼び出しを1つのクラスへ出し、歯車の回転はそこへ足す。

`moorestech_client/Assets/Scripts/Client.Game/InGame/TickSync/TickSyncedViewPresenters.cs`:

```csharp
using Client.Game.InGame.BeltTransport.Cover;
using Client.Game.InGame.BeltTransport.View;
using Client.Game.InGame.FluidNetwork.View;
using Client.Game.InGame.GearNetwork.View;

namespace Client.Game.InGame.TickSync
{
    // 複製を見る表示を、列車の描画更新の後に決まった順で更新する。どれも複製が進んだ回だけ中身を作り直す
    // Updates the replica-backed views in a fixed order after the train visuals; each rebuilds its content only when its replica advanced
    public sealed class TickSyncedViewPresenters
    {
        private readonly BeltItemObjectPresenter _beltItemObjectPresenter;
        private readonly BeltMergeCellCoverPresenter _beltMergeCellCoverPresenter;
        private readonly FluidPipeWaterLevelPresenter _fluidPipeWaterLevelPresenter;
        private readonly GearRotationPresenter _gearRotationPresenter;

        public TickSyncedViewPresenters(
            BeltItemObjectPresenter beltItemObjectPresenter,
            BeltMergeCellCoverPresenter beltMergeCellCoverPresenter,
            FluidPipeWaterLevelPresenter fluidPipeWaterLevelPresenter,
            GearRotationPresenter gearRotationPresenter)
        {
            _beltItemObjectPresenter = beltItemObjectPresenter;
            _beltMergeCellCoverPresenter = beltMergeCellCoverPresenter;
            _fluidPipeWaterLevelPresenter = fluidPipeWaterLevelPresenter;
            _gearRotationPresenter = gearRotationPresenter;
        }

        public void UpdateAll()
        {
            // ベルト上のアイテム → 合流マスの覆い(アイテム表示の後) → パイプの水位 → 歯車の回転、の順は固定
            // The order is fixed: belt items, merge-cell covers (after the items), pipe water levels, gear rotations
            _beltItemObjectPresenter.UpdateAll();
            _beltMergeCellCoverPresenter.UpdateAll();
            _fluidPipeWaterLevelPresenter.UpdateAll();
            _gearRotationPresenter.UpdateAll();
        }
    }
}
```

`TrainUnitClientSimulator.cs` を次のように直す。
- 先頭の `using Client.Game.InGame.BeltTransport.Cover;`・`using Client.Game.InGame.BeltTransport.View;`・`using Client.Game.InGame.FluidNetwork.View;` の3行を消し、`using Client.Game.InGame.TickSync;` を足す。
- フィールド3つ（`_beltItemObjectPresenter`・`_beltMergeCellCoverPresenter`・`_fluidPipeWaterLevelPresenter`）を `private readonly TickSyncedViewPresenters _tickSyncedViewPresenters;` の1つにする。
- コンストラクタの引数3つ（`BeltItemObjectPresenter beltItemObjectPresenter`・`BeltMergeCellCoverPresenter beltMergeCellCoverPresenter`・`FluidPipeWaterLevelPresenter fluidPipeWaterLevelPresenter`）を `TickSyncedViewPresenters tickSyncedViewPresenters` の1つにし、代入3行を `_tickSyncedViewPresenters = tickSyncedViewPresenters;` にする。
- `Tick()` の、`_visualUpdateSystem.UpdateAll(…)` の後にある3つの `UpdateAll()` 呼び出しとそのコメント（156〜166行の11行）を、次の3行にする:

```csharp
            // 複製を見る表示(ベルトのアイテム・合流マスの覆い・パイプの水位・歯車の回転)は列車の描画更新の後に、決まった順で更新する
            // Replica-backed views (belt items, merge-cell covers, pipe water levels, gear rotations) update after the train visuals in a fixed order
            _tickSyncedViewPresenters.UpdateAll();
```

`wc -l moorestech_client/Assets/Scripts/Client.Game/InGame/Train/Unit/TrainUnitClientSimulator.cs` で 200 以下（190 行前後）を確かめる。呼び出しの順番は変わらない（歯車が最後に増えるだけ）。

`Client.Starter/Registration/TickSyncReplicaRegistration.cs`（`using Client.Game.InGame.GearNetwork.View;` と `using Client.Game.InGame.TickSync;` を足す。このファイルは `Client.Starter/Registration/`（今8ファイル）に置いたままでよい）: `builder.Register<GearNetworkClientCache>(Lifetime.Singleton);` の次の行に足す:

```csharp
            builder.Register<GearRotationPresenter>(Lifetime.Singleton);
            builder.Register<TickSyncedViewPresenters>(Lifetime.Singleton);
```

`TrainUnitClientSimulator` を生成しているのは DI だけ（テスト用の `TickSyncClientRig` はシミュレータを持たない）。`uloop compile` がほかの `new TrainUnitClientSimulator(` を報告したら、末尾の3引数を `new TickSyncedViewPresenters(…)` の1引数に替える。

- [ ] **Step 7: エディタ拡張を直す**

`Editor/Inspector/GearStateChangeProcessorInspector.cs` の `ShowCurrentState` の中身:

```csharp
            EditorGUILayout.LabelField("Current Gear State", EditorStyles.boldLabel);
            if (!processor.DebugHasGearRotation)
            {
                EditorGUILayout.LabelField("State data is null");
            }
            else
            {
                EditorGUILayout.LabelField($"RPM: {processor.DebugCurrentGearRotation.CurrentRpm}");
                EditorGUILayout.LabelField($"Is Clockwise: {processor.DebugCurrentGearRotation.IsClockwise}");
            }
```

`Editor/Inspector/GearStateChangeProcessorSimulatorInspector.cs` の 88〜97 行:

```csharp
            if (!sim.TargetProcessor.DebugHasGearRotation)
            {
                EditorGUILayout.LabelField("State data is null");
            }
            else
            {
                var state = sim.TargetProcessor.DebugCurrentGearRotation;
                EditorGUILayout.LabelField($"RPM: {state.CurrentRpm}");
                EditorGUILayout.LabelField($"Is Clockwise: {state.IsClockwise}");
            }
```

- [ ] **Step 8: 既存テストを新しい型に合わせる**

- `Client.Tests/Gear/TransformRotationInfoTest.cs:69,82` と `Client.Tests/Gear/GearPrefabFourDirectionConsistencyTest.cs:78`、`Client.Tests/Gear/GearRotationCullingTargetTest.cs:74`: `new GearStateDetail(` を `new GearRotationReading(` に替える（引数の並びは同じ）。各ファイルに `using Game.Gear.Simulation;` を足す（`GearRole` のための `using Game.Gear.Common;` は残す）。
- `Client.Tests/Gear/GearRotationCullingTargetTest.cs` の `Send` ローカル関数（94〜99行）を、ブロック状態経由でなく受け口へ直接渡す形にする:

```csharp
                void Send(float rpm)
                {
                    processor.SetGearRotation(new GearRotationReading(true, rpm, 0f, GearRole.Consumer));
                }
```

  このファイルで使わなくなる `using`（`MessagePack`・`Game.Block.Interface.State`・`Server.Event.EventReceive`・`System.Collections.Generic` のうちコンパイラが未使用と報告しないものは残す）を整理する。同じファイルのもう1つのテスト（Transform 回転の方）に `OnChangeState` 経由の送信があれば、同じ `SetGearRotation` 呼び出しに替える。

- [ ] **Step 9: `GearRotationPresenter` のテストを書く**

`moorestech_client/Assets/Scripts/Client.Tests/Gear/GearRotationPresenterTest.cs`:

```csharp
using System.Collections.Generic;
using System.Reflection;
using Client.Game.InGame.Block;
using Client.Game.InGame.GearNetwork;
using Client.Game.InGame.GearNetwork.View;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.State;
using NUnit.Framework;
using UnityEngine;

namespace Client.Tests.Gear
{
    public class GearRotationPresenterTest
    {
        private readonly List<GameObject> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var created in _created) Object.DestroyImmediate(created);
            _created.Clear();
        }

        // 発電機(BlockInstanceId 1, 歯10, 10rpm)と歯車(BlockInstanceId 2, 歯20)が噛み合う全量
        // A full state where a generator (BlockInstanceId 1, 10 teeth, 10 rpm) meshes with a gear (BlockInstanceId 2, 20 teeth)
        private static GearNetworkFullState CreateFullState(float generatorRpm)
        {
            var gears = new[]
            {
                new GearSimGearSpec(1, true, 10, true, true, GearSimConsumption.None, 1f, generatorRpm, 100f),
                new GearSimGearSpec(2, true, 20, false, true, GearSimConsumption.None, 1f, 0f, 0f),
            };
            var graph = GearSimGraphBuilder.Build(gears, new[] { 0, 1, 2 }, new[] { 1, 0 }, new[] { true, true });
            return GearNetworkFullStateCapture.Capture(graph);
        }

        private (BlockGameObjectDataStore store, RecordingReceiver receiver) CreateStoreWithGearBlock(int blockInstanceId)
        {
            var storeObject = new GameObject("store");
            _created.Add(storeObject);
            var store = storeObject.AddComponent<BlockGameObjectDataStore>();
            var blockObject = new GameObject("gear block");
            _created.Add(blockObject);
            var block = blockObject.AddComponent<BlockGameObject>();
            var receiver = blockObject.AddComponent<RecordingReceiver>();
            RegisterBlock(store, new BlockInstanceId(blockInstanceId), block);
            return (store, receiver);
        }

        [Test]
        public void 複製が1tick進んだ回に歯車の回転が受け口へ届く()
        {
            var (store, receiver) = CreateStoreWithGearBlock(2);
            var cache = new GearNetworkClientCache();
            var presenter = new GearRotationPresenter(cache, store);
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));

            // 全量を組んだだけでは押し込まない(計算前の複製は回転数0のため)
            // Assembling the full state alone pushes nothing (an uncomputed replica reads rpm 0)
            presenter.UpdateAll();
            Assert.AreEqual(0, receiver.Count);

            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            presenter.UpdateAll();
            Assert.AreEqual(1, receiver.Count);
            Assert.AreEqual(5f, receiver.Last.CurrentRpm);
            Assert.IsFalse(receiver.Last.IsClockwise);

            // 複製が進んでいないフレームは押し込まない
            // A frame without a replica tick pushes nothing
            presenter.UpdateAll();
            Assert.AreEqual(1, receiver.Count);
        }

        [Test]
        public void 網の作り直しが3tick続いても毎tickその時点の計算済みの値が届く()
        {
            var (store, receiver) = CreateStoreWithGearBlock(2);
            var cache = new GearNetworkClientCache();
            var presenter = new GearRotationPresenter(cache, store);
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));

            // 毎tick「その tick の差分 → 作り直し後の全量(計算前)」が届く(連続設置・連続撤去)。発電機の回転数は作り直しのたびに倍
            // Every tick brings "that tick's diff, then a rebuilt (uncomputed) full state" (continuous placing/removing); the generator rpm doubles per rebuild
            var rebuiltGeneratorRpms = new[] { 20f, 40f, 80f };
            var expectedGearRpms = new[] { 5f, 10f, 20f };
            for (var tick = 0; tick < 3; tick++)
            {
                Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
                Assert.IsTrue(cache.ApplyFullState(CreateFullState(rebuiltGeneratorRpms[tick])));
                presenter.UpdateAll();

                Assert.AreEqual(tick + 1, receiver.Count, $"tick {tick}: the display keeps updating during consecutive rebuilds");
                Assert.AreEqual(expectedGearRpms[tick], receiver.Last.CurrentRpm, $"tick {tick}: the value computed on that tick, never 0");
            }
        }

        [Test]
        public void 網を作り直したtickはそのtickに計算した値が届き次のtickで新しい網の値が届く()
        {
            var (store, receiver) = CreateStoreWithGearBlock(2);
            var cache = new GearNetworkClientCache();
            var presenter = new GearRotationPresenter(cache, store);
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            presenter.UpdateAll();
            Assert.AreEqual(5f, receiver.Last.CurrentRpm);

            // 作り直したtickの実際の並び: 同じtickの歯車差分 → 作り直し後の全量(計算前) → 表示の更新。受け口の値は、その tick の差分で計算した 5
            // The real order of a rebuilt tick: that tick's gear diff, then the rebuilt (uncomputed) full state, then the view update; the receiver gets the 5 computed by that tick's diff
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(20f)));
            Assert.AreNotSame(cache.Replica, cache.ReadableReplica, "the rebuilt replica is not readable before it computes");
            presenter.UpdateAll();
            Assert.AreEqual(5f, receiver.Last.CurrentRpm, "no zero is pushed on the rebuilt tick");
            var pushesBeforeNextTick = receiver.Count;

            // 次のtickの差分で計算した回に、新しい値が届く
            // The new value arrives when the next tick's diff computes
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            presenter.UpdateAll();
            Assert.AreEqual(pushesBeforeNextTick + 1, receiver.Count);
            Assert.AreEqual(10f, receiver.Last.CurrentRpm);
        }

        [Test]
        public void 表示物がまだ無い歯車は後から現れた回に届く()
        {
            var storeObject = new GameObject("store");
            _created.Add(storeObject);
            var store = storeObject.AddComponent<BlockGameObjectDataStore>();
            var cache = new GearNetworkClientCache();
            var presenter = new GearRotationPresenter(cache, store);
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            presenter.UpdateAll();

            // 表示物を後から登録し、複製をもう1tick進める
            // Register the block object afterwards and advance the replica one more tick
            var blockObject = new GameObject("gear block");
            _created.Add(blockObject);
            var block = blockObject.AddComponent<BlockGameObject>();
            var receiver = blockObject.AddComponent<RecordingReceiver>();
            RegisterBlock(store, new BlockInstanceId(2), block);
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            presenter.UpdateAll();

            Assert.AreEqual(1, receiver.Count);
            Assert.AreEqual(5f, receiver.Last.CurrentRpm);
        }

        // 表示物の登録は本番では設置イベント経由。テストは非公開の辞書へ直接足す(本番コードにテスト用の公開メソッドを足さない)
        // In production block objects are registered through placement events; the test adds straight to the private dictionary (no test-only public method in production code)
        private static void RegisterBlock(BlockGameObjectDataStore store, BlockInstanceId blockInstanceId, BlockGameObject block)
        {
            var field = typeof(BlockGameObjectDataStore).GetField("_blockObjectsByInstanceIdDictionary", BindingFlags.Instance | BindingFlags.NonPublic);
            ((Dictionary<BlockInstanceId, BlockGameObject>)field.GetValue(store)).Add(blockInstanceId, block);
        }

        private sealed class RecordingReceiver : MonoBehaviour, IGearRotationReceiver
        {
            public int Count { get; private set; }
            public GearRotationReading Last { get; private set; }

            public void SetGearRotation(GearRotationReading reading)
            {
                Count++;
                Last = reading;
            }
        }
    }
}
```

- [ ] **Step 10: 録画シナリオの待ち条件を複製に替える**

`.agents/skills/unity-playmode-recorded-playtest/scenarios/misc/block-state-tick-bundle.cs:42` は「歯車の状態がブロック状態で届くこと」を待っている。歯車の状態はブロック状態で届かなくなるので、複製に歯車が現れることを待つ形に替える（`using Game.Gear.Common;` を `using Client.Game.InGame.GearNetwork;` と `using Client.Game.InGame.Context;` に替える。既に `Client.Game.InGame.Context` があれば足さない）:

```csharp
        await p.Until(() => ClientDIContext.DIContainer.DIContainerResolver.Resolve<GearNetworkClientCache>().TryReadGear(view.BlockInstanceId, out _), 15f, $"{label} 歯車の複製に反映");
```

（`Resolve` の拡張メソッドのために `using VContainer;` を足す。）

`.agents/skills/unity-playmode-recorded-playtest/scenarios/graphics-quality/quality-reviewed-lifecycle.cs:53,61` は `processor.DebugCurrentGearState`（null かどうかで受信済みを判定）を読んでいる。新しいメンバーへ書き換える。53〜54 行:

```csharp
        var farStateReceived = processor.DebugHasGearRotation;
        p.Note($"[GEAR] far enabled={processor.enabled}, animator={animator.enabled}, time={pausedTime}, stateReceived={farStateReceived}");
```

61〜62 行（`var nearState = processor.DebugCurrentGearState;` と、その次の `if (nearState == null) …`）:

```csharp
        var nearStateReceived = processor.DebugHasGearRotation;
        var nearState = processor.DebugCurrentGearRotation;
        if (!nearStateReceived) p.Note("[UNVERIFIED] 歯車状態が未受信のため最新RPMと速度の整合は未確認");
```

その後ろで `nearState.CurrentRpm` 等を読んでいる行は、`nearState` が構造体になっただけなのでそのまま通る。`nearState != null` / `nearState == null` の判定がほかにあれば `nearStateReceived` / `!nearStateReceived` に替える。

- [ ] **Step 11: コンパイルしテストを実行して通ることを確認する**

Run: `grep -rn "DebugCurrentGearState" moorestech_client/Assets/Scripts .agents/skills/unity-playmode-recorded-playtest/scenarios`
Expected: 0 件

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Client\.Tests\.Gear\."`
Expected: ErrorCount 0 / PASS（`GearRotationPresenterTest` 3 件を含む）

- [ ] **Step 12: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Game/InGame/TickSync moorestech_client/Assets/Scripts/Client.Game/InGame/TickSync.meta moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/View moorestech_client/Assets/Scripts/Client.Game/InGame/GearNetwork/View.meta moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor moorestech_client/Assets/Scripts/Client.Game/InGame/BeltTransport/Cover/BlockGameObjectBeltMergeCellCoverFactory.cs moorestech_client/Assets/Scripts/Client.Game/InGame/Train/Unit moorestech_client/Assets/Scripts/Client.Starter/Registration/TickSyncReplicaRegistration.cs .agents/skills/unity-playmode-recorded-playtest/scenarios/graphics-quality/quality-reviewed-lifecycle.cs moorestech_client/Assets/Scripts/Editor/Inspector moorestech_client/Assets/Scripts/Client.Tests/Gear .agents/skills/unity-playmode-recorded-playtest/scenarios/misc/block-state-tick-bundle.cs
git commit -m "feat(gear): 歯車の回転アニメと蒸気機関のエフェクトを複製から回す"
```

---

### Task 8: 歯車のUIを複製から読み、歯車網の集計のポーリングを廃止する

歯車の行（回転数・トルク）、歯車駆動かどうかの判定、歯車網の区画（需要・供給・停止理由）を、ブロック状態と1秒ポーリングでなく歯車の複製から読む。サーバーの `GetGearNetworkInfoProtocol` はクライアントの呼び手が無くなるので消す。

**Files:**
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Gear/IGearReplicaReader.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Gear/GearNetworkReplicaReader.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Common/GearDriveConversion.cs:11-27`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Special/Source/SpecialBlockDetailReader.cs:33-40,59-79`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Special/Source/SpecialNetworkReader.cs:25-30`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Special/Source/SpecialStateDetailReader.cs:40-47`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Special/SpecialBlockDetailModel.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Machine/MachineSectionModel.cs:23-40,103`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Family/Models/MinerDetailModel.cs:17-24,61`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockDetail/BlockNetworkInfoCache.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Starter/Registration/MainGameUiRegistration.cs:67`
- Modify: `moorestech_client/Assets/Scripts/Client.Network/API/Requests/WorldQueryApi.cs:102-108`
- Modify: `moorestech_client/Assets/Scripts/Client.Tests/EditModeInPlayingTest/Hostless/BlockDetailStateProbe.cs:54-55,64`
- Modify: `moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/TrainSchedule/GetTrainTimetableProtocol.cs:52,54`（コメントの参照先だけ）
- Delete: `moorestech_client/Assets/Scripts/Client.Ui.State/BlockDetail/NetworkInfo/GearNetworkInfoPollSource.cs`（`.meta` も）
- Delete: `moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/GetGearNetworkInfoProtocol.cs`（`.meta` も）、`moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/GetGearNetworkInfoProtocolTest.cs`（`.meta` も）
- Modify: `moorestech_server/Assets/Scripts/Server.Protocol/PacketResponseCreator.cs:58`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/BlockInventory/Common/FakeGearReplicaReader.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/GearNetwork/GearNetworkClientCacheReadTest.cs`
- Modify（テスト）: `Client.Tests/Ui/State/BlockInventory/Common/GearDriveConversionTest.cs`、`Special/Source/SpecialBlockDetailReaderGearTest.cs`、`Special/Source/SpecialNetworkReaderTest.cs:38`、`Special/Source/SpecialStateDetailReaderTest.cs:54-55`、`Family/FamilyDetailAnomalyTest.cs:67-68`、`Machine/MachineSectionModelTest.cs:95-96`、`Client.Tests/Ui/State/BlockDetail/NetworkInfoPollSourceTest.cs:29-37`（いずれも `moorestech_client/Assets/Scripts/` の下）

**Interfaces:**
- Consumes: `GearNetworkClientCache.TryReadGear(BlockInstanceId, out GearRotationReading)`・`TryReadNetwork(BlockInstanceId, out GearNetworkInfo)`・`OnReplicaVersionChanged`（Task 6）、`GearRotationReading`（Task 2）、`GearNetworkInfo`（既存。`TotalRequiredGearPower`・`TotalGenerateGearPower`・`OperatingRate`・`StopReason`）
- Produces:
  - `Client.Ui.State.BlockInventory.Gear.IGearReplicaReader { IObservable<Unit> OnReplicaChanged { get; } bool TryReadGear(BlockInstanceId blockInstanceId, out GearRotationReading reading); bool TryReadNetwork(BlockInstanceId blockInstanceId, out GearNetworkInfo info); }`
  - `GearDriveConversion.Read(BlockGameObject block, object param, IGearReplicaReader gearReplica)`・`GearDriveConversion.Read(bool isGear, GearRotationReading gear, object param)`
  - `SpecialBlockDetailReader.Read(BlockGameObject block, BlockNetworkInfoCache networkCache, BeltTransportClientCache beltCache, IReadOnlyCollection<ItemId> unlockedPayloadItemIds, IGearReplicaReader gearReplica, out string gearAnomaly)`
  - `SpecialNetworkReader.Gear(bool isMember, GearNetworkInfo info)`
  - `SpecialStateDetailReader.Generator(GearRotationReading gear)`・`Consumer(GearRotationReading gear, double baseRpm)`
  - `MachineSectionModel`・`MinerDetailModel`・`SpecialBlockDetailModel` のコンストラクタ末尾に `IGearReplicaReader gearReplica`
  - `BlockNetworkInfoCache` から `GearNetwork`・`IsTrackingGear` を削除

- [ ] **Step 1: 複製の読み口を書く**

`moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Gear/IGearReplicaReader.cs`:

```csharp
using System;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using UniRx;

namespace Client.Ui.State.BlockInventory.Gear
{
    /// <summary>
    /// 歯車網の複製の読み口。本番は GearNetworkClientCache、テストは偽物に差し替える
    /// Read port of the gear network replica; production is GearNetworkClientCache, tests swap in a fake
    /// </summary>
    public interface IGearReplicaReader
    {
        IObservable<Unit> OnReplicaChanged { get; }

        // 複製に居る歯車だけ真
        // True only for a gear present in the replica
        bool TryReadGear(BlockInstanceId blockInstanceId, out GearRotationReading reading);

        // 歯車が属する網の集計。複製に居る歯車だけ真
        // The aggregate of the gear's network; true only for a gear present in the replica
        bool TryReadNetwork(BlockInstanceId blockInstanceId, out GearNetworkInfo info);
    }
}
```

`moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Gear/GearNetworkReplicaReader.cs`:

```csharp
using System;
using Client.Game.InGame.GearNetwork;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using UniRx;

namespace Client.Ui.State.BlockInventory.Gear
{
    /// <summary>
    /// 歯車の複製のキャッシュから読む本番の読み手
    /// The production reader that reads from the gear replica cache
    /// </summary>
    public sealed class GearNetworkReplicaReader : IGearReplicaReader
    {
        private readonly GearNetworkClientCache _cache;

        // 複製の適用（順序待ちキューの Apply）の中で表示を走らせないよう通知をメインスレッドの次の配送へ回す。読み出しは最後に計算を済ませた複製しか返さないので、通知の側では「計算済みか」を見ない
        // Defer to the main-thread dispatch so UI never runs inside the replica Apply (queue flush); reads only ever return the last computed replica, so the notification itself does not check "computed or not"
        public IObservable<Unit> OnReplicaChanged => _cache.OnReplicaVersionChanged.ObserveOnMainThread().AsUnitObservable();

        public GearNetworkReplicaReader(GearNetworkClientCache cache)
        {
            _cache = cache;
        }

        public bool TryReadGear(BlockInstanceId blockInstanceId, out GearRotationReading reading)
        {
            return _cache.TryReadGear(blockInstanceId, out reading);
        }

        public bool TryReadNetwork(BlockInstanceId blockInstanceId, out GearNetworkInfo info)
        {
            return _cache.TryReadNetwork(blockInstanceId, out info);
        }
    }
}
```

`Client.Starter/Registration/MainGameUiRegistration.cs`（`using Client.Ui.State.BlockInventory.Gear;` を足し、`FluidNetworkReplicaReader` の登録の次の行に）:

```csharp
            builder.Register<GearNetworkReplicaReader>(Lifetime.Singleton).As<IGearReplicaReader>();
```

- [ ] **Step 2: `GearDriveConversion` を複製から読む形にする**

`Client.Ui.State/BlockInventory/Common/GearDriveConversion.cs` の2つの `Read` を次にする（`using Client.Ui.State.BlockInventory.Gear;` と `using Game.Gear.Simulation;` を足す。`GearDriveKind`・`GearDriveReading` は変えない）:

```csharp
        public static GearDriveReading Read(BlockGameObject block, object param, IGearReplicaReader gearReplica)
        {
            var isGear = gearReplica.TryReadGear(block.BlockInstanceId, out var gear);
            return Read(isGear, gear, param);
        }

        public static GearDriveReading Read(bool isGear, GearRotationReading gear, object param)
        {
            // 歯車の複製に居なければ電力駆動
            // Not in the gear replica means electric
            if (!isGear) return GearDriveReading.Electric();
            if (gear.Role == GearRole.Generator) return GearDriveReading.Generator();
            // 消費側の param 無しは食い違い
            // Consumer without param is a master mismatch
            if (param is IGearConsumptionParam consumption) return GearDriveReading.Consumer(consumption);
            return GearDriveReading.InconsistentConsumer($"Server reports GearRole.Consumer but block param {param?.GetType().Name} has no IGearConsumptionParam");
        }
```

クラスの summary の「歯車の状態とマスタの param から」を「歯車の複製とマスタの param から」（英語は `from the gear replica and master param`）にする。

- [ ] **Step 3: 特殊族の読み手を直す**

`Special/Source/SpecialStateDetailReader.cs`（`using Game.Gear.Simulation;` を足す）:

```csharp
        public static GearDetail Generator(GearRotationReading gear)
        {
            return GearDetail.Generator(UiNumberFormat.FromServerFloat(gear.CurrentRpm), UiNumberFormat.FromServerFloat(gear.CurrentTorque));
        }

        public static GearDetail Consumer(GearRotationReading gear, double baseRpm)
        {
            return GearDetail.Consumer(UiNumberFormat.FromServerFloat(gear.CurrentRpm), UiNumberFormat.FromServerFloat(gear.CurrentTorque), baseRpm);
        }
```

`Special/Source/SpecialNetworkReader.cs` の `Gear`（`using Server.Protocol.PacketResponse;` は電力網の型のために残す）:

```csharp
        public static GearNetworkDetail Gear(bool isMember, GearNetworkInfo info)
        {
            // silent-ok: 歯車の複製に居ないブロックは歯車網に属さず、区画を出さない / 歯車ブロックで出ないなら録画の歯車の段で気づく
            if (!isMember) return null;
            return new GearNetworkDetail(UiNumberFormat.FromServerFloat(info.TotalGenerateGearPower), UiNumberFormat.FromServerFloat(info.TotalRequiredGearPower), ToStopReasonKind(info.StopReason));
        }
```

`Special/Source/SpecialBlockDetailReader.cs`（`using Client.Ui.State.BlockInventory.Gear;` を足す）。`Read` のシグネチャ・冒頭と `ReadGear` を次にする:

```csharp
        public static SpecialBlockDetailViewModel Read(BlockGameObject block, BlockNetworkInfoCache networkCache, BeltTransportClientCache beltCache, IReadOnlyCollection<ItemId> unlockedPayloadItemIds, IGearReplicaReader gearReplica, out string gearAnomaly)
        {
            var param = block.BlockMasterElement.BlockParam;
            var gearDetail = ReadGear(out gearAnomaly);
            var isGearNetworkMember = gearReplica.TryReadNetwork(block.BlockInstanceId, out var gearNetwork);
            return new SpecialBlockDetailViewModel(
                ReadElectricToGear(), ReadGearToElectric(), gearDetail, BeltThroughputReader.Read(block, beltCache),
                SpecialNetworkReader.Electric(networkCache.Electric), SpecialNetworkReader.Gear(isGearNetworkMember, gearNetwork), ReadFilterSplitter(),
                ReadRocketLaunchPad(), ReadSpaceElevator());
```

```csharp
            GearDetail ReadGear(out string anomaly)
            {
                anomaly = null;
                // 歯車駆動の種類は共通の 1 か所で読む
                // Read gear-drive kind at the shared single place
                var isGear = gearReplica.TryReadGear(block.BlockInstanceId, out var gear);
                var drive = GearDriveConversion.Read(isGear, gear, param);
                switch (drive.Kind)
                {
                    // silent-ok: 歯車でないブロックは歯車の複製に居ない / 歯車ブロックで出ないなら録画（R-12）の歯車の段で気づく
                    case GearDriveKind.Electric: return null;
                    case GearDriveKind.Generator: return SpecialStateDetailReader.Generator(gear);
                    case GearDriveKind.Consumer: return SpecialStateDetailReader.Consumer(gear, UiNumberFormat.FromServerFloat(ConsumptionOf(drive).GearConsumption.BaseRpm));
                    case GearDriveKind.InconsistentConsumer:
                        // 食い違いは歯車行なしで文面を返す
                        // Mismatch omits gear rows and returns the text
                        drive.TryGetAnomaly(out anomaly);
                        return null;
                    default: throw new ArgumentOutOfRangeException(nameof(drive.Kind), drive.Kind, null);
                }
            }
```

- [ ] **Step 4: 3つのモデルへ読み口を渡す**

`Special/SpecialBlockDetailModel.cs`（`using Client.Ui.State.BlockInventory.Gear;`・`using Game.Gear.Common;`・`using Game.Gear.Simulation;` を足す）。フィールドとコンストラクタ末尾の引数を足す:

```csharp
        private readonly IGearReplicaReader _gearReplica;

        // 直前に表示へ出した歯車の値。複製は毎tick進むので、開いているブロックの値が動いた回だけ組み直す
        // The gear values last shown; the replica advances every tick, so rebuild only when the open block's values moved
        private bool _shownIsGear;
        private GearRotationReading _shownGear;
        private GearNetworkInfo _shownGearNetwork;
```

```csharp
        public SpecialBlockDetailModel(IBlockInventoryPanelSource panels, OpenBlockDetailTracker tracker, BlockNetworkInfoCache networkCache, BeltTransportClientCache beltCache, IUnlockedOrbitalCargoSource cargoSource, IGearReplicaReader gearReplica)
        {
            _panels = panels;
            _tracker = tracker;
            _networkCache = networkCache;
            _beltCache = beltCache;
            _cargoSource = cargoSource;
            _gearReplica = gearReplica;
        }
```

`Initialize()` の購読の並び（`_networkCache.OnUpdated` の次）に足す:

```csharp
            // 歯車の複製は毎tick進む。開いているブロックの歯車の値が動いた回だけ組み直す
            // The gear replica advances every tick; rebuild only when the open block's gear values moved
            _gearReplica.OnReplicaChanged.Where(_ => HasShownGearMoved()).Subscribe(_ => Rebuild());
```

`Rebuild` ローカル関数の `SpecialBlockDetailReader.Read(` の呼び出しを次にし、その直後で表示済みの値を覚える。`#region Internal` の中に `HasShownGearMoved` と `ReadShownGear` を足す:

```csharp
                _current.Value = SpecialBlockDetailReader.Read(block, _networkCache, _beltCache, _cargoSource.UnlockedPayloadItemIds.Value, _gearReplica, out var gearAnomaly);
                ReadShownGear(block.BlockInstanceId, out _shownIsGear, out _shownGear, out _shownGearNetwork);
```

```csharp
            bool HasShownGearMoved()
            {
                // silent-ok: 追跡ブロックが無い間は歯車の行も無い / 追跡替えの購読が組み直す
                var tracked = _tracker.TrackedBlock;
                if (tracked == null) return false;
                ReadShownGear(tracked.BlockInstanceId, out var isGear, out var gear, out var network);
                return isGear != _shownIsGear
                       || gear.CurrentRpm != _shownGear.CurrentRpm || gear.CurrentTorque != _shownGear.CurrentTorque || gear.IsClockwise != _shownGear.IsClockwise || gear.Role != _shownGear.Role
                       || network.TotalRequiredGearPower != _shownGearNetwork.TotalRequiredGearPower || network.TotalGenerateGearPower != _shownGearNetwork.TotalGenerateGearPower || network.StopReason != _shownGearNetwork.StopReason;
            }

            void ReadShownGear(BlockInstanceId blockInstanceId, out bool isGear, out GearRotationReading gear, out GearNetworkInfo network)
            {
                isGear = _gearReplica.TryReadGear(blockInstanceId, out gear);
                _gearReplica.TryReadNetwork(blockInstanceId, out network);
            }
```

（`BlockInstanceId` のために `using Game.Block.Interface;` を足す。空にする分岐（`!matches`）では `_shownIsGear = false;` を `_current.Value = SpecialBlockDetailViewModel.Empty;` の前に足し、閉じた後に開き直したとき必ず組み直されるようにする。ファイルが200行を超えたら、`HasShownGearMoved`・`ReadShownGear` と3つのフィールドを `Special/ShownGearSnapshot.cs`（`internal sealed class ShownGearSnapshot { bool HasMoved(IGearReplicaReader reader, BlockInstanceId id); void Remember(IGearReplicaReader reader, BlockInstanceId id); void Forget(); }`）へ移す。）

`Machine/MachineSectionModel.cs`（`using Client.Ui.State.BlockInventory.Gear;` を足す）: フィールド `private readonly IGearReplicaReader _gearReplica;`、コンストラクタ末尾の引数 `IGearReplicaReader gearReplica` と代入を足し、103 行を次にする:

```csharp
                var gear = GearDriveConversion.Read(block, param, _gearReplica);
```

`Family/Models/MinerDetailModel.cs`（同じ `using` を足す）: フィールド `private readonly IGearReplicaReader _gearReplica;`、コンストラクタを `public MinerDetailModel(OpenBlockDetailTracker tracker, IGearReplicaReader gearReplica)`（代入 `_gearReplica = gearReplica;`）にし、61 行を次にする:

```csharp
            var gear = GearDriveConversion.Read(block, param, _gearReplica);
```

この2つのモデルは歯車の値でなく「歯車駆動かどうか」だけを使う。これはブロックの寿命中変わらないので、複製の変化では組み直さない（置いた直後の1tickだけ複製に居ない歯車機械を開いた場合は電力駆動として組まれ、次の状態更新の組み直しで直る）。

- [ ] **Step 5: 歯車網の集計のポーリングを消す**

`Client.Ui.State/BlockDetail/BlockNetworkInfoCache.cs` から次を消す: `GearNetwork` プロパティ、`IsTrackingGear` プロパティとそのコメント、フィールド `_gearPoller`、コンストラクタの `_gearPoller.OnBlockInfoSnapshotUpdated.Subscribe(...)` の行、`Track` の `IsTrackingGear = param is IGearConnectors;` と `if (IsTrackingGear) _gearPoller.Start(block.BlockInstanceId);`、`Clear` の `_gearPoller.Stop();` と `IsTrackingGear = false;`。クラスの summary の `electric/gear/cleanRoom` を `electric/cleanRoom` にし、日本語側に「歯車網の集計は歯車の複製から読むのでここでは追わない」、英語側に `The gear network aggregate is read from the gear replica and is not tracked here` を1行ずつ足す。

```bash
git rm moorestech_client/Assets/Scripts/Client.Ui.State/BlockDetail/NetworkInfo/GearNetworkInfoPollSource.cs moorestech_client/Assets/Scripts/Client.Ui.State/BlockDetail/NetworkInfo/GearNetworkInfoPollSource.cs.meta
git rm moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/GetGearNetworkInfoProtocol.cs moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/GetGearNetworkInfoProtocol.cs.meta
git rm moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/GetGearNetworkInfoProtocolTest.cs moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/GetGearNetworkInfoProtocolTest.cs.meta
```

`Client.Network/API/Requests/WorldQueryApi.cs` の `GetGearNetworkInfo` メソッド（コメント2行を含む 102〜108 行）を消す。

`Client.Tests/EditModeInPlayingTest/Hostless/BlockDetailStateProbe.cs` は `networkCache.GearNetwork` を3か所で読んでいる。電力網の判定だけを残す。54〜55 行:

```csharp
            for (var i = 0; i < 600 && networkCache.Electric == null; i++) await UniTask.Yield();
            Assert.IsTrue(networkCache.Electric != null, "開いたブロックのネットワーク情報を取得しない");
```

64 行の `Assert.IsNull(networkCache.GearNetwork);` を消す。この検査が開くブロックが電力網に属さない歯車ブロックだった場合（上の待ちが 600 フレームで尽きてアサートが落ちる）は、待ちとアサートの条件を「歯車の複製にそのブロックが居る」（`ClientDIContext.DIContainer.DIContainerResolver.Resolve<GearNetworkClientCache>().TryReadGear(blockGameObject.BlockInstanceId, out _)`）に替える。

`Server.Protocol/PacketResponse/TrainSchedule/GetTrainTimetableProtocol.cs:52,54` のコメントは、消すプロトコルを同型の例として挙げている。参照先を、残っている同型の例へ替える（52 行の「（GetGearNetworkInfoProtocol と同型）」→「（GetElectricNetworkInfoProtocol と同型）」、54 行の `(mirrors GetGearNetworkInfoProtocol)` → `(mirrors GetElectricNetworkInfoProtocol)`）。`GetElectricNetworkInfoProtocol` の応答が「見つからない」を全体の null で表していない場合は、括弧書きごと消す。サーバー側のプロトコルを残すことにした場合（下の確認の結果）は、このコメントは変えない。

サーバー側の `GetGearNetworkInfoProtocol` を消す前に、バグ報告のリプレイ（記録済みのクライアント→サーバーのパケットを再生する仕組み）が、登録の無いタグの要求をどう扱うかを確かめる: `Server.Protocol/PacketResponseCreator.cs` の `GetPacketResponse` で `_packetResponseDictionary` に無いタグを受けたときの分岐を読む。無視して続ける（ログだけ出す・空の応答を返す）なら上の `git rm` と下の登録行の削除をそのまま行う。例外を投げる・再生を止めるなら、**サーバー側の3ファイルの `git rm` と登録行の削除は取り消し**（`git restore --staged --worktree` で戻す）、クライアント側（ポーリング源・`WorldQueryApi` のメソッド）だけを消す。その場合は Step 8 の grep の期待を「クライアント側 0 件」に読み替え、取り消したことを報告に書く。`Server.Protocol/PacketResponseCreator.cs:58` の `_packetResponseDictionary.Add(GetGearNetworkInfoProtocol.ProtocolTag, …);` の行を消す。

- [ ] **Step 6: テスト用の偽の読み口を書き、既存テストを直す**

`moorestech_client/Assets/Scripts/Client.Tests/Ui/State/BlockInventory/Common/FakeGearReplicaReader.cs`:

```csharp
using System;
using System.Collections.Generic;
using Client.Ui.State.BlockInventory.Gear;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using UniRx;

namespace Client.Tests.Ui.State.BlockInventory.Common
{
    // テスト用の歯車の複製。登録した歯車だけが「居る」ことになる
    // A gear replica for tests; only registered gears exist
    public sealed class FakeGearReplicaReader : IGearReplicaReader
    {
        private readonly Dictionary<BlockInstanceId, GearRotationReading> _gears = new();
        private readonly Dictionary<BlockInstanceId, GearNetworkInfo> _networks = new();
        private readonly Subject<Unit> _onReplicaChanged = new();

        public IObservable<Unit> OnReplicaChanged => _onReplicaChanged;

        public void SetGear(BlockInstanceId blockInstanceId, GearRotationReading reading, GearNetworkInfo network)
        {
            _gears[blockInstanceId] = reading;
            _networks[blockInstanceId] = network;
            _onReplicaChanged.OnNext(Unit.Default);
        }

        public bool TryReadGear(BlockInstanceId blockInstanceId, out GearRotationReading reading)
        {
            if (_gears.TryGetValue(blockInstanceId, out reading)) return true;
            reading = GearRotationReading.Stopped;
            return false;
        }

        public bool TryReadNetwork(BlockInstanceId blockInstanceId, out GearNetworkInfo info)
        {
            if (_networks.TryGetValue(blockInstanceId, out info)) return true;
            info = GearNetworkInfo.CreateEmpty();
            return false;
        }
    }
}
```

既存テストの直し方（どれも「歯車の状態をブロック状態で渡していた所を、偽の読み口への登録に替える」）:

- `Common/GearDriveConversionTest.cs`: `GearDriveConversion.Read((GearStateDetail)null, X)` → `GearDriveConversion.Read(false, GearRotationReading.Stopped, X)`。`GearDriveConversion.Read(new GearStateDetail(a, b, c, role), X)` → `GearDriveConversion.Read(true, new GearRotationReading(a, b, c, role), X)`（19・29・41・53 行の4か所）。
- `Special/Source/SpecialStateDetailReaderTest.cs:54-55`: `new GearStateDetail(` → `new GearRotationReading(`。
- `Special/Source/SpecialNetworkReaderTest.cs:38`: `SpecialNetworkReader.Gear(new GetGearNetworkInfoProtocol.GearNetworkInfoSnapshot(30f, 20f, GearNetworkStopReason.OverRequirePower))` → `SpecialNetworkReader.Gear(true, new GearNetworkInfo(30f, 20f, 0f, GearNetworkStopReason.OverRequirePower))`。同じテストに「未取得（null）は不在」の検証があれば `SpecialNetworkReader.Gear(false, GearNetworkInfo.CreateEmpty())` が null を返す検証に替える。
- `Special/Source/SpecialBlockDetailReaderGearTest.cs`: フィールド `private readonly FakeGearReplicaReader _gearReplica = new();` を足し、補助 `Read` を次にする（89〜93 行付近。`SpecialBlockDetailReader.Read(` のほかの引数は元のまま）:

```csharp
        private SpecialBlockDetailViewModel Read(BlockMasterElement master, GearRotationReading gear, out string anomaly)
        {
            var block = _harness.CreateBlock(Vector3Int.zero, master);
            _gearReplica.SetGear(block.BlockInstanceId, gear, GearNetworkInfo.CreateEmpty());
```

  呼び出し側の `new GearStateDetail(` は `new GearRotationReading(` に替える（49・57・67 行）。78 行の `new GearToElectricGeneratorBlockStateDetail(true, new RPM(120f), new Torque(…), …)` はこのタスクでは変えない（Task 9 でコンストラクタが変わるときに直す）。このファイルで `SpecialBlockDetailReader.Read(` を呼んでいる全ての箇所に、`out` 引数の前の引数として `_gearReplica` を足す。
- `Family/FamilyDetailAnomalyTest.cs:67-68` と `Machine/MachineSectionModelTest.cs:95-96`: `var gear = new GearStateDetail(true, 5f, 2.4f, GearRole.Consumer);` を `var gear = new GearRotationReading(true, 5f, 2.4f, GearRole.Consumer);` にし、`CreateBlock(…)` / `ReplaceStates(…)` の引数から `(GearStateDetail.BlockStateDetailKey, gear)` を外して、その直後に `_gearReplica.SetGear(block.BlockInstanceId, gear, GearNetworkInfo.CreateEmpty());` を足す。各テストクラスにフィールド `private readonly FakeGearReplicaReader _gearReplica = new();` を足し、`new MinerDetailModel(` / `new MachineSectionModel(` の末尾の引数に `_gearReplica` を足す。
- そのほか `uloop compile` が報告する `new MachineSectionModel(`・`new MinerDetailModel(`・`new SpecialBlockDetailModel(`・`SpecialBlockDetailReader.Read(` の呼び出し（`FamilyDetailModelTest`・`TrackedBlockHarness`・`SpecialNetworkReaderTest` など）にも、同じく `new FakeGearReplicaReader()`（そのテストで歯車を登録しないなら使い捨てでよい）を足す。
- `Client.Tests/Ui/State/BlockDetail/NetworkInfoPollSourceTest.cs`: 歯車のポーリング源を検証しているテストメソッド（`new GearNetworkInfoPollSource()` を含むメソッド1つ。29〜37 行付近）を丸ごと消す。電力網の側のテストは残す。

- [ ] **Step 7: モデルが複製の変化で組み直すことのテストを足す**

`Special/Source/SpecialBlockDetailReaderGearTest.cs` に足す:

```csharp
        [Test]
        public void 歯車の複製に居ないブロックは歯車の行も歯車網の区画も出さない()
        {
            var master = GearConsumerMaster();
            var block = _harness.CreateBlock(new Vector3Int(5, 0, 0), master);

            var detail = SpecialBlockDetailReader.Read(block, new BlockNetworkInfoCache(), _beltCache, System.Array.Empty<ItemId>(), _gearReplica, out var anomaly);

            Assert.IsFalse(detail.TryGetGear(out _));
            Assert.IsFalse(detail.TryGetGearNetwork(out _));
            Assert.IsNull(anomaly);
        }

        [Test]
        public void 歯車網の区画は複製の網の集計から埋まる()
        {
            var master = GearConsumerMaster();
            var block = _harness.CreateBlock(new Vector3Int(6, 0, 0), master);
            _gearReplica.SetGear(block.BlockInstanceId, new GearRotationReading(true, 10f, 1f, GearRole.Consumer), new GearNetworkInfo(30f, 20f, 0f, GearNetworkStopReason.OverRequirePower));

            var detail = SpecialBlockDetailReader.Read(block, new BlockNetworkInfoCache(), _beltCache, System.Array.Empty<ItemId>(), _gearReplica, out _);

            Assert.IsTrue(detail.TryGetGearNetwork(out var network));
            Assert.AreEqual(GearNetworkStopReasonKind.OverRequirePower, network.StopReason);
        }
```

`GearConsumerMaster()` と `_beltCache` は、このテストクラスの既存テスト（49 行のテスト）が消費側のマスタとベルトのキャッシュを用意している書き方をそのまま使う（既存テストがローカル変数 `master` を作っている式を `GearConsumerMaster()` という private メソッドへ抜き出し、`SpecialBlockDetailReader.Read(` に渡しているベルトのキャッシュをフィールド `_beltCache` にする）。`TryGetGearNetwork` と `GearNetworkDetail` の停止理由のプロパティ名が違う場合は、`SpecialBlockDetailViewModel.cs` と `GearNetworkDetail` の定義に合わせる（`SpecialNetworkReaderTest` の歯車のテストが検証しているプロパティと同じもの）。

- [ ] **Step 7a: 網を作り直した tick に、読み出しが 0 にならないことのテストを書く**

UI のテストは偽物の読み口（`FakeGearReplicaReader`）を通るので、本物のキャッシュが「差分 → 作り直し後の全量」の順で適用された直後に何を読ませるかは、キャッシュそのもので確かめる。

`moorestech_client/Assets/Scripts/Client.Tests/GearNetwork/GearNetworkClientCacheReadTest.cs`:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.GearNetwork;
using Game.Block.Interface;
using Game.Gear.Common;
using Game.Gear.Simulation;
using Game.Gear.Sync.Diff;
using Game.Gear.Sync.State;
using NUnit.Framework;
using UniRx;

namespace Client.Tests.GearNetwork
{
    // 網を作り直した tick(差分→作り直し後の全量の順に適用された直後)に、歯車の読み出しが計算前の 0 にならないことを確かめる(ADR 0109)
    // Verifies gear reads never return the uncomputed 0 on a rebuilt tick (right after a diff then the rebuilt full state are applied) (ADR 0109)
    public class GearNetworkClientCacheReadTest
    {
        private static readonly BlockInstanceId GearId = new(2);

        // 発電機(BlockInstanceId 1, 歯10)と歯車(BlockInstanceId 2, 歯20)が噛み合う全量
        // A full state where a generator (BlockInstanceId 1, 10 teeth) meshes with a gear (BlockInstanceId 2, 20 teeth)
        private static GearNetworkFullState CreateFullState(float generatorRpm)
        {
            var gears = new[]
            {
                new GearSimGearSpec(1, true, 10, true, true, GearSimConsumption.None, 1f, generatorRpm, 100f),
                new GearSimGearSpec(2, true, 20, false, true, GearSimConsumption.None, 1f, 0f, 0f),
            };
            return GearNetworkFullStateCapture.Capture(GearSimGraphBuilder.Build(gears, new[] { 0, 1, 2 }, new[] { 1, 0 }, new[] { true, true }));
        }

        [Test]
        public void 計算済みの複製が無い間は歯車を読めない()
        {
            var cache = new GearNetworkClientCache();
            Assert.IsFalse(cache.TryReadGear(GearId, out _));

            // 途中参加の全量を組んだだけ(まだ1回も計算していない)
            // Only the join-time full state is assembled (nothing computed yet)
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));
            Assert.IsFalse(cache.TryReadGear(GearId, out _));
            Assert.IsFalse(cache.TryReadNetwork(GearId, out _));

            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.TryReadGear(GearId, out var reading));
            Assert.AreEqual(5f, reading.CurrentRpm);
        }

        [Test]
        public void 網を作り直したtickは作り直す前の値が読め次のtickで新しい値になる()
        {
            var cache = new GearNetworkClientCache();
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));

            // 実際の並び: 同じ tick の歯車差分 → 作り直し後の全量(計算前)。この直後に読んでも 0 でなく、作り直す前の 5
            // The real order: that tick's gear diff, then the rebuilt (uncomputed) full state; a read right after yields the pre-rebuild 5, not 0
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(20f)));
            Assert.AreNotSame(cache.Replica, cache.ReadableReplica);
            Assert.IsTrue(cache.TryReadGear(GearId, out var duringRebuild));
            Assert.AreEqual(5f, duringRebuild.CurrentRpm);
            Assert.IsTrue(cache.TryReadNetwork(GearId, out var networkDuringRebuild));
            Assert.AreEqual(GearNetworkStopReason.None, networkDuringRebuild.StopReason);

            // 次の tick の差分で計算した後は、新しい網の値
            // After the next tick's diff computes, the new network's values
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.TryReadGear(GearId, out var afterRebuild));
            Assert.AreEqual(10f, afterRebuild.CurrentRpm);
        }

        [Test]
        public void 網の作り直しが3tick続いても版の通知のたびに最新の計算済みの値が読める()
        {
            var cache = new GearNetworkClientCache();
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(10f)));

            // UI は版の通知を受けて読み直す。通知のたびに読んだ値を記録する(計算済みの複製が無い最初の通知は読めないので記録しない)
            // The UI re-reads on each version notification; record what each notification reads (the first one, before any computed replica, reads nothing)
            var readRpms = new List<float>();
            using var subscription = cache.OnReplicaVersionChanged.Subscribe(_ =>
            {
                if (cache.TryReadGear(GearId, out var reading)) readRpms.Add(reading.CurrentRpm);
            });

            // 毎tick「その tick の差分 → 作り直し後の全量(計算前)」。通知は差分と全量で1回ずつ、tick ごとに2回
            // Every tick: "that tick's diff, then a rebuilt (uncomputed) full state"; one notification each, two per tick
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(20f)));
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(40f)));
            Assert.IsTrue(cache.ApplyTickDiff(new GearTickDiff()));
            Assert.IsTrue(cache.ApplyFullState(CreateFullState(80f)));

            CollectionAssert.AreEqual(new[] { 5f, 5f, 10f, 10f, 20f, 20f }, readRpms, "every notification reads the value computed on that tick, never 0 and never stale");
        }
    }
}
```

- [ ] **Step 8: コンパイルしテストを実行して通ることを確認する**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Client\.Tests\.Ui\.State\.|Client\.Tests\.GearNetwork\." --timeout-seconds 1500`
Expected: ErrorCount 0 / 全件 PASS

Run: `grep -rn "GetGearNetworkInfo\|GearNetworkInfoPollSource\|GearNetworkInfoSnapshot\|networkCache\.GearNetwork\|IsTrackingGear" moorestech_client/Assets/Scripts moorestech_server/Assets/Scripts --include=*.cs`
Expected: 0 件（`GetTrainTimetableProtocol.cs` のコメントは Step 5 で書き換えてある）

- [ ] **Step 9: コミットする**

```bash
git add -A moorestech_client/Assets/Scripts/Client.Tests/GearNetwork moorestech_client/Assets/Scripts/Client.Ui.State moorestech_client/Assets/Scripts/Client.Starter/Registration/MainGameUiRegistration.cs moorestech_client/Assets/Scripts/Client.Network/API/Requests/WorldQueryApi.cs moorestech_client/Assets/Scripts/Client.Tests/Ui moorestech_client/Assets/Scripts/Client.Tests/EditModeInPlayingTest/Hostless/BlockDetailStateProbe.cs moorestech_server/Assets/Scripts/Server.Protocol moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest
git commit -m "feat(gear): 歯車のUIを複製から読み、歯車網の集計のポーリングを廃止する"
```

---

### Task 9: 歯車と蒸気機関のブロック状態を廃止する

クライアントが歯車の状態をブロック状態から読まなくなった（Task 7・8）ので、サーバーから `GearStateData` と `FuelGearGenerator` の状態、変換機2種の状態に混ざっていた回転数・トルクを消す。歯車の値が変わるたびのブロック状態の通知（`NotifyStateChanged`）も消す。

**Files:**
- Delete: `moorestech_server/Assets/Scripts/Game.Gear/Common/GearStateDetail.cs`、`moorestech_server/Assets/Scripts/Game.Block/Blocks/Gear/FuelGearGeneratorBlockStateDetail.cs`、`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/GearRoleStateDetailTest.cs`、`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/SimpleGearServiceNotifyStateChangedTest.cs`（各 `.meta` も）
- Modify: `moorestech_server/Assets/Scripts/Game.Gear/Common/IGearEnergyTransformer.cs`（`NotifyStateChanged` を削除）
- Modify: `moorestech_server/Assets/Scripts/Game.Gear/Common/GearTickUpdater.cs`・`GearNetworkDatastore.cs`・`moorestech_server/Assets/Scripts/Game.Gear/Topology/GearServerNetworkBinding.cs`（状態通知の経路を削除）
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/Gear/SimpleGearService.cs`・`GearEnergyTransformerComponent.cs`・`FuelGearGeneratorComponent.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/GearChainPole/GearChainPoleComponent.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/GearToElectric/GearToElectricGeneratorBlockStateDetail.cs`・`GearToElectricGeneratorComponent.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/ElectricToGear/ElectricToGearGeneratorBlockStateDetail.cs`・`ElectricToGearGeneratorComponent.cs`
- Modify（テスト）: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/FuelGearGeneratorTest.cs`、`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/GearToElectricGenerationStateTest.cs:112-143`、`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/GearOverloadBreakageTest.cs:173`、`moorestech_server/Assets/Scripts/Tests/UnitTest/Game/GearTopology/GearNetworkTestDirtyRebuild.cs`・`GearNetworkOrderIndependenceTest.cs`、`moorestech_client/Assets/Scripts/Client.Tests/Ui/State/BlockInventory/Special/Source/SpecialBlockDetailReaderGearTest.cs:78`、`moorestech_client/Assets/Scripts/Client.Tests/EditModeInPlayingTest/BlockStateTickBundleRoutingTest.cs`
- Modify（録画シナリオ）: `.agents/skills/unity-playmode-recorded-playtest/scenarios/connect/rotary-generator-ui.cs:84`

**Interfaces:**
- Consumes: Task 7・8 完了（クライアントに `GearStateDetail` の読み手が無い）、`GearNetworkClientCache.TryReadGear`（Task 6）
- Produces:
  - `IGearEnergyTransformer` から `NotifyStateChanged()` を削除。`GearEnergyTransformer` は `IBlockStateObservable` を実装しなくなる
  - `GearToElectricGeneratorBlockStateDetail(ElectricPower suppliedPower, GearToElectricGenerationState generationState)`（`GearStateDetail` を継承しない。`[Key(8)] GeneratedElectricPower`・`[Key(10)] GenerationState` のキー番号は変えない）
  - `ElectricToGearGeneratorBlockStateDetail(int selectedIndex, float chargeRate, ElectricPower consumedPower, float batteryRemaining)`（`GearStateDetail` を継承しない。`const string BlockStateDetailKey` は `new` を外す。`[Key(7)]`〜`[Key(10)]` は変えない）

- [ ] **Step 1: 歯車の状態通知の経路を消す**

- `Game.Gear/Common/IGearEnergyTransformer.cs`: `NotifyStateChanged` の宣言とそのコメント2行を消す。
- `Game.Gear/Common/GearTickUpdater.cs`: `Update()` の最後の `_gearNetworkDatastore.NotifySteppedGearStates();` を消す。クラス先頭のコメントを「溜まった外部入力を網へ書いて需給を計算し、過負荷判定・発電機の毎tick駆動を順に行う」「writes accumulated inputs into the graph and settles supply-demand, then overload checks and per-tick generator driving」にする。
- `Game.Gear/Common/GearNetworkDatastore.cs`: `NotifySteppedGearStates` メソッドと、`StepWithPendingInputs` の `Array.Copy(graph.NetworkDirty, _binding.SteppedNetworks, graph.NetworkCount);` の行を消す（`using System;` が不要になれば消す）。
- `Game.Gear/Topology/GearServerNetworkBinding.cs`: `SteppedNetworks` フィールドとコメント、コンストラクタの `SteppedNetworks = new bool[graph.NetworkCount];` を消す。
- `Game.Block/Blocks/Gear/SimpleGearService.cs`: `BlockStateChange`・`_onBlockStateChange`・差分検知の4フィールド（`_hasNotifiedOnce`・`_lastIsClockwise`・`_lastRpm`・`_lastTorque`）・`Role`・`NotifyStateChanged`・`GetBlockStateDetail`・`Destroy` を消す。`using MessagePack;`・`using UniRx;`・`using System;`・`using UnityEngine;` のうち不要になったものを消す。クラス先頭のコメントを「gearの現在値導出と接続列挙を担うサービス。現在値は保持せず、毎回所属networkから導出する」「Service deriving gear current values and enumerating connections. Holds no current values; derives them from the owning network each call」にする。
- `Game.Block/Blocks/Gear/GearEnergyTransformerComponent.cs`: クラス宣言を `public class GearEnergyTransformer : IGearEnergyTransformer` にし、`OnChangeBlockState`・`GetBlockStateDetails`・`NotifyStateChanged` を消す。`Destroy` の `_simpleGearService.Destroy();` を消す。不要になった `using System;`・`using UniRx;` を消す。
- `Game.Block/Blocks/GearChainPole/GearChainPoleComponent.cs`: コンストラクタの `_gearService.BlockStateChange.Subscribe(_ => _onChangeBlockState.OnNext(Unit.Default));`、`NotifyStateChanged`、`Destroy` の `_gearService.Destroy();` を消し、`GetBlockStateDetails` を次にする（チェーンの接続だけを返す。チェーンの線は全員が見るのでこの状態は残る）:

```csharp
        public BlockStateDetail[] GetBlockStateDetails()
        {
            // チェーン接続情報をシリアライズして返す
            // Serialize and return chain connection information
            var stateDetail = new GearChainPoleStateDetail(ConnectionLinePartnerMessagePack.CreateArray(_chainLookup.Targets));
            var bytes = MessagePackSerializer.Serialize(stateDetail);
            return new[] { new BlockStateDetail(GearChainPoleStateDetail.BlockStateDetailKey, bytes) };
        }
```

- `IGearEnergyTransformer` の偽物3つから `NotifyStateChanged` を消す: `Tests/UnitTest/Game/GearTopology/GearNetworkTestDirtyRebuild.cs` の `FakeGear`、`Tests/UnitTest/Game/GearTopology/GearNetworkOrderIndependenceTest.cs` の `OrderTestTransformer`、`Tests/CombinedTest/Core/Gear/GearOverloadBreakageTest.cs:173` の `FixedCurrentGearTransformer`。
- 歯車の `OnChangeBlockState`（`GearEnergyTransformer`・`GearChainPoleComponent` 経由の回転数の変化通知）を購読しているテスト（`GearNetworkTest`・`ElectricToGearGeneratorTest`・`GearToElectricGenerationStateTest` など）がコンパイルエラー・失敗になったら、次のとおり直す: 「回転数が変わったら通知が来る」ことだけを見ているアサートは消す（その通知自体を廃止したため）。通知を合図にして値を読んでいるだけのテストは、通知を待たずに `GameUpdater.UpdateOneTick()` の後で `CurrentRpm` 等を直接読む。変換機の発電状態・充電の通知（`_generationTracker.OnGenerationChanged`・`SetOutputting`）を見ているテストはそのまま通る。

- [ ] **Step 2: 蒸気機関の状態を「発電機の画面用」だけにする**

`Game.Block/Blocks/Gear/FuelGearGeneratorComponent.cs`: クラス宣言はそのまま（`IBlockStateObservable` を自分で実装している）。`OnChangeBlockState` と `GetBlockStateDetails` の `new` 修飾子を外し、`GetBlockStateDetails` を次にする（`FuelGearGenerator` の状態はクライアントに読み手が無いので送らない。`PowerGenerator` は発電機の画面が読む）:

```csharp
        // 直前に状態の変化を告げたときの中身(燃料の残り・燃料の総量・負荷率)。配る中身が動いたtickだけ告げるために持つ
        // The contents (fuel remaining, fuel total, load rate) as of the last state-change notice; kept so only ticks that move the delivered contents notify
        private uint _notifiedRemainingFuelTicks;
        private uint _notifiedCurrentFuelTicks;
        private float _notifiedOperatingRate;

        public BlockStateDetail[] GetBlockStateDetails()
        {
            BlockException.CheckDestroy(this);

            // 燃料の燃え具合は発電機の画面が読む。回転数・トルクは歯車の複製から読まれるのでここには載せない
            // The generator screen reads the fuel burn state; rpm and torque are read from the gear replica and are not carried here
            var network = ServerContext.GetService<IGearNetworkDatastore>().GetGearNetwork(BlockInstanceId);
            var powerGeneratorStateDetail = new PowerGeneratorStateDetail(_fuelService, network.CurrentGearNetworkInfo.OperatingRate);
            return new[] { new BlockStateDetail(PowerGeneratorStateDetail.StateDetailKey, MessagePackSerializer.Serialize(powerGeneratorStateDetail)) };
        }
```

`using System;` が `Array.Copy` のためだけなら消す。

状態の変化を告げる条件を、配る中身（`PowerGenerator` の3つの値）に合わせる。`ConsumeGeneratorTick` の末尾の `if (changed || newRpm.AsPrimitive() > 0f) { _onChangeBlockState.OnNext(Unit.Default); }` を次に置き換える（今の条件は回転数・トルクも配っていた頃のもので、回っている間は中身が変わらなくても毎tick告げていた）:

```csharp
            // 配っている中身(燃料の残り・燃料の総量・負荷率)が動いたtickだけ、状態の変化を告げる
            // Announce a state change only on ticks where the delivered contents (fuel remaining, fuel total, load rate) moved
            var remainingFuelTicks = _fuelService.RemainingFuelTicks;
            var currentFuelTicks = _fuelService.CurrentFuelTicks;
            if (remainingFuelTicks == _notifiedRemainingFuelTicks && currentFuelTicks == _notifiedCurrentFuelTicks && networkLoadRate == _notifiedOperatingRate) return;
            _notifiedRemainingFuelTicks = remainingFuelTicks;
            _notifiedCurrentFuelTicks = currentFuelTicks;
            _notifiedOperatingRate = networkLoadRate;
            _onChangeBlockState.OnNext(Unit.Default);
```

（`FuelGearGeneratorFuelService.RemainingFuelTicks`・`CurrentFuelTicks` の型が `uint` でなければ、3つのフィールドのうち2つをその型にする。`PowerGeneratorStateDetail(FuelGearGeneratorFuelService, float)` がこの2つと負荷率だけから作られること（`PowerGeneratorStateDetail.cs:20-25`）が、この条件の根拠。`changed` は網への通知の判定（Task 4）に使わなくなっていれば、変数ごと `_stateService.TryUpdate(networkLoadRate, out var newRpm, out var newTorque);` の戻り値を捨てる形にする。）

`Tests/CombinedTest/Core/Gear/GearToElectricGenerationStateTest.cs:112-143` は、回転発電機の状態詳細から `CurrentRpm` を読み、「回転が止まった瞬間の通知」を待っている。状態詳細から回転数が無くなり、回転数の変化では通知が来なくなるので、次のように直す。

112〜116 行（記録する中身を、通知の時点のコンポーネントの回転数と状態詳細の2項目にする）:

```csharp
            var snapshots = new List<(float CurrentRpm, GearToElectricGenerationState GenerationState, float GeneratedElectricPower)>();
            var stopAfterElectricMeasurement = true;
            using var subscription = generatorBlock.GetComponent<IBlockStateObservable>().OnChangeBlockState.Subscribe(_ =>
            {
                var detail = ReadDetail();
                snapshots.Add((generator.CurrentRpm.AsPrimitive(), detail.GenerationState, detail.GeneratedElectricPower));
```

135〜138 行（「回転だけ先に止まり、直近の供給は残る」は、通知でなく tick の直後に直接読む。回転数の変化だけでは通知が来ないため）:

```csharp
            Assert.AreEqual(0f, generator.CurrentRpm.AsPrimitive());
            Assert.AreEqual(GearToElectricGenerationState.Generating, ReadDetail().GenerationState);
            Assert.Greater(ReadDetail().GeneratedElectricPower, 0f);
```

131〜134 行と 139〜143 行（`snapshot.CurrentRpm`・`snapshots.First().CurrentRpm`・`snapshots.Last().GenerationState`・`snapshots.Last().CurrentRpm`）は、タプルの要素名が同じなのでそのまま通る。`ReadDetail()` が `GearToElectricGeneratorBlockStateDetail` を作る・読む箇所で `CurrentRpm`・`CurrentTorque`・`IsClockwise` を使っていたら消す。

```bash
git rm moorestech_server/Assets/Scripts/Game.Block/Blocks/Gear/FuelGearGeneratorBlockStateDetail.cs moorestech_server/Assets/Scripts/Game.Block/Blocks/Gear/FuelGearGeneratorBlockStateDetail.cs.meta
git rm moorestech_server/Assets/Scripts/Game.Gear/Common/GearStateDetail.cs moorestech_server/Assets/Scripts/Game.Gear/Common/GearStateDetail.cs.meta
git rm moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/GearRoleStateDetailTest.cs moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/GearRoleStateDetailTest.cs.meta
git rm moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/SimpleGearServiceNotifyStateChangedTest.cs moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/SimpleGearServiceNotifyStateChangedTest.cs.meta
```

`Tests/CombinedTest/Core/Gear/FuelGearGeneratorTest.cs` は `FuelGearGeneratorBlockStateDetail` を8行で参照している。それぞれ、状態詳細から読んでいた値をコンポーネントから直接読む形にする: 回転数・トルクは `generatorComponent.GenerateRpm` / `GenerateTorque`（`FuelGearGeneratorComponent` の公開プロパティ）、蒸気の量・流体IDは `block.GetComponent<FuelGearGeneratorFluidComponent>().SteamTank.Amount` / `.FluidId`。`State`（`FuelGearGeneratorState`）や `SteamConsumptionRate` を検証している箇所は、同じ遷移が回転数で見える検証（加速中は `GenerateRpm` が増える・停止で 0 になる）に書き換える。状態詳細の「キーが存在すること」だけを見ているアサートは消す。書き換えたテストが元と同じ場面（燃料投入→加速→定常→燃料切れ→減速）を通っていることを、テスト名とコメントで保つ。

- [ ] **Step 3: 変換機2種の状態から回転数・トルクを外す**

`Game.Block/Blocks/GearToElectric/GearToElectricGeneratorBlockStateDetail.cs` の全体:

```csharp
using System;
using Game.EnergySystem;
using MessagePack;

namespace Game.Block.Blocks.GearToElectric
{
    // 回転発電機の画面が読む発電の状態。回転数・トルクは歯車の複製から読むので載せない
    // The generation state read by the rotary generator screen; rpm and torque are read from the gear replica and are not carried
    [Serializable]
    [MessagePackObject]
    public class GearToElectricGeneratorBlockStateDetail
    {
        public const string GearGeneratorBlockStateDetailKey = "GearToElectricGenerator";

        // 直近の電力tickで網へ渡した電力
        // Power handed to the network on the latest electric tick
        [Key(8)] public float GeneratedElectricPower { get; set; }

        [Key(10)] public GearToElectricGenerationState GenerationState { get; set; }

        public GearToElectricGeneratorBlockStateDetail(ElectricPower suppliedPower, GearToElectricGenerationState generationState)
        {
            GeneratedElectricPower = suppliedPower.AsPrimitive();
            GenerationState = generationState;
        }

        [Obsolete("Deserialize only")]
        public GearToElectricGeneratorBlockStateDetail()
        {
        }
    }
}
```

`GearToElectricGeneratorComponent.cs`: `OnChangeBlockState` の定義をフィールド初期化からコンストラクタの代入まで含めて次にする（基底が状態を持たなくなったので発電の変化だけを流す）。プロパティ宣言の `new` を外し、コンストラクタの代入を `OnChangeBlockState = _generationTracker.OnGenerationChanged;` にし、その上のコメントを「発電の可視値の変化を通知する」「Notify changes to the generation values」にする。`GetBlockStateDetails` を次にする（`new` を外す）:

```csharp
        public BlockStateDetail[] GetBlockStateDetails()
        {
            BlockException.CheckDestroy(this);

            var detail = new GearToElectricGeneratorBlockStateDetail(new ElectricPower(_generationTracker.SuppliedPower), _generationTracker.State);
            return new[] { new BlockStateDetail(GearToElectricGeneratorBlockStateDetail.GearGeneratorBlockStateDetailKey, MessagePackSerializer.Serialize(detail)) };
        }
```

`Game.Block/Blocks/ElectricToGear/ElectricToGearGeneratorBlockStateDetail.cs` の全体:

```csharp
using System;
using Game.EnergySystem;
using MessagePack;

namespace Game.Block.Blocks.ElectricToGear
{
    // 回転生成機の画面が読む充電と出力モードの状態。回転数・トルクは歯車の複製から読むので載せない
    // The charge and output-mode state read by the rotation generator screen; rpm and torque are read from the gear replica and are not carried
    [Serializable]
    [MessagePackObject]
    public class ElectricToGearGeneratorBlockStateDetail
    {
        public const string BlockStateDetailKey = "ElectricToGearGenerator";

        [Key(7)] public int SelectedIndex { get; set; }

        // 充電率（バッテリー残量 / 容量）
        // Charge rate (battery remaining / capacity)
        [Key(8)] public float ElectricFulfillmentRate { get; set; }

        // 直近の電力tickで充電に消費した電力
        // Power consumed for charging on the latest electric tick
        [Key(9)] public float ConsumedElectricPower { get; set; }

        [Key(10)] public float BatteryRemaining { get; set; }

        public ElectricToGearGeneratorBlockStateDetail(int selectedIndex, float chargeRate, ElectricPower consumedPower, float batteryRemaining)
        {
            SelectedIndex = selectedIndex;
            ElectricFulfillmentRate = chargeRate;
            ConsumedElectricPower = consumedPower.AsPrimitive();
            BatteryRemaining = batteryRemaining;
        }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ElectricToGearGeneratorBlockStateDetail()
        {
        }
    }
}
```

`ElectricToGearGeneratorComponent.cs`: フィールド `_baseStateForward` とそのコメント、コンストラクタの `_baseStateForward = base.OnChangeBlockState.Subscribe(...)` の行を消す。`OnChangeBlockState` と `GetBlockStateDetails` の `new` を外し、`GetBlockStateDetails` を次にする:

```csharp
        public BlockStateDetail[] GetBlockStateDetails()
        {
            BlockException.CheckDestroy(this);

            var chargeRate = BatteryCapacity <= 0f ? 0f : _batteryRemaining / BatteryCapacity;
            var detail = new ElectricToGearGeneratorBlockStateDetail(SelectedIndex, chargeRate, new ElectricPower(_lastChargedPower), _batteryRemaining);
            return new[] { new BlockStateDetail(ElectricToGearGeneratorBlockStateDetail.BlockStateDetailKey, MessagePackSerializer.Serialize(detail)) };
        }
```

クライアントのテスト `SpecialBlockDetailReaderGearTest.cs:78` の `new GearToElectricGeneratorBlockStateDetail(true, new RPM(120f), new Torque(…), suppliedPower, state)` は、後ろの2引数だけを残して `new GearToElectricGeneratorBlockStateDetail(suppliedPower, state)` にする（`suppliedPower`・`state` は元の第4・第5引数の式）。同じテストが回転数120を検証しているなら、`_gearReplica.SetGear(block.BlockInstanceId, new GearRotationReading(true, 120f, <元の第3引数の値>, GearRole.Consumer), GearNetworkInfo.CreateEmpty());` を足して同じ値が歯車の行に出ることを検証する。

- [ ] **Step 4: EditModeInPlayingTest と録画シナリオの待ち条件を複製に替える**

`moorestech_client/Assets/Scripts/Client.Tests/EditModeInPlayingTest/BlockStateTickBundleRoutingTest.cs` はクラス名のとおり「ブロック状態の束の振り分け」を、歯車の状態を材料にして確かめていた。歯車の状態が束に載らなくなるので、材料を「歯車の複製に歯車が現れ、回転数が届くこと」に替える（束の振り分けそのものは Task 11 の EditModeInPlayingTest が別に守る）。`HasGeneratedRpm` を次にし、`using Game.Gear.Common;` を `using Client.Game.InGame.GearNetwork;` に替える。クラスの summary を「歯車ジェネレーターの回転数が歯車の複製でクライアントへ届き、撤去して同じ座標に置き直した後も届くことを確かめる（ADR 0109）」「Verifies a gear generator's rpm reaches the client through the gear replica, including after removing and re-placing at the same position (ADR 0109)」に、テストメソッド名を `歯車ジェネレーターの回転数が複製で届き再設置後も届く` に、アサートの文言の「歯車状態が束で届くべき」を「回転数が歯車の複製で届くべき」にする:

```csharp
            bool HasGeneratedRpm(BlockGameObject view)
            {
                var cache = ClientDIContext.DIContainer.DIContainerResolver.Resolve<GearNetworkClientCache>();
                return cache.TryReadGear(view.BlockInstanceId, out var reading) && Mathf.Approximately(reading.CurrentRpm, GeneratedRpm);
            }
```

（`Resolve` の拡張メソッドのために `using VContainer;` を足す。）

`.agents/skills/unity-playmode-recorded-playtest/scenarios/connect/rotary-generator-ui.cs:84` は `Detail().CurrentRpm >= 40f` で回転数を状態詳細から読んでいる。回転数は歯車の複製から読む形に替える（シナリオ内にローカル関数を足す。`using Client.Game.InGame.GearNetwork;` と `using VContainer;` を足す）:

```csharp
    await p.Until(() => GeneratorRpm() >= 40f && Detail().GenerationState == GearToElectricGenerationState.Idle, 90f, "40 RPM以上で需要なし待機");
```

```csharp
    float GeneratorRpm() => ClientDIContext.DIContainer.DIContainerResolver.Resolve<GearNetworkClientCache>().TryReadGear(generatorObject.BlockInstanceId, out var reading) ? reading.CurrentRpm : 0f;
```

同じシナリオのほかの行が `Detail().CurrentRpm`・`Detail().CurrentTorque`・`Detail().IsClockwise` を読んでいたら、同じ `GeneratorRpm()` 相当の複製の読み出しに替える。

- [ ] **Step 5: コンパイルしテストを実行して通ることを確認する**

Run: `uloop compile --project-path ./moorestech_client`
Expected: ErrorCount 0

Run: `grep -rn "GearStateDetail\|FuelGearGeneratorBlockStateDetail\|DebugCurrentGearState" moorestech_client/Assets/Scripts moorestech_server/Assets/Scripts .agents/skills/unity-playmode-recorded-playtest/scenarios --include=*.cs`
Expected: 0 件

Run: `grep -rn "NotifyStateChanged" moorestech_server/Assets/Scripts/Game.Gear moorestech_server/Assets/Scripts/Game.Block moorestech_server/Assets/Scripts/Tests --include=*.cs`
Expected: 0 件（クライアントの `TrackedBlockHarness.NotifyStateChanged` など、歯車と無関係の同名メソッドは対象外なので、検索の範囲をサーバーの歯車まわりとテストに絞っている）

Run: `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Gear|BeltThroughput|SnapshotReplay|Client\.Tests\.Ui\.State\." --timeout-seconds 1500`
Expected: 全件 PASS（特性テスト4件を含む）

- [ ] **Step 6: コミットする**

```bash
git add -A moorestech_server/Assets/Scripts/Game.Gear moorestech_server/Assets/Scripts/Game.Block/Blocks moorestech_server/Assets/Scripts/Tests moorestech_client/Assets/Scripts/Client.Tests .agents/skills/unity-playmode-recorded-playtest/scenarios/connect/rotary-generator-ui.cs
git commit -m "feat(gear): 歯車と蒸気機関のブロック状態を廃止する"
```

---

### Task 10: 歯車の毎tickの計算がメモリを確保しないことをテストで固定する

**Files:**
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Allocation/GearTickAllocationTest.cs`

**Interfaces:**
- Consumes: `GearTickUpdater.Update()`（Task 4・9 後の形）、`SimpleGearGeneratorExtension.SetGenerateRpm(float)`、`UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()`（前例 `Tests/UnitTest/Core/BeltTransport/Simulation/Parallel/BeltSimulationParallelismTest.cs:70-98`。Unity の Mono では `GC.GetAllocatedBytesForCurrentThread` が常に 0 を返すため）
- Produces: なし（テストのみ）

**確かめる範囲:** `GearTickUpdater.Update()` の1回（溜めた入力を取り出す・網へ書く・需給計算・過負荷判定・発電機の毎tick駆動）。入力が変わらないtickと、発電機の出力と消費側の要求が毎tick変わるtickの両方。ブロック更新・送信（MessagePack の直列化）は範囲外。

- [ ] **Step 1: テストを書く**

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Allocation/GearTickAllocationTest.cs`:

```csharp
using System;
using Game.Block.Blocks.Gear;
using Game.Block.Interface;
using Game.Block.Interface.Extension;
using Game.Context;
using Game.Gear.Common;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.Util;
using UnityEngine;
using UnityEngine.Profiling;

namespace Tests.CombinedTest.Core.Gear.Allocation
{
    // 歯車tick(GearTickUpdater.Update)の定常状態が確保しないことを確かめる(ADR 0109)
    // Verifies the steady-state gear tick (GearTickUpdater.Update) allocates nothing (ADR 0109)
    public class GearTickAllocationTest
    {
        private const int MeasuredTicks = 50;

        [Test]
        public void 入力が変わらない歯車tickは確保しない()
        {
            var (gearTickUpdater, _, _) = CreateWorld();
            AssertMeterIsAlive();

            for (var tick = 0; tick < MeasuredTicks; tick++)
            {
                var before = Profiler.GetMonoUsedSizeLong();
                gearTickUpdater.Update();
                Assert.AreEqual(0, Profiler.GetMonoUsedSizeLong() - before, $"tick {tick} allocated");
            }
        }

        [Test]
        public void 発電機の出力と消費側の要求が毎tick変わる歯車tickも確保しない()
        {
            var (gearTickUpdater, generator, machine) = CreateWorld();

            // 記録器の列が伸び切るまで先に回す(列は足りなくなったときだけ伸びる)
            // Run first until the recorder's columns have grown as far as they will (they only grow when they run out)
            for (var tick = 0; tick < MeasuredTicks; tick++) ChangeInputsAndTick(tick);
            AssertMeterIsAlive();

            for (var tick = 0; tick < MeasuredTicks; tick++)
            {
                // 入力の変更(通知→記録)と歯車tickをまとめて計る
                // Measure the input change (notify → record) and the gear tick together
                var before = Profiler.GetMonoUsedSizeLong();
                ChangeInputsAndTick(tick);
                Assert.AreEqual(0, Profiler.GetMonoUsedSizeLong() - before, $"tick {tick} allocated");
            }

            #region Internal

            void ChangeInputsAndTick(int tick)
            {
                machine.SetTorqueRequestRate(tick % 2 == 0 ? 0.5f : 1f);
                ServerContext.GetService<IGearNetworkDatastore>().NotifyGeneratorOutputChanged(generator);
                gearTickUpdater.Update();
            }

            #endregion
        }

        // 歯車機械＋発電機の網と、発電機—シャフト—大歯車—小歯車の網を置き、計測の前に網を作って暖機する
        // Places a machine-with-generator network and a generator - shaft - big gear - small gear network, builds the graph and warms up before measuring
        private static (GearTickUpdater updater, SimpleGearGeneratorComponent generator, GearEnergyTransformer machine) CreateWorld()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var world = ServerContext.WorldBlockDatastore;
            world.TryAddBlock(ForUnitTestModBlockId.GearMachine, Vector3Int.zero, BlockDirection.North, Array.Empty<BlockCreateParam>(), out var machineBlock);
            world.TryAddBlock(ForUnitTestModBlockId.SimpleGearGenerator, new Vector3Int(0, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out var generatorBlock);
            world.TryAddBlock(ForUnitTestModBlockId.InfinityTorqueSimpleGearGenerator, new Vector3Int(10, 0, 0), BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            world.TryAddBlock(ForUnitTestModBlockId.Shaft, new Vector3Int(10, 0, 1), BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            world.TryAddBlock(ForUnitTestModBlockId.BigGear, new Vector3Int(9, -1, 2), BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            world.TryAddBlock(ForUnitTestModBlockId.Teeth10RequireTorqueTestGear, new Vector3Int(12, 0, 2), BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);

            var generator = generatorBlock.GetComponent<SimpleGearGeneratorComponent>();
            generator.SetGenerateRpm(10f);
            generator.SetGenerateTorque(100f);
            var updater = serviceProvider.GetService<GearTickUpdater>();
            serviceProvider.GetService<GearNetworkDatastore>().RebuildIfDirty();
            for (var tick = 0; tick < MeasuredTicks; tick++) updater.Update();
            return (updater, generator, machineBlock.GetComponent<GearEnergyTransformer>());
        }

        // 対照: 1tickあたり32バイトの確保を計器が拾えることを確かめる(拾えない計器では上の2つのテストが何も守らない)
        // Control: the meter must catch a 32-byte allocation per tick (a meter that cannot would make the two tests above guard nothing)
        [Test]
        public void 計器は1tickあたり32バイトの確保を拾う()
        {
            var (gearTickUpdater, _, _) = CreateWorld();
            AssertMeterIsAlive();

            var allocatedTicks = 0;
            for (var tick = 0; tick < MeasuredTicks; tick++)
            {
                var before = Profiler.GetMonoUsedSizeLong();
                gearTickUpdater.Update();
                _smallAllocation = new byte[32];
                if (0 < Profiler.GetMonoUsedSizeLong() - before) allocatedTicks++;
            }
            Assert.AreEqual(MeasuredTicks, allocatedTicks, "every tick with a 32-byte allocation is detected");
        }

        // 対照の確保が最適化で消えないよう、フィールドへ置く
        // Holds the control allocation in a field so it is not optimized away
        private byte[] _smallAllocation;

        // 計器(ProfilerのMono使用量)が生きていることを配列確保で先に確かめる
        // An array allocation first proves the meter (the Profiler's Mono used size) is alive
        private static void AssertMeterIsAlive()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            var probeBefore = Profiler.GetMonoUsedSizeLong();
            var probe = new int[4096];
            Assert.Less(probeBefore, Profiler.GetMonoUsedSizeLong(), $"allocation meter is alive ({probe.Length})");
        }
    }
}
```

- [ ] **Step 2: コンパイルしテストを実行する**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type class --filter-value "Tests.CombinedTest.Core.Gear.Allocation.GearTickAllocationTest"`
Expected: ErrorCount 0 / 3 件 PASS

対照（`計器は1tickあたり32バイトの確保を拾う`）が落ちた場合は、計器が小さな確保を見逃している。その場合は3つのテストとも、tickごとの判定をやめて「`MeasuredTicks` を 2000 に増やし、ループ全体の前後の差」で判定する形に直す（確保なしの2テストは差が 0、対照は差が 0 より大きい）。それでも対照が拾えなければ、計器を `Unity.Profiling.ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame")` に替える（プロファイラ本体を起動しなくても読め、別スレッドの確保も数える。ループの前に開始し、ループの後に `LastValue`／`CurrentValue` を読む）。この実行環境では `GC.GetAllocatedBytesForCurrentThread()` は常に 0 を返し、`GC.GetTotalMemory` の差分は小さな確保を拾えないので、どちらも使わない。どの計器・どの判定にしたかをコミットメッセージの本文に書く。

確保なしの2テストが落ちた場合は、確保している箇所を突き止めて本番コードを直す（テストを緩めない）。この計画のコードで確保が残りうる箇所と直し方:
- `GearNetworkDatastore.TickOverloadChecks` の `foreach`（`HashSet<T>` を具象型のまま回しているので列挙子は構造体。フィールドの型をインターフェースに変えていないか確かめる）
- `SimpleGearGeneratorExtension`（テスト補助。リフレクションで確保するので、計測中は呼ばず `NotifyGeneratorOutputChanged` を直接呼んでいる）
- `GearEnergyTransformer.SetTorqueRequestRate` → `ServerContext.GetService<IGearNetworkDatastore>()`（DI の解決が確保するなら、`GearEnergyTransformer` のコンストラクタで1度だけ解決してフィールドに持つ形に直す。同じ直しを `FuelGearGeneratorComponent`・`ElectricToGearGeneratorComponent`・`GearChainPoleComponent`・`GearOverloadBreakageComponent`・`SimpleGearService` の `ServerContext.GetService<IGearNetworkDatastore>()` にも入れる）
- `Debug.LogError`（`GearTickDiffApplier.Apply` が false を返している＝サーバーの記録が網と食い違っている。確保の問題でなく不具合なので原因を直す）

- [ ] **Step 3: コミットする**

```bash
git add moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Allocation/GearTickAllocationTest.cs moorestech_server/Assets/Scripts/Tests/CombinedTest/Core/Gear/Allocation/GearTickAllocationTest.cs.meta
git commit -m "test(gear): 歯車tickの定常状態が確保しないことを固定する"
```

（Step 2 で本番コードを直した場合は、そのファイルも同じコミットに含め、メッセージを `perf(gear): 歯車tickの確保をなくし、テストで固定する` にする。）

---

### Task 11: ブロック状態の束に「変わった項目だけ」を載せる

今は1ブロックのどれか1項目が変わると全項目を送り直している（`BlockSystem.GetBlockState()` が全項目を1つの辞書にし、`ChangeBlockStateEventPacket` が辞書全体のバイト列で前回と比べるため）。比較を項目（キー）単位にし、束には変わった項目だけを載せる。クライアントは届いた項目を、保持している状態へ項目単位で上書きする。

**Files:**
- Create: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/BlockState/BlockStateMessagePack.cs`（`ChangeBlockStateEventPacket.cs` から `BlockStateMessagePack` と `BlockStatesTickBundleMessagePack` を移す。名前空間は `Server.Event.EventReceive` のまま）
- Create: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/BlockState/BlockStateChangeLedger.cs`
- Create: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/BlockState/BlockStateBundleWriter.cs`
- Modify: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/ChangeBlockStateEventPacket.cs`（全体を置き換え）
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/Block/State/HeldBlockState.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Block/BlockGameObject.cs:47,59-63,144-158`
- Modify（テスト）: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/EventTestUtil.cs`、`ChangeBlockStateEventPacketDedupTest.cs`、`BlockStatesTickBundleTest.cs`、`ChangeBlockEventPacketTest.cs`（同じフォルダ）
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/BlockState/BlockStatePerKeyDiffTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Block/BlockGameObjectStateMergeTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/EditModeInPlayingTest/BlockStatePartialBundleRoutingTest.cs`

**Interfaces:**
- Consumes: `EventProtocolProvider.AddBroadcastEvent(string, byte[])`、`ServerContext.WorldBlockDatastore.OnBlockStateChange`（`(BlockState state, WorldBlockData blockData)`）、`WorldBlockUpdateEvent.OnTickEndStatesCommitted`・`OnBlockRemoveEvent`・`OnBlockPlaceEvent`
- Produces:
  - `Server.Event.EventReceive.BlockStateMessageKind`（`enum { Changed = 0, Full = 1, OpenScreen = 2 }`。`Changed`＝全員向けの変わった項目、`Full`＝初回取得への返答（全員向けの全項目）、`OpenScreen`＝画面を開いている人向け（Task 12 で使う））
  - `BlockStateMessagePack`: `[Key(0)] Dictionary<string, byte[]> CurrentStateDetail`（**載っているのはその送信で届ける項目だけ**）、`[Key(1)] Vector3IntMessagePack Position`、`[Key(2)] BlockStateMessageKind Kind`。コンストラクタ `(BlockState state, Vector3Int pos)`（全項目・`Kind = Full`。既存の呼び手用）と `(Dictionary<string, byte[]> details, Vector3Int pos, BlockStateMessageKind kind)`
  - `Server.Event.EventReceive.BlockStateChangeLedger`（`internal sealed class`。`void TakeChanges(Vector3Int pos, BlockState state, List<KeyValuePair<string, byte[]>> changed)`、`void Remember(Vector3Int pos, BlockState state)`、`void Forget(Vector3Int pos)`）
  - `Server.Event.EventReceive.BlockStateBundleWriter`（`internal static class`。`byte[] SerializeState(List<KeyValuePair<string, byte[]>> items, Vector3Int pos, BlockStateMessageKind kind)`、`byte[] BuildBundle(List<(Vector3Int pos, byte[] payload)> states)`）
  - `ChangeBlockStateEventPacket.QueueChangedState((BlockState state, WorldBlockData blockData) state)`・`QueueStateForInitialPull((BlockState state, WorldBlockData blockData) state)`（シグネチャは今と同じ）
  - `BlockGameObject.ApplyBlockState(BlockStateMessagePack state)`: 項目単位の上書き。状態処理（`IBlockStateChangeProcessor`）は、そのブロックが `Full` を1回受け取った後だけ、上書き後の全体を渡して呼ぶ
  - `Client.Game.InGame.Block.HeldBlockState`（`readonly BlockStateMessagePack State`・`bool HasReceivedFull`・`void SetPosition(Vector3Int position)`・`void Merge(BlockStateMessagePack arrived)`）。受信の段階は列挙1本（`NotReceived`／`ChangedItemsOnly`／`FullReceived`）で持つ
  - `EventTestUtil.MergeBlockStates(List<BlockStateMessagePack> states, Vector3Int pos)`（テスト補助。その座標に届いた項目を順に上書きした辞書を返す）

**約束と、その確かめ方:**
- 1つのブロックが出す項目の集合は、そのブロックの寿命中変わらない（項目が消えることを通信で表せないため）。Step 1 で全ての出し手を確かめる。サーバーは、前回あった項目が今回無いのを見つけたら `Debug.LogError` を出す（黙って落とさない）。
- クライアントは、あるブロックの `Full` を受け取るまで、そのブロックの状態処理を呼ばない（途中参加直後に「変わった項目だけ」が先に届いても、項目の欠けた状態を状態処理へ渡さないため）。`Full` は、ブロックの表示物を作ったときに必ず要求している（`BlockGameObject.Initialize` の `RequestBlockState`）ので必ず届く。状態を1つも出さないブロックにも、サーバーは空の `Full` を返す（`RequestBlockStateProtocol` は `GetBlockState()` が空の辞書でも `QueueStateForInitialPull` を呼ぶ）。届く前に受け取った項目は捨てずに保持へ上書きしておく。

- [ ] **Step 1: 項目の集合が寿命中に変わらないことを、全ての出し手で確かめる**

`grep -rn "GetBlockStateDetails" moorestech_server/Assets/Scripts/Game.Block --include=*.cs` で `GetBlockStateDetails()` の実装を全部開き、返す項目（キー）が呼び出しごとに増減しうる実装を探す（`if` の中で `details.Add(...)` している・配列の長さが状態で変わる等）。計画時点で分かっている候補は1つ:

- `Game.Block/Blocks/PowerGenerator/VanillaElectricGeneratorComponent.cs:173-177`: `if (_fuelService.TryGetFuelTank(out var tank))` のときだけ `FluidMachineInventory` を足している。`VanillaElectricGeneratorFuelService.TryGetFuelTank`（`:72`）が、ブロックのマスタ（液体燃料を使う発電機かどうか）だけで決まるなら集合は変わらない。燃料の有無など実行時の状態で true/false が変わるなら集合が変わる。

集合が実行時に変わる実装が見つかった場合の直し方: その項目を「常に出す」形にする（無いときは中身が空の同じ型を直列化して出す。例: `TryGetFuelTank` が false のときは `new FluidMachineInventoryStateDetail(new List<FluidMessagePack>(), new List<FluidMessagePack>())`）。クライアントの読み手（`BlockFluidSlotReading`）は空のリストを「液体の枠なし」として扱うので表示は変わらない。直した実装と、変わらないと判断した実装の一覧を、このタスクのコミットメッセージの本文に書く。

- [ ] **Step 2: 通信形を別ファイルへ移し、送信の種類を足す**

`moorestech_server/Assets/Scripts/Server.Event/EventReceive/BlockState/BlockStateMessagePack.cs`:

```csharp
using System;
using System.Collections.Generic;
using Game.Block.Interface.State;
using MessagePack;
using Server.Util.MessagePack;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // ブロック状態1件の送信の種類
    // The kind of one block-state send
    public enum BlockStateMessageKind
    {
        // 全員向けの、前回から変わった項目
        // Items changed since the last send, for everyone
        Changed = 0,

        // 初回取得への返答(全員向けの全項目)。受け手はこれを1回受け取るまで、そのブロックの状態処理を呼ばない
        // The reply to the initial pull (every broadcast item); the receiver calls no state processor for the block until it has received one
        Full = 1,

        // そのブロックの画面を開いているプレイヤーにだけ届く項目
        // Items delivered only to players who have the block's screen open
        OpenScreen = 2,
    }

    // ブロック1つの状態の通信形。載っているのはその送信で届ける項目だけで、受け手は保持している状態へ項目単位で上書きする
    // Wire form of one block's state; it carries only the items of that send, and the receiver overwrites its held state item by item
    [MessagePackObject]
    public class BlockStateMessagePack
    {
        /// <summary>
        /// key Component key, value Component state
        /// </summary>
        [Key(0)] public Dictionary<string, byte[]> CurrentStateDetail { get; set; }

        [Key(1)] public Vector3IntMessagePack Position { get; set; }

        [Key(2)] public BlockStateMessageKind Kind { get; set; }

        public TBlockState GetStateDetail<TBlockState>(string stateKey)
        {
            return CurrentStateDetail.GetStateDetail<TBlockState>(stateKey);
        }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public BlockStateMessagePack()
        {
        }

        // 全項目を載せる(直接応答のプロトコルとテスト用)
        // Carries every item (for the direct-response protocols and tests)
        public BlockStateMessagePack(BlockState state, Vector3Int pos)
        {
            CurrentStateDetail = state.CurrentStateDetails;
            Position = new Vector3IntMessagePack(pos);
            Kind = BlockStateMessageKind.Full;
        }

        public BlockStateMessagePack(Dictionary<string, byte[]> details, Vector3Int pos, BlockStateMessageKind kind)
        {
            CurrentStateDetail = details;
            Position = new Vector3IntMessagePack(pos);
            Kind = kind;
        }
    }

    // 1tick分の状態の束。発生順に並び、同じ座標が複数回載りうる。送信側はBlockStateBundleWriterで同じバイト列を手組みする
    // One tick's bundle of block states in the order they happened, possibly several per position; the sender hand-builds the same bytes in BlockStateBundleWriter
    [MessagePackObject]
    public class BlockStatesTickBundleMessagePack
    {
        [Key(0)] public BlockStateMessagePack[] States { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public BlockStatesTickBundleMessagePack()
        {
        }

        public BlockStatesTickBundleMessagePack(BlockStateMessagePack[] states)
        {
            States = states;
        }
    }
}
```

- [ ] **Step 3: 項目単位の差分の台帳と、束の組み立てを書く**

`moorestech_server/Assets/Scripts/Server.Event/EventReceive/BlockState/BlockStateChangeLedger.cs`:

```csharp
using System;
using System.Collections.Generic;
using Game.Block.Interface.State;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // 座標ごと・項目ごとに、最後に送る対象として見た状態のバイト列を覚え、前回から変わった項目だけを取り出す
    // Remembers, per position and per item, the bytes last seen for sending, and takes out only the items changed since
    internal sealed class BlockStateChangeLedger
    {
        private readonly Dictionary<Vector3Int, Dictionary<string, byte[]>> _lastDetails = new();
        private readonly List<string> _missingKeys = new();

        // 前回から変わった項目を changed へ入れる(呼び手の使い回しのリスト。変化が無ければ空のまま)。台帳は今回の値で更新する
        // Fills changed with the items changed since the last call (the caller's reused list; it stays empty when nothing changed) and updates the ledger to the current values
        public void TakeChanges(Vector3Int pos, BlockState state, List<KeyValuePair<string, byte[]>> changed)
        {
            changed.Clear();
            var current = state.CurrentStateDetails;
            if (!_lastDetails.TryGetValue(pos, out var last))
            {
                last = new Dictionary<string, byte[]>(current.Count);
                _lastDetails[pos] = last;
            }

            foreach (var detail in current)
            {
                if (last.TryGetValue(detail.Key, out var lastBytes) && detail.Value.AsSpan().SequenceEqual(lastBytes)) continue;
                last[detail.Key] = detail.Value;
                changed.Add(detail);
            }

            ReportMissingKeys(pos, current, last);
        }

        // 全項目を「送った」として覚える(初回取得への返答用)
        // Remembers every item as sent (for the reply to the initial pull)
        public void Remember(Vector3Int pos, BlockState state)
        {
            _lastDetails[pos] = new Dictionary<string, byte[]>(state.CurrentStateDetails);
        }

        public void Forget(Vector3Int pos)
        {
            _lastDetails.Remove(pos);
        }

        // 前回あった項目が今回無いのは、ブロックの項目の集合が寿命中に変わった印。通信では「消えた」を表せないので開発者へ知らせる
        // An item present last time but absent now means the block's item set changed during its life; the wire cannot express a removal, so report it to developers
        private void ReportMissingKeys(Vector3Int pos, Dictionary<string, byte[]> current, Dictionary<string, byte[]> last)
        {
            if (last.Count == current.Count) return;
            _missingKeys.Clear();
            foreach (var key in last.Keys)
            {
                if (!current.ContainsKey(key)) _missingKeys.Add(key);
            }
            foreach (var key in _missingKeys)
            {
                last.Remove(key);
                Debug.LogError($"[BlockState] The block at {pos} stopped reporting state item '{key}'. Clients keep the last value because a removed item cannot be sent.");
            }
        }
    }
}
```

`moorestech_server/Assets/Scripts/Server.Event/EventReceive/BlockState/BlockStateBundleWriter.cs`:

```csharp
using System.Buffers;
using System.Collections.Generic;
using MessagePack;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // ブロック状態の1件の直列化と、束のバイト列の手組み。全員向けと画面を開いている人向けの両方がここを通る
    // Serializes one block state and hand-builds the bundle bytes; both the broadcast and the open-screen deliveries go through here
    internal static class BlockStateBundleWriter
    {
        public static byte[] SerializeState(List<KeyValuePair<string, byte[]>> items, Vector3Int pos, BlockStateMessageKind kind)
        {
            var details = new Dictionary<string, byte[]>(items.Count);
            foreach (var item in items) details[item.Key] = item.Value;
            return MessagePackSerializer.Serialize(new BlockStateMessagePack(details, pos, kind));
        }

        // 溜めたバイト列を継ぎ、BlockStatesTickBundleMessagePackと同じバイト列を組む（1件1回のシリアライズで済ませるため）
        // Splices the queued bytes into the exact bytes of BlockStatesTickBundleMessagePack, so each state is serialized only once
        public static byte[] BuildBundle(List<(Vector3Int pos, byte[] payload)> states)
        {
            var buffer = new ArrayBufferWriter<byte>();
            var writer = new MessagePackWriter(buffer);

            // 外箱は[States]の1要素配列、Statesは各BlockStateMessagePackの配列
            // The outer object is the one-element array [States]; States is the array of BlockStateMessagePack
            writer.WriteArrayHeader(1);
            writer.WriteArrayHeader(states.Count);
            foreach (var (_, statePayload) in states) writer.WriteRaw(statePayload);
            writer.Flush();

            return buffer.WrittenSpan.ToArray();
        }
    }
}
```

- [ ] **Step 4: `ChangeBlockStateEventPacket` を項目単位にする**

`moorestech_server/Assets/Scripts/Server.Event/EventReceive/ChangeBlockStateEventPacket.cs` の全体:

```csharp
using System.Collections.Generic;
using Game.Block.Interface.State;
using Game.Context;
using Game.World.Interface.DataStore;
using MessagePack;
using UniRx;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // tick内の状態変化を発生順に溜め、tick末尾に束ねて送信。束に載せるのは前回から変わった項目だけ
    // Queues block state changes in the order they happen and broadcasts them as one bundled event at tick end (ADR 0091); only the items changed since the last send are carried (ADR 0109)
    public class ChangeBlockStateEventPacket : IBootInitializable
    {
        public const string EventTag = "va:event:blockStatesTickBundle";

        private readonly EventProtocolProvider _eventProtocolProvider;
        private readonly BlockStateChangeLedger _ledger = new();

        // 変わった項目の受け皿。毎回の確保を避けるため使い回す
        // Receives the changed items; reused so no call allocates it
        private readonly List<KeyValuePair<string, byte[]>> _changedItems = new();

        // tick末尾の送信まで溜める状態変化。同じ座標の途中の状態も発生順に残す
        // State changes held until the tick-end broadcast; intermediate states of a position are kept in order
        private readonly List<(Vector3Int pos, byte[] payload)> _pendingStates = new();

        public ChangeBlockStateEventPacket(EventProtocolProvider eventProtocolProvider)
        {
            _eventProtocolProvider = eventProtocolProvider;
        }

        public void Load()
        {
            ServerContext.WorldBlockDatastore.OnBlockStateChange.Subscribe(QueueChangedState);
            ServerContext.WorldBlockUpdateEvent.OnBlockRemoveEvent.Subscribe(OnBlockRemove);
            ServerContext.WorldBlockUpdateEvent.OnBlockPlaceEvent.Subscribe(OnBlockPlace);
            ServerContext.WorldBlockUpdateEvent.OnTickEndStatesCommitted.Subscribe(_ => BroadcastPendingStates());
        }

        // 購読経路用。前回から変わった項目だけを溜め、何も変わっていなければ溜めない
        // Subscription path: queues only the items changed since the last time, and nothing when none changed
        public void QueueChangedState((BlockState state, WorldBlockData blockData) state)
        {
            var pos = state.blockData.BlockPositionInfo.OriginalPos;
            _ledger.TakeChanges(pos, state.state, _changedItems);
            if (_changedItems.Count == 0) return;
            _pendingStates.Add((pos, BlockStateBundleWriter.SerializeState(_changedItems, pos, BlockStateMessageKind.Changed)));
        }

        // 初期pull経路専用。差分スキップをせず全項目を溜める
        // Initial-pull path only: queues every item without the diff skip
        public void QueueStateForInitialPull((BlockState state, WorldBlockData blockData) state)
        {
            var pos = state.blockData.BlockPositionInfo.OriginalPos;
            _ledger.Remember(pos, state.state);
            _pendingStates.Add((pos, MessagePackSerializer.Serialize(new BlockStateMessagePack(state.state.CurrentStateDetails, pos, BlockStateMessageKind.Full))));
        }

        // tick末尾の通知で1回送る。変化0件なら送らない
        // Sent once on the tick-end signal; nothing is sent for a tick without changes
        private void BroadcastPendingStates()
        {
            if (_pendingStates.Count == 0) return;

            var payload = BlockStateBundleWriter.BuildBundle(_pendingStates);
            _pendingStates.Clear();
            _eventProtocolProvider.AddBroadcastEvent(EventTag, payload);
        }

        // ブロック削除時に差分記録と溜めた状態を掃除する。放置すると同座標に再設置された別ブロックへ旧状態が届きうる
        // Clean up the diff record and the pending state on removal; otherwise a block re-placed at the same position could receive stale state
        private void OnBlockRemove(BlockRemoveProperties properties)
        {
            ForgetPosition(properties.BlockData.BlockPositionInfo.OriginalPos);
        }

        // Destroy中発火でstale再登録された場合に備え、設置時にも同座標の記録を掃除する
        // Also clear on placement in case Destroy() re-registers a stale entry at this position
        private void OnBlockPlace(BlockPlaceProperties properties)
        {
            ForgetPosition(properties.BlockData.BlockPositionInfo.OriginalPos);
        }

        private void ForgetPosition(Vector3Int pos)
        {
            _ledger.Forget(pos);
            _pendingStates.RemoveAll(pending => pending.pos == pos);
        }
    }
}
```

直接応答の `BlockStateProtocol`・`AllBlockStateProtocol` は変えない（`BlockStateMessagePack(BlockState, Vector3Int)` で全項目・`Kind = Full` を返し続ける。クライアントの呼び手 `WorldQueryApi.GetBlockState` は未使用。判断記録「検査の指摘の扱い」の「弱 W7」の行）。

- [ ] **Step 5: クライアントで項目単位に上書きする**

`BlockGameObject.cs` は今 164 行。保持している状態の扱い（上書き・受信の段階・Task 12 で足す画面用の項目）をここへ書き足すと 200 行を超えるので、別のクラスに持たせる。

`moorestech_client/Assets/Scripts/Client.Game/InGame/Block/State/HeldBlockState.cs`:

```csharp
using System.Collections.Generic;
using Server.Event.EventReceive;
using Server.Util.MessagePack;
using UnityEngine;

namespace Client.Game.InGame.Block
{
    // ブロック1つがクライアントで保持している状態。届いた項目を項目単位で上書きし、受信がどこまで進んだかを持つ
    // The state one block holds on the client: arrived items overwrite it item by item, and it tracks how far reception has got
    public sealed class HeldBlockState
    {
        // 上書き後の全体。項目が1つも届いていない間は空の辞書
        // The merged whole; an empty dictionary while no item has arrived
        public readonly BlockStateMessagePack State = new(new Dictionary<string, byte[]>(), Vector3Int.zero, BlockStateMessageKind.Full);

        private Reception _reception = Reception.NotReceived;

        // 全項目(Kind = Full)を1回でも受け取ったか。状態処理を呼んでよいのはこれが true になってから
        // Whether a full state (Kind = Full) has arrived at least once; state processors may run only once this is true
        public bool HasReceivedFull => _reception == Reception.FullReceived;

        public void SetPosition(Vector3Int position)
        {
            State.Position = new Vector3IntMessagePack(position);
        }

        // 届いた項目を保持へ上書きする
        // Overwrites the held state with the arrived items
        public void Merge(BlockStateMessagePack arrived)
        {
            foreach (var detail in arrived.CurrentStateDetail) State.CurrentStateDetail[detail.Key] = detail.Value;
            if (arrived.Kind == BlockStateMessageKind.Full) _reception = Reception.FullReceived;
            else if (_reception == Reception.NotReceived) _reception = Reception.ChangedItemsOnly;
        }

        // 受信の段階。未受信・変わった項目だけ受信・全項目を受信済み、を1本で表す
        // The reception stage in one value: nothing received, only changed items received, a full state received
        private enum Reception
        {
            NotReceived,
            ChangedItemsOnly,
            FullReceived,
        }
    }
}
```

`moorestech_client/Assets/Scripts/Client.Game/InGame/Block/BlockGameObject.cs`: フィールド `private BlockStateMessagePack _blockStateMessagePack;` を `private readonly HeldBlockState _heldBlockState = new();` に替え、`Initialize` の `BlockPosInfo = posInfo;` の次の行に `_heldBlockState.SetPosition(posInfo.OriginalPos);` を足す。`ApplyBlockState` と `GetStateDetail` を次にする:

```csharp
        // 届いた項目を保持している状態へ項目単位で上書きし、上書き後の全体を全プロセッサへ渡す。例外は隔離しない（ADR 0091）
        // Overwrites the held state item by item with the arrived items, then passes the merged whole to every processor; exceptions are not isolated here (ADR 0091)
        internal void ApplyBlockState(BlockStateMessagePack state)
        {
            _heldBlockState.Merge(state);

            // 全項目を1回受け取るまでは状態処理を呼ばない(変わった項目だけが先に届いても、項目の欠けた状態を渡さない)
            // No state processor runs until one full state has arrived (items-only arrivals must not hand processors a state with items missing)
            // silent-ok: 全項目は表示物の生成時に必ず要求してある(Initialize の RequestBlockState)ので、その返答で呼び始める / 録画テストの電線・チェーンの表示で気づく
            if (_heldBlockState.HasReceivedFull)
            {
                foreach (var processor in BlockStateChangeProcessors)
                {
                    using (BlockStateProfilerMarkers.ForProcessor(processor).Auto()) processor.OnChangeState(_heldBlockState.State);
                }
            }

            _onBlockStateChanged.OnNext(_heldBlockState.State);
        }

        public TBlockState GetStateDetail<TBlockState>(string stateKey)
        {
            return _heldBlockState.State.GetStateDetail<TBlockState>(stateKey);
        }
```

（項目が無いとき `GetStateDetail` は今までどおり `default`（参照型なら null）を返す。`EventPacketUtil.GetStateDetail` が辞書に無いキーで `default` を返すため。`BlockGameObject.cs` の行数は増えない。）

- [ ] **Step 6: テスト補助と既存テストを直す**

`Tests/CombinedTest/Server/PacketTest/Event/EventTestUtil.cs` に足す（`using UnityEngine;` が無ければ足す）:

```csharp
        // その座標に届いた項目を、届いた順に上書きした結果を返す(クライアントが保持する状態と同じ)
        // Returns the items delivered for the position overwritten in arrival order (the same as the state a client holds)
        public static Dictionary<string, byte[]> MergeBlockStates(List<BlockStateMessagePack> states, Vector3Int pos)
        {
            var merged = new Dictionary<string, byte[]>();
            foreach (var state in states)
            {
                if ((Vector3Int)state.Position != pos) continue;
                foreach (var detail in state.CurrentStateDetail) merged[detail.Key] = detail.Value;
            }
            return merged;
        }
```

既存テストの直し方:
- `ChangeBlockStateEventPacketDedupTest.cs`・`BlockStatesTickBundleTest.cs`・`ChangeBlockEventPacketTest.cs`、およびこの3つ以外で束の中身から状態詳細を読んでいるテスト（`RocketLaunchPadStatePacketTest`・`SpaceElevatorEventRecoveryTest`・`SpaceElevatorInletEventRecoveryTest`・`ChainProtocolTest`・`RequestBlockStateProtocolTest`）は、「2回目以降の束の1件にも全項目が載っている」前提で `states[i].GetStateDetail<T>(key)` を読んでいる箇所があれば落ちる。落ちたテストは、読む前に `EventTestUtil.MergeBlockStates(states, pos)` で上書き後の辞書を作り、`merged.GetStateDetail<T>(key)`（`EventPacketUtil` の拡張メソッド。`using Server.Event.EventReceive;`）で読む形に直す。「束の件数」「座標」「同じ中身は溜めない」「初回取得は必ず溜める」「撤去で捨てる」の検証はそのまま通る。
- `BlockStatesTickBundleTest.HandBuiltBundleMatchesSerializedBundleTypeTest`（手組みの束と型を直列化したバイト列の一致）が落ちた場合は、テスト側が比較用に作る `BlockStateMessagePack` を送信側と同じコンストラクタ・同じ `Kind` で作る。

- [ ] **Step 7: 項目単位の差分のテストを書く**

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/BlockState/BlockStatePerKeyDiffTest.cs`（フォルダは新設。名前空間は親と同じ `Tests.CombinedTest.Server.PacketTest.Event` にする。`…Event.BlockState` という名前空間を作ると、テストの中で型 `BlockState` と名前がぶつかるため）:

```csharp
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Core.Update;
using Game.Block.Interface;
using Game.Block.Interface.State;
using Game.Context;
using Game.World.Interface.DataStore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive;
using Tests.Module.TestMod;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    // ブロック状態の束に、前回から変わった項目だけが載ることを確かめる(ADR 0109)
    // Verifies the block-state bundle carries only the items changed since the last send (ADR 0109)
    public class BlockStatePerKeyDiffTest
    {
        private const int PlayerId = 1;
        private static readonly Vector3Int Pos = new(3, 0, 3);

        private static (ChangeBlockStateEventPacket packet, CapturedEventSink sink, WorldBlockData blockData) Setup()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            // シャフトは自分ではブロック状態を出さない。台帳が本物の項目を覚えないので、テストが作った項目だけで検証できる
            // A shaft reports no block state of its own, so the ledger holds no real items and the test's hand-made items are checked in isolation
            ServerContext.WorldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.Shaft, Pos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            var sink = EventTestUtil.RegisterCaptureSink(serviceProvider, PlayerId);
            // 設置のtickを流し切ってから始める
            // Flush the placement tick before starting
            GameUpdater.UpdateOneTick();
            sink.TakeAll();
            return (serviceProvider.GetService<ChangeBlockStateEventPacket>(), sink, ServerContext.WorldBlockDatastore.GetOriginPosBlock(Pos));
        }

        private static BlockState State(byte a, byte b)
        {
            return new BlockState(new Dictionary<string, byte[]> { ["ItemA"] = new[] { a }, ["ItemB"] = new[] { b } });
        }

        [Test]
        public void 変わった項目だけが束に載る()
        {
            var (packet, sink, blockData) = Setup();

            // 1回目はどちらの項目も初めてなので両方載る
            // The first time both items are new, so both are carried
            packet.QueueChangedState((State(1, 1), blockData));
            EventTestUtil.CommitBlockStates();
            var first = EventTestUtil.ExtractBlockStates(sink.TakeAll());
            Assert.AreEqual(1, first.Count);
            Assert.AreEqual(2, first[0].CurrentStateDetail.Count);
            Assert.AreEqual(BlockStateMessageKind.Changed, first[0].Kind);

            // ItemB だけ変えると ItemB だけが載る
            // Changing only ItemB carries only ItemB
            packet.QueueChangedState((State(1, 2), blockData));
            EventTestUtil.CommitBlockStates();
            var second = EventTestUtil.ExtractBlockStates(sink.TakeAll());
            Assert.AreEqual(1, second.Count);
            CollectionAssert.AreEquivalent(new[] { "ItemB" }, second[0].CurrentStateDetail.Keys);
            CollectionAssert.AreEqual(new byte[] { 2 }, second[0].CurrentStateDetail["ItemB"]);
        }

        [Test]
        public void 何も変わっていなければ束を送らない()
        {
            var (packet, sink, blockData) = Setup();
            packet.QueueChangedState((State(1, 1), blockData));
            EventTestUtil.CommitBlockStates();
            sink.TakeAll();

            packet.QueueChangedState((State(1, 1), blockData));
            EventTestUtil.CommitBlockStates();

            Assert.AreEqual(0, EventTestUtil.ExtractBlockStates(sink.TakeAll()).Count);
        }

        [Test]
        public void 初回取得は全項目を載せ全項目の種類で送る()
        {
            var (packet, sink, blockData) = Setup();
            packet.QueueChangedState((State(1, 1), blockData));
            EventTestUtil.CommitBlockStates();
            sink.TakeAll();

            // 何も変わっていなくても、初回取得は全項目を載せる
            // The initial pull carries every item even though nothing changed
            packet.QueueStateForInitialPull((State(1, 1), blockData));
            EventTestUtil.CommitBlockStates();
            var states = EventTestUtil.ExtractBlockStates(sink.TakeAll());

            Assert.AreEqual(1, states.Count);
            Assert.AreEqual(2, states[0].CurrentStateDetail.Count);
            Assert.AreEqual(BlockStateMessageKind.Full, states[0].Kind);
        }

        [Test]
        public void 同じtickの途中の変化は発生順に残り上書きすると最後の値になる()
        {
            var (packet, sink, blockData) = Setup();
            packet.QueueChangedState((State(1, 1), blockData));
            packet.QueueChangedState((State(2, 1), blockData));
            packet.QueueChangedState((State(3, 1), blockData));
            EventTestUtil.CommitBlockStates();
            var states = EventTestUtil.ExtractBlockStates(sink.TakeAll());

            Assert.AreEqual(3, states.Count);
            CollectionAssert.AreEquivalent(new[] { "ItemA" }, states[1].CurrentStateDetail.Keys);
            var merged = EventTestUtil.MergeBlockStates(states, Pos);
            CollectionAssert.AreEqual(new byte[] { 3 }, merged["ItemA"]);
            CollectionAssert.AreEqual(new byte[] { 1 }, merged["ItemB"]);
        }

        [Test]
        public void 項目が消えたらエラーログを出す()
        {
            var (packet, sink, blockData) = Setup();
            packet.QueueChangedState((State(1, 1), blockData));

            LogAssert.Expect(LogType.Error, new Regex("stopped reporting state item 'ItemB'"));
            packet.QueueChangedState((new BlockState(new Dictionary<string, byte[]> { ["ItemA"] = new byte[] { 1 } }), blockData));
            EventTestUtil.CommitBlockStates();
            sink.TakeAll();
        }
    }
}
```

`moorestech_client/Assets/Scripts/Client.Tests/Block/BlockGameObjectStateMergeTest.cs`:

```csharp
using System.Collections.Generic;
using System.Reflection;
using Client.Game.InGame.Block;
using Client.Game.InGame.BlockSystem.StateProcessor;
using NUnit.Framework;
using Server.Event.EventReceive;
using UnityEngine;

namespace Client.Tests.Block
{
    // 届いた項目が保持している状態へ項目単位で上書きされ、状態処理は全項目を受け取った後だけ呼ばれることを確かめる(ADR 0109)
    // Verifies arrived items overwrite the held state item by item, and state processors run only after a full state arrived (ADR 0109)
    public class BlockGameObjectStateMergeTest
    {
        private GameObject _blockObject;
        private BlockGameObject _block;
        private RecordingProcessor _processor;

        [SetUp]
        public void SetUp()
        {
            _blockObject = new GameObject("block");
            _block = _blockObject.AddComponent<BlockGameObject>();
            _processor = new RecordingProcessor();
            _block.BlockStateChangeProcessors.Add(_processor);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_blockObject);
        }

        private static BlockStateMessagePack Message(BlockStateMessageKind kind, params (string key, byte value)[] items)
        {
            var details = new Dictionary<string, byte[]>();
            foreach (var (key, value) in items) details[key] = new[] { value };
            return new BlockStateMessagePack(details, Vector3Int.zero, kind);
        }

        // ApplyBlockState は internal。テストはリフレクションで呼ぶ
        // ApplyBlockState is internal; the test calls it through reflection
        private void Apply(BlockStateMessagePack message)
        {
            typeof(BlockGameObject).GetMethod("ApplyBlockState", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_block, new object[] { message });
        }

        [Test]
        public void 変わった項目だけが届いてもほかの項目は保持される()
        {
            Apply(Message(BlockStateMessageKind.Full, ("ItemA", 1), ("ItemB", 1)));
            Apply(Message(BlockStateMessageKind.Changed, ("ItemB", 2)));

            Assert.AreEqual(2, _processor.Calls);
            CollectionAssert.AreEqual(new byte[] { 1 }, _processor.Last.CurrentStateDetail["ItemA"]);
            CollectionAssert.AreEqual(new byte[] { 2 }, _processor.Last.CurrentStateDetail["ItemB"]);
        }

        [Test]
        public void 全項目を受け取る前に届いた項目は保持するが状態処理は呼ばない()
        {
            Apply(Message(BlockStateMessageKind.Changed, ("ItemB", 5)));
            Assert.AreEqual(0, _processor.Calls);

            // 全項目(ItemA だけ)が届くと、先に届いていた ItemB も含めた全体で呼ばれる
            // When the full state (ItemA only) arrives, the processor gets the whole including the earlier ItemB
            Apply(Message(BlockStateMessageKind.Full, ("ItemA", 1)));
            Assert.AreEqual(1, _processor.Calls);
            CollectionAssert.AreEqual(new byte[] { 5 }, _processor.Last.CurrentStateDetail["ItemB"]);
        }

        [Test]
        public void 何も届いていないブロックの項目は既定値で読める()
        {
            // 最小構成: 状態を1つも受け取っていないブロック
            // The minimal case: a block that has received no state at all
            Assert.IsNull(_block.GetStateDetail<byte[]>("ItemA"));
        }

        private sealed class RecordingProcessor : IBlockStateChangeProcessor
        {
            public int Calls { get; private set; }
            public BlockStateMessagePack Last { get; private set; }

            public void Initialize(BlockGameObject blockGameObject) { }

            public void OnChangeState(BlockStateMessagePack blockState)
            {
                Calls++;
                Last = blockState;
            }
        }
    }
}
```

（`Client.Tests` のアセンブリから `BlockGameObject.ApplyBlockState` が `InternalsVisibleTo` で見える場合は、リフレクションをやめて直接呼ぶ。）

- [ ] **Step 8: 束の振り分けを CI に守らせる EditModeInPlayingTest を足す**

ADR 0091 は「クライアントの束の振り分けは EditModeInPlayingTest で CI に守らせる」と決めている。歯車の状態が束から無くなったので、チェーンポール（接続の状態 `GearChainPole` を全員へ送り続けるブロック）で同じことを守る。

`moorestech_client/Assets/Scripts/Client.Tests/EditModeInPlayingTest/BlockStatePartialBundleRoutingTest.cs`:

```csharp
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
                await LoadMainGame();

                // テスト用modのチェーンポールの名前はマスタから引く
                // The chain pole's name in the test mod is looked up from the master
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
```

（`MasterHolder.BlockMaster.Blocks.Data` の名前が違う場合は、`BlockMaster` が全ブロックの定義を列挙しているプロパティに合わせる。テスト用modにチェーンポールが無い場合は、`ElectricWire` の状態を持つ電柱（`ElectricPoleBlockParam`）で同じ検証をする（`GearChainPoleStateDetail` を `Game.Block.Blocks.ElectricWire.ElectricWireStateDetail` に替える）。どちらも無ければ報告して止まる。）

- [ ] **Step 9: コンパイルしテストを実行して通ることを確認する**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Tests\.CombinedTest\.Server\.PacketTest\.|RocketLaunchPadStatePacketTest|SpaceElevator.*EventRecoveryTest|Client\.Tests\.Block\.|Client\.Tests\.Ui\.State\." --timeout-seconds 1500`
Expected: ErrorCount 0 / 全件 PASS

Run: `uloop run-tests --project-path ./moorestech_client --test-mode EditMode --filter-type regex --filter-value "Client\.Tests\.EditModeInPlayingTest\.(BlockStatePartialBundleRoutingTest|BlockStateTickBundleRoutingTest)" --timeout-seconds 1500`
Expected: 2 件 PASS（「Unity is reloading」エラーが出たら45秒待って再実行）

- [ ] **Step 10: コミットする**

```bash
git add -A moorestech_server/Assets/Scripts/Server.Event/EventReceive moorestech_server/Assets/Scripts/Game.Block moorestech_server/Assets/Scripts/Tests/CombinedTest moorestech_client/Assets/Scripts/Client.Game/InGame/Block moorestech_client/Assets/Scripts/Client.Tests/Block moorestech_client/Assets/Scripts/Client.Tests/Block.meta moorestech_client/Assets/Scripts/Client.Tests/EditModeInPlayingTest
git commit -m "feat(block-state): ブロック状態の束に変わった項目だけを載せる"
```

---

### Task 12: 機械・採掘機・ポンプ・タンク・発電機の状態を、画面を開いているプレイヤーにだけ送る

**Files:**
- Modify: `moorestech_server/Assets/Scripts/Game.Block.Interface/Component/IBlockStateDetail.cs:24-34`（列挙 `BlockStateDelivery` を同じファイルに足し、`BlockStateDetail` に配り先を必須で足す。このディレクトリは既に18ファイルあるので新しいファイルは作らない）
- Modify: `moorestech_server/Assets/Scripts/Game.Block.Interface/State/BlockState.cs`（画面用の項目名の集合を足す）
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/BlockSystem.cs:54-69`
- Modify（`new BlockStateDetail(` の全呼び出し側。配り先は Step 1 の表）: `Game.Block.Interface/State/MachineBlockStateDetail.cs:45`・`CommonMachineBlockStateDetail.cs:55`・`CleanRoomOperabilityStateDetail.cs:26`・`RocketLaunchPad/RocketLaunchPadStateDetail.cs:38`、`Game.Block/Blocks/Miner/VanillaMinerProcessorComponent.cs:280,287`、`Pump/ElectricPumpProcessorComponent.cs:127`・`PumpStateDetailFactory.cs:18`・`PumpFluidOutputComponent.cs:141`、`Machine/VanillaMachineFluidInventoryComponent.cs:195`、`PowerGenerator/VanillaElectricGeneratorComponent.cs:169,176`、`Gear/FuelGearGeneratorComponent.cs`、`TrainRail/ContainerComponents/TrainPlatformFluidContainerComponent.cs:173`・`TrainRail/RailComponentStateDetailComponent.cs:42`・`TrainPlatformTransferStateDetail.cs:24`・`TrainStationNameStateDetail.cs:24`、`ElectricWire/ElectricWireConnectorComponent.cs:147`、`GearChainPole/GearChainPoleComponent.cs`、`GearToElectric/GearToElectricGeneratorComponent.cs`、`ElectricToGear/ElectricToGearGeneratorComponent.cs`、`SpaceElevator/SpaceElevatorClimberComponent.cs:167`（いずれも `moorestech_server/Assets/Scripts/` の下）
- Modify: `moorestech_server/Assets/Scripts/Game.PlayerInventory.Interface/Subscription/IInventorySubscriptionStore.cs`、`moorestech_server/Assets/Scripts/Game.PlayerInventory/InventorySubscriptionStore.cs`
- Create: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/BlockState/OpenScreenBlockStateQueue.cs`
- Create: `moorestech_server/Assets/Scripts/Server.Boot/Loop/PlayerSubscriptionCleanup/DisconnectedPlayerSubscriptionCleaner.cs`
- Modify: `moorestech_server/Assets/Scripts/Server.Boot/Composition/SaveAndEventServiceRegistration.cs:144`
- Modify: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/BlockState/BlockStateBundleWriter.cs`、`moorestech_server/Assets/Scripts/Server.Event/EventReceive/ChangeBlockStateEventPacket.cs`
- Modify: `moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/SubscribeInventoryProtocol.cs:16-40`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/Block/State/OpenScreenBlockStateGate.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Block/State/HeldBlockState.cs`・`moorestech_client/Assets/Scripts/Client.Game/InGame/Block/BlockGameObject.cs`、`moorestech_client/Assets/Scripts/Client.Game/InGame/UI/UIState/State/SubInventoryState.cs:129,160`
- Delete: `moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/CommonMachineBlockStateChangeProcessor.cs`（`.meta` も）
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/Context/BlockGameObjectPrefabContainer.cs:131-133,146-153`、`moorestech_client/Assets/Scripts/Client.Starter/Registration/MainGameModelRegistration.cs:109-111`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/BlockState/OpenScreenBlockStateDeliveryTest.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/BlockState/OpenScreenBlockStateAllocationTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Block/BlockGameObjectStateMergeTest.cs`（テストを1件足す）
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Block/OpenScreenBlockStateGateTest.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/BlockState/OpenScreenBlockStateLifecycleTest.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.PlayerConnection/PlayerConnectionRegistry.cs:27-30`（コメントを実態に合わせる）

**Interfaces:**
- Consumes: Task 11 の `BlockStateChangeLedger`・`BlockStateBundleWriter`・`BlockStateMessageKind.OpenScreen`・`ChangeBlockStateEventPacket`、`IInventorySubscriptionStore.GetSubscribers(ISubInventoryIdentifier)`（`List<int>` を返す。呼ぶたびに確保する）、`BlockInventorySubInventoryIdentifier(Vector3Int position)`、`EventProtocolProvider.AddEvent(int playerId, string tag, byte[] payload)`、`ServerContext.WorldBlockDatastore.GetOriginPosBlock(Vector3Int)`、`IBlock.GetBlockState()`
- Produces:
  - `Game.Block.Interface.Component.BlockStateDelivery`（`enum { Everyone, OpenScreenOnly }`。`IBlockStateDetail.cs` の中に定義する）
  - `BlockStateDetail(string key, byte[] value, BlockStateDelivery delivery)`・`BlockStateDelivery Delivery { get; }`（2引数のコンストラクタは無くす）
  - `BlockState(Dictionary<string, byte[]> currentStateDetails, HashSet<string> openScreenOnlyKeys)`・`readonly HashSet<string> OpenScreenOnlyKeys`（1引数のコンストラクタは無くす）
  - `IInventorySubscriptionStore.HasBlockSubscribers(Vector3Int position)`（確保しない）・`void UnsubscribeAll(int playerId)`
  - `Server.Boot.Loop.PlayerSubscriptionCleanup.DisconnectedPlayerSubscriptionCleaner`（`IBootInitializable`。コンストラクタ `(PlayerConnectionRegistry playerConnectionRegistry, IInventorySubscriptionStore inventorySubscriptionStore)`）
  - `BlockStateBundleWriter.SplitByDelivery(List<KeyValuePair<string, byte[]>> items, BlockState state, List<KeyValuePair<string, byte[]>> everyone, List<KeyValuePair<string, byte[]>> openScreen)`・`CollectAll(BlockState state, List<KeyValuePair<string, byte[]>> items)`（配り先の振り分けはここ1か所。`BlockStateChangeLedger.TakeChanges` は Task 11 の形のまま変えない）
  - `ChangeBlockStateEventPacket(EventProtocolProvider eventProtocolProvider, IInventorySubscriptionStore inventorySubscriptionStore)`、`void QueueOpenScreenStateForPlayer(int playerId, Vector3Int pos)`
  - `HeldBlockState.TryMerge(BlockStateMessagePack arrived)`（`Merge` を置き換える。捨てたら false）・`BeginOpenScreen()`・`EndOpenScreen()`、`BlockGameObject.BeginOpenScreenState()`・`EndOpenScreenState()`
  - `Client.Game.InGame.Block.OpenScreenBlockStateGate`（`void Open(BlockGameObjectDataStore blockGameObjectDataStore, ISubInventorySource source)`・`void Close()`）。`SubInventoryState` が、購読を送る場所で `Open`、解除を送る場所で `Close` を呼ぶ

**送り方:**
- どの項目が「画面を開いている人にだけ」かは、**状態を出すコンポーネントが宣言する**（`BlockStateDetail` の `Delivery`）。送信側（`Server.Event`）とクライアントは項目名の一覧を持たない。
- 「画面を開いている」の判定は、既存のブロックインベントリの購読（`va:invSubscribe`。クライアントは `SubInventoryState.OnEnter` で購読・`OnExit` で解除を送っている）をそのまま使う。新しいプロトコルは足さない。
- 開いた時点: 購読の要求を処理したtickの末尾に、そのブロックの画面用の項目の現在値をその人にだけ1回送る。
- 開いている間: 画面用の項目が変わったtickの末尾に、変わった項目だけを、**送る時点で**その座標を購読している人へ送る（変わった時点で購読していても、tick 末尾までに閉じた人には送らない）。
- どちらも全員向けと同じイベント（`va:event:blockStatesTickBundle`・同じ束の形）で、宛先と `Kind = OpenScreen` だけが違う。クライアントの受け口は増やさない。
- **クライアントが画面用の項目を受け取り始めるのは、購読を送った時点**（`SubInventoryState.OnEnter` で `va:invSubscribe` を送るのと同じ場所）。受け取りをやめるのは解除を送った時点。インベントリの中身の応答（`ApplyInventory`）や `OpenBlockDetailTracker` の追跡開始を待たない（サーバーは購読とインベントリ要求を別のパケットとして処理するので、現在値の束がインベントリの応答より先に届くことがある。待っていると現在値を取りこぼし、状態の変わらないブロックは閉じて開き直すまで区画が出ない）。サーバーが送る画面用の項目は購読を処理した後の値だけで、通信は順序を保つので、「購読を送った後に届く画面用の項目」は必ず今回開いた後の値になる。
- **クライアントは、受け取り中でないブロック宛ての `OpenScreen` を保持しない。** 閉じた後に遅れて届いた分は捨て、捨てたことを開発者向けのログへ出す。画面を閉じたら、そのブロックが `OpenScreen` で受け取った項目を保持から消す（ユーザー裁定 A1: 開いた瞬間は現在値が届くまで空欄・古い値は見せない）。
- 初回取得（`Full`）には画面用の項目を載せない。
- 誰も画面を開いていないブロックの画面用の項目が変わっても、送信側は何も確保しない（購読者の有無を確保なしで問う）。

- [ ] **Step 1: 状態を出す側に配り先を宣言させる**

`Game.Block.Interface/Component/IBlockStateDetail.cs` に、`BlockStateDetail` の直前（同じ名前空間 `Game.Block.Interface.Component` の中）へ列挙を足す。このディレクトリは既に18ファイルあるので、新しいファイルは作らない:

```csharp
    // ブロック状態の項目1つの配り先。状態を出すコンポーネントが、その項目の読み手に合わせて宣言する
    // The delivery target of one block-state item, declared by the component that reports it according to who reads the item
    public enum BlockStateDelivery
    {
        // ワールド上の表示など、画面を開いていなくても読まれる項目。全員へ送る
        // Read even without the screen open (world visuals etc.); sent to everyone
        Everyone,

        // そのブロックの画面だけが読む項目。画面を開いているプレイヤーにだけ送る
        // Read only by the block's screen; sent only to players who have that screen open
        OpenScreenOnly,
    }
```

同じファイルの `BlockStateDetail`:
```csharp
    public struct BlockStateDetail
    {
        public string Key { get; }
        public byte[] Value { get; }
        public BlockStateDelivery Delivery { get; }

        public BlockStateDetail(string key, byte[] value, BlockStateDelivery delivery)
        {
            Key = key;
            Value = value;
            Delivery = delivery;
        }
    }
```

`Game.Block.Interface/State/BlockState.cs`:

```csharp
    public class BlockState
    {
        public readonly Dictionary<string, byte[]> CurrentStateDetails;

        // CurrentStateDetails のうち、画面を開いているプレイヤーにだけ送る項目の名前
        // The names of the items in CurrentStateDetails that go only to players who have the block's screen open
        public readonly HashSet<string> OpenScreenOnlyKeys;

        public BlockState(Dictionary<string, byte[]> currentStateDetails, HashSet<string> openScreenOnlyKeys)
        {
            CurrentStateDetails = currentStateDetails;
            OpenScreenOnlyKeys = openScreenOnlyKeys;
        }
    }
```

`Game.Block/Blocks/BlockSystem.cs` の `GetBlockState`:

```csharp
        // 画面を開いている人にだけ配る項目の名前。項目の集合はブロックの寿命中変わらないので1個だけ持ち、GetBlockState のたびに作らない(稼働中の機械の数だけ毎tick呼ばれる)
        // Names of the items delivered only to open screens; the item set never changes during the block's life, so one instance is kept instead of one per GetBlockState (called every tick per running machine)
        private readonly HashSet<string> _openScreenOnlyKeys = new();

        public BlockState GetBlockState()
        {
            var detailStates = new Dictionary<string, byte[]>();
            foreach (var component in _blockStateDetails)
            {
                foreach (var detail in component.GetBlockStateDetails())
                {
                    if (!detailStates.TryAdd(detail.Key, detail.Value))
                    {
                        Debug.LogError($"同一キーのステート詳細が既に存在します。重複キー:{detail.Key}, \nブロック:{BlockMasterElement.Name} Position:{BlockPositionInfo.OriginalPos} InstanceId:{BlockInstanceId}");
                        continue;
                    }
                    if (detail.Delivery == BlockStateDelivery.OpenScreenOnly) _openScreenOnlyKeys.Add(detail.Key);
                }
            }

            return new BlockState(detailStates, _openScreenOnlyKeys);
        }
```

（フィールド `_openScreenOnlyKeys` は、ほかのフィールドと並べてクラスの先頭側に置く。2回目以降の `Add` は既にある名前なので何も足さず、確保もしない。同じブロックの `BlockState` はどれも同じ集合のインスタンスを指す。受け取った側（`BlockStateBundleWriter.SplitByDelivery`）は読むだけで書き換えない。）

`new BlockStateDetail(`（`new(` と書いている箇所を含む）の全呼び出し側に、第3引数を足す。配り先は読み手で決める:

| 項目 | 出し手（`new BlockStateDetail(` の場所） | 配り先 |
|---|---|---|
| `MachineBlock` | `MachineBlockStateDetail.cs:45` | `OpenScreenOnly` |
| `CommonMachine` | `CommonMachineBlockStateDetail.cs:55`、`VanillaMinerProcessorComponent.cs:280`、`ElectricPumpProcessorComponent.cs:127` | `OpenScreenOnly` |
| `CommonMiner` | `VanillaMinerProcessorComponent.cs:287` | `OpenScreenOnly` |
| `Pump` | `PumpStateDetailFactory.cs:18` | `OpenScreenOnly` |
| `FluidMachineInventory` | `VanillaMachineFluidInventoryComponent.cs:195`、`VanillaElectricGeneratorComponent.cs:176`、`PumpFluidOutputComponent.cs:141`、`TrainPlatformFluidContainerComponent.cs:173` | `OpenScreenOnly` |
| `PowerGenerator` | `VanillaElectricGeneratorComponent.cs:169`、`FuelGearGeneratorComponent.cs`（Task 9 で書いた `GetBlockStateDetails`） | `OpenScreenOnly` |
| `ElectricWire` | `ElectricWireConnectorComponent.cs:147` | `Everyone` |
| `GearChainPole` | `GearChainPoleComponent.cs`（Task 9 で書いた `GetBlockStateDetails`） | `Everyone` |
| `RailBridgePier` | `RailComponentStateDetailComponent.cs:42` | `Everyone` |
| `RocketLaunchPad` | `RocketLaunchPadStateDetail.cs:38` | `Everyone` |
| `SpaceElevatorBase` | `SpaceElevatorClimberComponent.cs:167` | `Everyone` |
| `TrainStationName` | `TrainStationNameStateDetail.cs:24` | `Everyone` |
| `TrainPlatformTransfer` | `TrainPlatformTransferStateDetail.cs:24` | `Everyone` |
| `CleanRoomOperability` | `CleanRoomOperabilityStateDetail.cs:26` | `Everyone` |
| `ElectricToGearGenerator` | `ElectricToGearGeneratorComponent.cs`（Task 9） | `Everyone` |
| `GearToElectricGenerator` | `GearToElectricGeneratorComponent.cs`（Task 9） | `Everyone` |

書き方の例（`MachineBlockStateDetail.cs:45`）:

```csharp
            return new BlockStateDetail(BlockStateDetailKey, MessagePackSerializer.Serialize(stateDetail), BlockStateDelivery.OpenScreenOnly);
```

同じ項目名を出す出し手どうしで配り先が食い違わないこと（上の表のとおり、`CommonMachine` の3か所・`FluidMachineInventory` の4か所・`PowerGenerator` の2か所は全部 `OpenScreenOnly`）。`grep -rn "new BlockStateDetail(\|new(.*StateDetailKey" moorestech_server/Assets/Scripts --include=*.cs` と `uloop compile` のエラーで、表に無い呼び出し側（テストを含む）が見つかったら: 本番コードなら、その項目のクライアントの読み手を `grep -rn "<項目のキー定数>" moorestech_client/Assets/Scripts --include=*.cs` で調べ、`Client.Ui.State` のモデルだけなら `OpenScreenOnly` でなく **`Everyone`** にして（対象を増やすのはこのPRの範囲外）報告に書く。テストなら `BlockStateDelivery.Everyone` を足す。

`new BlockState(` の呼び出し側（本番は `BlockSystem.cs:68` だけ。テストに11か所）には、第2引数 `new HashSet<string>()` を足す。Task 11 で書いた `BlockStatePerKeyDiffTest` の `State(...)` と「項目が消えたら」のテストも同じく直す。

- [ ] **Step 2: 購読者が居るかを確保なしで問えるようにし、切断したプレイヤーの購読を消す**

`IInventorySubscriptionStore.GetSubscribers` は呼ぶたびに `ToList()` で確保し、キーの文字列（`$"{x},{y},{z}"`）も作る。画面用の項目が変わるたびに呼ぶと、誰も画面を開いていなくても稼働中の機械の数だけ毎tick確保が増える。座標ごとの購読者数を別に持ち、確保なしで問えるメンバーを足す。

`Game.PlayerInventory.Interface/Subscription/IInventorySubscriptionStore.cs` に足す（`using UnityEngine;` を足す）:

```csharp
        // その座標のブロックインベントリを購読しているプレイヤーが1人でも居るか。確保しない(毎tick・ブロックごとに呼ばれるため)
        // Whether anyone subscribes to the block inventory at the position; allocation-free, as it is asked per block every tick
        bool HasBlockSubscribers(Vector3Int position);

        // そのプレイヤーの購読を全部消す(切断時)
        // Removes every subscription of the player (on disconnect)
        void UnsubscribeAll(int playerId);
```

`Game.PlayerInventory/InventorySubscriptionStore.cs`: フィールドを足し、`Subscribe`・`Unsubscribe` で数え、`HasBlockSubscribers` を実装する（`using UnityEngine;` を足す）:

```csharp
        // ブロックの座標ごとの購読者数。HasBlockSubscribers が文字列のキーを作らずに答えるための索引
        // Subscriber count per block position; the index that lets HasBlockSubscribers answer without building a string key
        private readonly Dictionary<Vector3Int, int> _blockSubscriberCounts = new();
```

```csharp
        public void Subscribe(int playerId, ISubInventoryIdentifier identifier)
        {
            if (!_playerSubscriptions.ContainsKey(playerId)) _playerSubscriptions[playerId] = new HashSet<ISubInventoryIdentifier>();
            _playerSubscriptions[playerId].Add(identifier);

            var key = CreateKey(identifier);
            if (!_inventorySubscribers.ContainsKey(key)) _inventorySubscribers[key] = new HashSet<int>();

            // 新しく購読者になったときだけ、座標ごとの数を増やす
            // Count the position only when the player newly became a subscriber
            if (!_inventorySubscribers[key].Add(playerId)) return;
            if (identifier is not BlockInventorySubInventoryIdentifier blockIdentifier) return;
            _blockSubscriberCounts.TryGetValue(blockIdentifier.Position, out var count);
            _blockSubscriberCounts[blockIdentifier.Position] = count + 1;
        }

        public void Unsubscribe(int playerId, ISubInventoryIdentifier identifier)
        {
            if (!_playerSubscriptions.TryGetValue(playerId, out var subscriptions)) return;
            if (!subscriptions.Remove(identifier)) return;

            var key = CreateKey(identifier);
            if (!_inventorySubscribers.TryGetValue(key, out var subscribers)) return;
            var removed = subscribers.Remove(playerId);
            if (subscribers.Count == 0) _inventorySubscribers.Remove(key);

            // 実際に購読者から外れたときだけ、座標ごとの数を減らす
            // Decrease the position's count only when the player was actually removed
            if (!removed || identifier is not BlockInventorySubInventoryIdentifier blockIdentifier) return;
            var count = _blockSubscriberCounts[blockIdentifier.Position] - 1;
            if (count == 0) _blockSubscriberCounts.Remove(blockIdentifier.Position);
            else _blockSubscriberCounts[blockIdentifier.Position] = count;
        }

        public bool HasBlockSubscribers(Vector3Int position)
        {
            return _blockSubscriberCounts.ContainsKey(position);
        }

        public void UnsubscribeAll(int playerId)
        {
            // silent-ok: 何も購読していないプレイヤーの切断は消すものが無い / OpenScreenBlockStateDeliveryTest の切断のテスト
            if (!_playerSubscriptions.TryGetValue(playerId, out var subscriptions)) return;

            // Unsubscribe が集合を書き換えるので、写しを回す
            // Iterate a copy, because Unsubscribe mutates the set
            foreach (var identifier in new List<ISubInventoryIdentifier>(subscriptions)) Unsubscribe(playerId, identifier);
            _playerSubscriptions.Remove(playerId);
        }
```

（`Subscribe`・`Unsubscribe` は、今の本体（`InventorySubscriptionStore.cs:36-58`・`:59-82`）と同じ流れに、座標ごとの購読者数の更新を足した形。今の本体にある日本語・英語のコメントは、対応する行の上にそのまま残す。`IInventorySubscriptionStore` をテスト用に実装している偽物が `uloop compile` で見つかったら、`HasBlockSubscribers` を「その座標の `GetSubscribers` が空でないか」、`UnsubscribeAll` を「何もしない」で実装する。）

画面を開いたまま切断したプレイヤーの購読は、今は誰も消していない（`PlayerConnectionBinding.Unregister` は `EventProtocolProvider` と `PlayerConnectionRegistry` だけを解除する）。今まではインベントリが変わったときにだけ購読者を引いていたが、この計画の後は、その座標の機械が動くたびに毎tick、画面用の状態の直列化と購読者の列挙が走り続けてしまう。切断の通知（`PlayerConnectionRegistry.OnPlayerDisconnected`。切断の確定は tick 末尾の `ConnectionDisconnectEntry.Process` → `PlayerConnectionBinding.Unregister` → `PlayerConnectionRegistry.Unregister` で発火する。今は本番の購読者が居ない）を購読して、そのプレイヤーの購読を消す。

`moorestech_server/Assets/Scripts/Server.Boot/Loop/PlayerSubscriptionCleanup/DisconnectedPlayerSubscriptionCleaner.cs`:

```csharp
using Game.Context;
using Game.PlayerConnection;
using Game.PlayerInventory.Interface.Subscription;
using UniRx;

namespace Server.Boot.Loop.PlayerSubscriptionCleanup
{
    // 切断したプレイヤーのインベントリ購読を消す。消さないと、開いたまま切断したブロックの画面用の状態が、送り先の居ないまま毎tick作られ続ける
    // Removes a disconnected player's inventory subscriptions; otherwise the open-screen state of a block left open at disconnect keeps being built every tick for nobody
    public sealed class DisconnectedPlayerSubscriptionCleaner : IBootInitializable
    {
        private readonly PlayerConnectionRegistry _playerConnectionRegistry;
        private readonly IInventorySubscriptionStore _inventorySubscriptionStore;

        public DisconnectedPlayerSubscriptionCleaner(PlayerConnectionRegistry playerConnectionRegistry, IInventorySubscriptionStore inventorySubscriptionStore)
        {
            _playerConnectionRegistry = playerConnectionRegistry;
            _inventorySubscriptionStore = inventorySubscriptionStore;
        }

        public void Load()
        {
            _playerConnectionRegistry.OnPlayerDisconnected.Subscribe(_inventorySubscriptionStore.UnsubscribeAll);
        }
    }
}
```

`Server.Boot/Composition/SaveAndEventServiceRegistration.cs` の `services.AddSingleton<UnifiedInventoryEventPacket>();`（144 行）の次の行に足す（イベントパケットと同じく、`IBootInitializable` として起動時に `Load()` が呼ばれる。`using Server.Boot.Loop.PlayerSubscriptionCleanup;` を足す）:

```csharp
            services.AddSingleton<DisconnectedPlayerSubscriptionCleaner>();
```

起動時に `Load()` が呼ばれていること（`OnPlayerDisconnected` に購読者が付いていること）は、Step 9 の切断のテストが確かめる。呼ばれていない場合は、`ChangeBlockStateEventPacket` の `Load()` が呼ばれる仕組み（`AddInitializableForwarding`）に、このクラスの登録が乗っているかを見直す。

切断の通知がどのスレッドで発火するかは、`PlayerConnectionRegistry.Unregister` の呼び手を全部たどって確かめてある。呼ぶのは `PlayerConnectionBinding.Unregister` だけで、その呼び手は3つ、どれも tick 末尾の入力適用（`WorldMutationTickEndUpdater.Update` → `TickEndPacketQueue.ProcessFrozenPackets` → `ITickEndPacketEntry.Process`）の中、つまり tick スレッドで走る:

| 経路 | 走る場所 |
|---|---|
| `ConnectionDisconnectEntry.Process`（実接続の切断） | 受信スレッドは `ConnectionDisconnectEntry.Schedule` でキューへ積むだけ（`UserPacketHandler.cs:105`）。`Process` は tick 末尾 |
| `PlayerConnectionBinding.TryBind` の失敗経路 | `InitialHandshakeProtocol` → `InitialHandshakeBinding` の中。パケットの処理は `ReceiveQueueProcessor` の `ReceivedPacketEntry.Process`（tick 末尾）。再生では `ReplayConnectionContexts.ContextFor` ← `ReplayRecordedPacketEntry.Process`（同じキュー）と、再生開始時の `ReplayConnectionContexts` のコンストラクタ（再生のループと同じスレッド） |
| `ReplayConnectionContexts.Disconnect`（再生の切断） | `ReplayDisconnectEntry.Process`（同じキュー。再生は `SnapshotReplayer` のループが `GameUpdater.Update()` を呼ぶスレッド） |

したがって購読の掃除も tick スレッドで走り、ロックを持たない購読ストアをそのまま触ってよい。`moorestech_server/Assets/Scripts/Game.PlayerConnection/PlayerConnectionRegistry.cs` の `Unregister` の中のコメント4行（「Unregister は接続ごとの受信スレッドから並行で呼ばれ…」）は今の実態と合っていないので、次の2行に書き換える（ロックと処理は変えない。`IsConnected`・`ConnectedPlayerIds` は別スレッドからも読まれうるのでロックは残す）:

```csharp
                // 集合の更新と切断通知を1ロックで行う。Unregister は tick 末尾の入力適用(ITickEndPacketEntry.Process)からだけ呼ばれ、切断の購読者(購読の掃除など)は tick スレッドで動く
                // Update the set and fire the disconnect notification under one lock; Unregister is called only from tick-end input application (ITickEndPacketEntry.Process), so disconnect subscribers (e.g. subscription cleanup) run on the tick thread
```

（コメントはロックの中の先頭、`if (_connectedPlayerIds.Remove(playerId))` の上の既存の2行コメントの前に置く。）

- [ ] **Step 3: 配り先の振り分けを1か所に書く**

`Server.Event/EventReceive/BlockState/BlockStateBundleWriter.cs` に足す（`using Game.Block.Interface.State;` を足す。台帳 `BlockStateChangeLedger` は Task 11 の形のまま変えない）:

```csharp
        // 状態の全項目を items へ写す(呼び手の使い回しのリスト)
        // Copies every item of the state into items (the caller's reused list)
        public static void CollectAll(BlockState state, List<KeyValuePair<string, byte[]>> items)
        {
            items.Clear();
            foreach (var detail in state.CurrentStateDetails) items.Add(detail);
        }

        // items を、全員向け(everyone)と画面を開いた人向け(openScreen)へ振り分ける(どちらも呼び手の使い回しのリスト。無い側は空のまま)。配り先は状態を出した側の宣言(state.OpenScreenOnlyKeys)で決まる
        // Splits items into everyone and openScreen (both the caller's reused lists; a side without items stays empty); the target comes from the reporter's declaration (state.OpenScreenOnlyKeys)
        public static void SplitByDelivery(List<KeyValuePair<string, byte[]>> items, BlockState state, List<KeyValuePair<string, byte[]>> everyone, List<KeyValuePair<string, byte[]>> openScreen)
        {
            everyone.Clear();
            openScreen.Clear();
            foreach (var item in items)
            {
                if (state.OpenScreenOnlyKeys.Contains(item.Key)) openScreen.Add(item);
                else everyone.Add(item);
            }
        }
```

- [ ] **Step 4: 画面を開いた人向けの送信待ちを書く**

`moorestech_server/Assets/Scripts/Server.Event/EventReceive/BlockState/OpenScreenBlockStateQueue.cs`:

```csharp
using System.Collections.Generic;
using Game.Context;
using Game.PlayerInventory.Interface.Subscription;
using UnityEngine;

namespace Server.Event.EventReceive
{
    // 画面を開いているプレイヤーにだけ送るブロック状態を、tick末尾まで溜める。宛先は送る時点の購読者で決める
    // Holds, until the tick end, the block states that go only to players who have the block's screen open; recipients are the subscribers at send time
    internal sealed class OpenScreenBlockStateQueue
    {
        private readonly IInventorySubscriptionStore _inventorySubscriptionStore;

        // 開いている間の変化(発生順)と、開いた時点の現在値の要求
        // Changes while open (in order of occurrence) and requests for the current value at open time
        private readonly List<(Vector3Int pos, byte[] payload)> _pendingChanges = new();
        private readonly List<(int playerId, Vector3Int pos)> _pendingCurrentValueRequests = new();
        private readonly Dictionary<int, List<(Vector3Int pos, byte[] payload)>> _statesByPlayer = new();
        private readonly List<KeyValuePair<string, byte[]>> _allItems = new();
        private readonly List<KeyValuePair<string, byte[]>> _everyoneItems = new();
        private readonly List<KeyValuePair<string, byte[]>> _openScreenItems = new();

        public OpenScreenBlockStateQueue(IInventorySubscriptionStore inventorySubscriptionStore)
        {
            _inventorySubscriptionStore = inventorySubscriptionStore;
        }

        public void QueueChanges(Vector3Int pos, byte[] payload)
        {
            _pendingChanges.Add((pos, payload));
        }

        public void QueueCurrentValueRequest(int playerId, Vector3Int pos)
        {
            _pendingCurrentValueRequests.Add((playerId, pos));
        }

        public void Forget(Vector3Int pos)
        {
            _pendingChanges.RemoveAll(pending => pending.pos == pos);
            _pendingCurrentValueRequests.RemoveAll(request => request.pos == pos);
        }

        // tick末尾に、プレイヤーごとの束にして送る。変化を先に、開いた時点の現在値(tick末尾の最新)を後に並べる
        // At the tick end, sends one bundle per player: changes first, then the open-time current values (the newest at the tick end)
        public void Flush(EventProtocolProvider eventProtocolProvider, string eventTag)
        {
            if (_pendingChanges.Count == 0 && _pendingCurrentValueRequests.Count == 0) return;

            // 変わった時点でなく、送る今の時点で購読している人へ送る(変わった後に閉じた人へは送らない)
            // Recipients are those subscribed now at send time, not at change time (nothing goes to a player who closed after the change)
            foreach (var (pos, payload) in _pendingChanges)
            {
                foreach (var playerId in SubscribersOf(pos)) StatesOf(playerId).Add((pos, payload));
            }
            foreach (var (playerId, pos) in _pendingCurrentValueRequests) AddCurrentValue(playerId, pos);
            _pendingChanges.Clear();
            _pendingCurrentValueRequests.Clear();

            foreach (var (playerId, states) in _statesByPlayer)
            {
                if (states.Count == 0) continue;
                eventProtocolProvider.AddEvent(playerId, eventTag, BlockStateBundleWriter.BuildBundle(states));
                states.Clear();
            }

            #region Internal

            List<int> SubscribersOf(Vector3Int pos)
            {
                return _inventorySubscriptionStore.GetSubscribers(new BlockInventorySubInventoryIdentifier(pos));
            }

            List<(Vector3Int pos, byte[] payload)> StatesOf(int playerId)
            {
                if (_statesByPlayer.TryGetValue(playerId, out var states)) return states;
                states = new List<(Vector3Int pos, byte[] payload)>();
                _statesByPlayer[playerId] = states;
                return states;
            }

            void AddCurrentValue(int playerId, Vector3Int pos)
            {
                // 開いた合図の後、同じtickのうちに閉じた人には送らない
                // Nothing goes to a player who closed again within the same tick after the open cue
                if (!SubscribersOf(pos).Contains(playerId))
                {
                    Debug.Log($"[BlockState] player {playerId} が座標{pos}の画面を既に閉じているため、開いた時点の状態を送りませんでした");
                    return;
                }
                var blockData = ServerContext.WorldBlockDatastore.GetOriginPosBlock(pos);
                if (blockData == null)
                {
                    Debug.Log($"[BlockState] 座標{pos}にブロックが無いため、画面を開いた時点の状態を送りませんでした（player {playerId}）");
                    return;
                }

                var state = blockData.Block.GetBlockState();
                BlockStateBundleWriter.CollectAll(state, _allItems);
                BlockStateBundleWriter.SplitByDelivery(_allItems, state, _everyoneItems, _openScreenItems);
                // silent-ok: 画面用の項目を持たないブロック(チェスト等)は開いても送るものが無い / OpenScreenBlockStateDeliveryTest
                if (_openScreenItems.Count == 0) return;
                StatesOf(playerId).Add((pos, BlockStateBundleWriter.SerializeState(_openScreenItems, pos, BlockStateMessageKind.OpenScreen)));
            }

            #endregion
        }
    }
}
```

- [ ] **Step 5: `ChangeBlockStateEventPacket` を配り先で分ける**

`ChangeBlockStateEventPacket.cs`（`using Game.PlayerInventory.Interface.Subscription;` を足す）。フィールドを足し、コンストラクタ・`QueueChangedState`・`QueueStateForInitialPull`・`BroadcastPendingStates`・`ForgetPosition` を次にし、`QueueOpenScreenStateForPlayer` を足す:

```csharp
        private readonly IInventorySubscriptionStore _inventorySubscriptionStore;
        private readonly OpenScreenBlockStateQueue _openScreenQueue;
        private readonly List<KeyValuePair<string, byte[]>> _everyoneItems = new();
        private readonly List<KeyValuePair<string, byte[]>> _openScreenItems = new();
```

```csharp
        public ChangeBlockStateEventPacket(EventProtocolProvider eventProtocolProvider, IInventorySubscriptionStore inventorySubscriptionStore)
        {
            _eventProtocolProvider = eventProtocolProvider;
            _inventorySubscriptionStore = inventorySubscriptionStore;
            _openScreenQueue = new OpenScreenBlockStateQueue(inventorySubscriptionStore);
        }
```

```csharp
        // 購読経路用。前回から変わった項目だけを、全員向けと画面を開いた人向けに分けて溜める
        // Subscription path: queues only the items changed since the last time, split into broadcast and open-screen deliveries
        public void QueueChangedState((BlockState state, WorldBlockData blockData) state)
        {
            var pos = state.blockData.BlockPositionInfo.OriginalPos;
            _ledger.TakeChanges(pos, state.state, _changedItems);
            if (_changedItems.Count == 0) return;
            BlockStateBundleWriter.SplitByDelivery(_changedItems, state.state, _everyoneItems, _openScreenItems);
            if (0 < _everyoneItems.Count) _pendingStates.Add((pos, BlockStateBundleWriter.SerializeState(_everyoneItems, pos, BlockStateMessageKind.Changed)));

            // silent-ok: 誰も画面を開いていないブロックの画面用の項目は送らない(ADR 0109 の裁定そのもの)。直列化もしない / OpenScreenBlockStateDeliveryTest・OpenScreenBlockStateAllocationTest
            if (_openScreenItems.Count == 0 || !_inventorySubscriptionStore.HasBlockSubscribers(pos)) return;
            _openScreenQueue.QueueChanges(pos, BlockStateBundleWriter.SerializeState(_openScreenItems, pos, BlockStateMessageKind.OpenScreen));
        }

        // 初期pull経路専用。差分スキップをせず、全員向けの全項目を溜める(画面を開いた人向けの項目は載せない)
        // Initial-pull path only: queues every broadcast item without the diff skip (open-screen items are not carried)
        public void QueueStateForInitialPull((BlockState state, WorldBlockData blockData) state)
        {
            var pos = state.blockData.BlockPositionInfo.OriginalPos;
            BlockStateBundleWriter.CollectAll(state.state, _changedItems);
            BlockStateBundleWriter.SplitByDelivery(_changedItems, state.state, _everyoneItems, _openScreenItems);
            _ledger.Remember(pos, state.state);

            // 全員向けの項目が1つも無いブロックでも、空の全項目を送る(受け手が「全項目を受け取った」と分かるように)
            // Even a block without any broadcast item sends an empty full state, so the receiver knows it has received one
            _pendingStates.Add((pos, BlockStateBundleWriter.SerializeState(_everyoneItems, pos, BlockStateMessageKind.Full)));
        }

        // 画面を開いたプレイヤーへ、そのブロックの画面用の項目の現在値をtick末尾に1回送る
        // Sends the current values of the block's open-screen items once, at the tick end, to the player who opened its screen
        public void QueueOpenScreenStateForPlayer(int playerId, Vector3Int pos)
        {
            _openScreenQueue.QueueCurrentValueRequest(playerId, pos);
        }

        // tick末尾の通知で送る。全員向けは変化0件なら送らない。画面を開いた人向けはプレイヤーごとの束
        // Sent on the tick-end signal; the broadcast is skipped when nothing changed, and open-screen deliveries go as one bundle per player
        private void BroadcastPendingStates()
        {
            if (0 < _pendingStates.Count)
            {
                var payload = BlockStateBundleWriter.BuildBundle(_pendingStates);
                _pendingStates.Clear();
                _eventProtocolProvider.AddBroadcastEvent(EventTag, payload);
            }
            _openScreenQueue.Flush(_eventProtocolProvider, EventTag);
        }
```

```csharp
        private void ForgetPosition(Vector3Int pos)
        {
            _ledger.Forget(pos);
            _pendingStates.RemoveAll(pending => pending.pos == pos);
            _openScreenQueue.Forget(pos);
        }
```

`_ledger.Remember` は画面用の項目も含めた全項目を覚える（初回取得の時点で画面を開いている人には、開いた時点の現在値が別に届いているため、同じ値を変化として送り直さない）。`using MessagePack;` が不要になれば消す。

- [ ] **Step 6: 購読の要求から、開いた時点の現在値を予約する**

`Server.Protocol/PacketResponse/SubscribeInventoryProtocol.cs`（`using Server.Event.EventReceive;` を足す）。フィールド `private readonly ChangeBlockStateEventPacket _changeBlockStateEventPacket;` を足し、コンストラクタで `_changeBlockStateEventPacket = serviceProvider.GetService<ChangeBlockStateEventPacket>();` を代入する（`RequestBlockStateProtocol` と同じ取り方）。`GetResponse` の購読・解除の分岐を次にする:

```csharp
            if (data.IsSubscribe)
            {
                _inventorySubscriptionStore.Subscribe(requesterPlayerId, identifier);

                // ブロックの画面を開いた合図でもある。画面用のブロック状態の現在値を、このtickの末尾にこの人へ送る
                // This is also the cue that a block screen opened; the current open-screen block state goes to this player at this tick's end
                if (identifier is BlockInventorySubInventoryIdentifier blockIdentifier) _changeBlockStateEventPacket.QueueOpenScreenStateForPlayer(requesterPlayerId, blockIdentifier.Position);
            }
            else
            {
                _inventorySubscriptionStore.Unsubscribe(requesterPlayerId, identifier);
            }
```

- [ ] **Step 7: クライアントは、画面を開いているブロック宛ての画面用の項目だけを保持する**

`moorestech_client/Assets/Scripts/Client.Game/InGame/Block/State/HeldBlockState.cs`。フィールドを足す:

```csharp
        // 画面を開いている間だけ届く項目(Kind = OpenScreen)を受け取ってよいか、と、受け取った項目の名前。閉じたらこの名前の項目を保持から消す
        // Whether items that arrive only while the screen is open (Kind = OpenScreen) may be kept, and the names of those kept; they are dropped from the held state on close
        private bool _isOpenScreenStateAccepted;
        private readonly HashSet<string> _openScreenStateKeys = new();
```

`Merge` を `TryMerge` に替え（保持したら true、捨てたら false）、開閉の2メソッドを足す:

```csharp
        // 届いた項目を保持へ上書きする。画面を開いていないブロック宛ての画面用の項目は保持せず false を返す
        // Overwrites the held state with the arrived items; open-screen items addressed to a block whose screen is not open are not kept and false is returned
        public bool TryMerge(BlockStateMessagePack arrived)
        {
            if (arrived.Kind == BlockStateMessageKind.OpenScreen)
            {
                // 画面を開いていない(購読を送っていない)ブロック宛ては保持しない。閉じた後に遅れて届いた分で、次に開いた瞬間に古い値を見せないため(ユーザー裁定 2026-11-29)
                // Items addressed to a block whose screen is not open (no subscription sent) are not kept; they are late arrivals after a close, and keeping them would show a stale value on the next open
                if (!_isOpenScreenStateAccepted)
                {
                    Debug.Log($"[BlockState] 画面を開いていないブロック（{(Vector3Int)State.Position}）宛ての画面用の状態 {arrived.CurrentStateDetail.Count} 項目を捨てました（閉じた後に遅れて届いた分）");
                    return false;
                }
                foreach (var key in arrived.CurrentStateDetail.Keys) _openScreenStateKeys.Add(key);
            }

            foreach (var detail in arrived.CurrentStateDetail) State.CurrentStateDetail[detail.Key] = detail.Value;
            if (arrived.Kind == BlockStateMessageKind.Full) _reception = Reception.FullReceived;
            else if (_reception == Reception.NotReceived) _reception = Reception.ChangedItemsOnly;
            return true;
        }

        // このブロックの画面が開いた。前に残った画面用の項目が無い状態にしてから、受け取り始める
        // This block's screen opened; start accepting open-screen items from a state without any leftover
        public void BeginOpenScreen()
        {
            DropOpenScreenItems();
            _isOpenScreenStateAccepted = true;
        }

        // このブロックの画面が閉じた。受け取りをやめ、画面用の項目を保持から消す(閉じている間に古くなった値を、次に開いた瞬間に現在値として見せない)
        // This block's screen closed; stop accepting and drop the open-screen items, so a value gone stale while closed is never shown as current on the next open
        public void EndOpenScreen()
        {
            _isOpenScreenStateAccepted = false;
            DropOpenScreenItems();
        }

        private void DropOpenScreenItems()
        {
            foreach (var key in _openScreenStateKeys) State.CurrentStateDetail.Remove(key);
            _openScreenStateKeys.Clear();
        }
```

`moorestech_client/Assets/Scripts/Client.Game/InGame/Block/BlockGameObject.cs`: `ApplyBlockState` の先頭の `_heldBlockState.Merge(state);` を次にし、開閉の2メソッドを `ApplyBlockState` の後に足す:

```csharp
            if (!_heldBlockState.TryMerge(state)) return;
```

```csharp
        public void BeginOpenScreenState() => _heldBlockState.BeginOpenScreen();
        public void EndOpenScreenState() => _heldBlockState.EndOpenScreen();
```

`wc -l moorestech_client/Assets/Scripts/Client.Game/InGame/Block/BlockGameObject.cs` で 200 以下を確かめる（今 164 行。この計画での増減は数行）。

受け取りの開始・終了を、購読・解除を送る場所に結び付ける。`SubInventoryState` に直接書くとテストできないので、小さなクラスに出す。

`moorestech_client/Assets/Scripts/Client.Game/InGame/Block/State/OpenScreenBlockStateGate.cs`:

```csharp
using Client.Game.InGame.UI.UIState.State.SubInventory;
using UnityEngine;

namespace Client.Game.InGame.Block
{
    // ブロックの画面用の状態を「今どのブロックが受け取ってよいか」を持つ。購読を送る場所で Open、解除を送る場所で Close を呼ぶ
    // Tracks which block may currently accept open-screen block state; Open is called where the subscription is sent, Close where the unsubscription is sent
    public sealed class OpenScreenBlockStateGate
    {
        private BlockGameObject _openBlock;

        public void Open(BlockGameObjectDataStore blockGameObjectDataStore, ISubInventorySource source)
        {
            Close();

            // silent-ok: 列車など、ブロックでない発生元には画面用のブロック状態が無い / 列車の画面の録画シナリオ
            if (source is not BlockSubInventorySource blockSource) return;
            if (!blockGameObjectDataStore.TryGetBlockGameObject(blockSource.BlockPosition, out var block))
            {
                Debug.LogWarning($"[BlockState] 座標{blockSource.BlockPosition}にブロックの表示物が無いため、画面用の状態を受け取れません");
                return;
            }
            _openBlock = block;
            block.BeginOpenScreenState();
        }

        public void Close()
        {
            // 撤去済みの個体はUnityのnull判定で外れる(消す対象の保持ごと無くなっている)
            // A destroyed instance drops out through Unity's null check (its held state is gone with it)
            if (_openBlock != null) _openBlock.EndOpenScreenState();
            _openBlock = null;
        }
    }
}
```

`moorestech_client/Assets/Scripts/Client.Game/InGame/UI/UIState/State/SubInventoryState.cs`（`using Client.Game.InGame.Block;` と `using Client.Game.InGame.Context;` が無ければ足す）。フィールドを足す:

```csharp
        private readonly OpenScreenBlockStateGate _openScreenBlockStateGate = new();
```

`OnEnter` の購読の送信（129 行）の**直前**に足す（購読より先に受け取り可にする。サーバーの返答は購読の送信より後にしか来ない）:

```csharp
            // 購読を送るのと同じ場所で、このブロックが画面用の状態を受け取り始める(インベントリの応答を待たない。現在値の束が先に届くことがある)
            // The block starts accepting open-screen state right where the subscription is sent (not waiting for the inventory response; the current-value bundle may arrive first)
            _openScreenBlockStateGate.Open(ClientDIContext.BlockGameObjectDataStore, CurrentSubInventorySource);
```

`OnExit` の解除の送信（160 行）の直後に足す:

```csharp
            _openScreenBlockStateGate.Close();
```

`OpenBlockDetailTracker` は変えない（受け取りの開始点を2つ持たない）。画面を開いている最中にブロックが撤去された場合は、サーバーが購読者へ `Remove` を送り（`BlockInventoryUpdateService.OnBlockRemove`）、クライアントは `_shouldClose` を立てて次のフレームに画面を閉じる（`SubInventoryState.cs:72-78` → `GetNextUpdate` → `OnExit`）ので、解除が送られ `Close` が呼ばれる。同じ座標に別のブロックが置き直されても、その新しい表示物は受け取り中でないので、解除が届く前にサーバーが送った分は捨てられる。

`Client.Tests/Block/BlockGameObjectStateMergeTest.cs` に1件足す:

```csharp
        [Test]
        public void 一度も開いていないブロック宛ての画面用の項目は捨てる()
        {
            Apply(Message(BlockStateMessageKind.Full, ("WireItem", 1)));
            var callsBefore = _processor.Calls;

            Apply(Message(BlockStateMessageKind.OpenScreen, ("MachineItem", 7)));

            Assert.IsNull(_block.GetStateDetail<byte[]>("MachineItem"));
            Assert.AreEqual(callsBefore, _processor.Calls, "discarded items notify nobody");
        }
```

`moorestech_client/Assets/Scripts/Client.Tests/Block/OpenScreenBlockStateGateTest.cs`（実際の順序: 購読の送信 → 現在値の束 → インベントリの応答。受け取りの開始がインベントリの応答に依存していないことを確かめる）:

```csharp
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

            Apply(BlockStateMessageKind.OpenScreen, "MachineItem", 8);
            Assert.IsFalse(Holds("MachineItem"), "nothing is accepted while a non-block source is open");
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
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
```

（`NonBlockSubInventorySource` が使う型の `using` は `ISubInventorySource.cs` と同じ4行（`Client.Game.InGame.Interact`・`Client.Game.InGame.UI.Inventory`・`Client.Network.API`・`Server.Util.MessagePack`）で、上のコードに入れてある。`LogAssert.NoUnexpectedReceived()` の前に `Debug.Log`（警告でない通常のログ。受け取り中でないブロック宛てを捨てた記録）が出るのは失敗にならない。`BlockSubInventorySource` のコンストラクタは `(BlockGameObjectDataStore blockGameObjectDataStore, Vector3Int originalPos)`、座標は `BlockPosition`。「素早く開き直す」場合、1回目の購読と解除が同じ tick に処理されればサーバーは1回目の現在値を送らず（Step 4 の「同じtickのうちに閉じた人には送らない」）、別の tick なら送る。どちらでも、開き直した後に届く画面用の項目は「サーバーが送った時点の現在値」で、閉じている間に古くなった値ではない。）

- [ ] **Step 8: 中身が空の `CommonMachineBlockStateChangeProcessor` を消す**

このクラスは `switch` の中身が空で、`CommonMachine` の項目が無い状態を受け取ると `Debug.LogError` を出す。`CommonMachine` は全員向けの束に載らなくなるので、電線の状態などが届くたびにエラーログが出てしまう。読み手としての働きは無いので消す。

```bash
git rm moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/CommonMachineBlockStateChangeProcessor.cs moorestech_client/Assets/Scripts/Client.Game/InGame/BlockSystem/StateProcessor/CommonMachineBlockStateChangeProcessor.cs.meta
```

- `Client.Game/InGame/Context/BlockGameObjectPrefabContainer.cs`: 131〜133 行（コメント2行と `if (IsCommonMachine(blockType)) block.gameObject.AddComponent<CommonMachineBlockStateChangeProcessor>();`）と、ローカル関数 `IsCommonMachine`（146〜153 行）を消す。`var blockType = blockMasterElement.BlockType;`（130 行）がほかで使われていなければそれも消す。
- `Client.Starter/Registration/MainGameModelRegistration.cs`: `builder.RegisterEntryPoint<CommonMachineBlockStateChangeProcessor>();`（111 行）を消す。直前のコメント2行（「presenterと索引cacheを登録」）は、次の `WorldDataHandler` 以降の登録の見出しとして残す。

- [ ] **Step 9: 配り先のテストを書く**

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/BlockState/OpenScreenBlockStateDeliveryTest.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Core.Update;
using Game.Block.Interface;
using Game.Block.Interface.State;
using Game.Context;
using Game.World.Interface.DataStore;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive;
using Server.Protocol;
using Server.Protocol.PacketResponse;
using Server.Util.MessagePack;
using Tests.Module.TestMod;
using UnityEngine;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    // 機械の進捗などの画面用のブロック状態が、その画面を開いているプレイヤーにだけ届くことを確かめる(ADR 0109)
    // Verifies open-screen block states such as machine progress reach only the players who have that screen open (ADR 0109)
    public class OpenScreenBlockStateDeliveryTest
    {
        private const int OpenPlayerId = 1;
        private const int OtherPlayerId = 2;
        // Pos はシャフト(自分では状態を出さないので、テストが作った項目だけで検証できる)、MachinePos は本物の機械
        // Pos holds a shaft (it reports no state, so hand-made items are checked in isolation); MachinePos holds a real machine
        private static readonly Vector3Int Pos = new(3, 0, 3);
        private static readonly Vector3Int MachinePos = new(8, 0, 3);
        private const string MachineKey = MachineBlockStateDetail.BlockStateDetailKey;
        private const string CommonKey = CommonMachineBlockStateDetail.BlockStateDetailKey;

        private PacketResponseCreator _packetResponse;
        private ChangeBlockStateEventPacket _packet;
        private CapturedEventSink _open;
        private CapturedEventSink _other;
        private WorldBlockData _blockData;

        [SetUp]
        public void SetUp()
        {
            var (packetResponse, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _packetResponse = packetResponse;
            ServerContext.WorldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.Shaft, Pos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            ServerContext.WorldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.MachineId, MachinePos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            _open = EventTestUtil.RegisterCaptureSink(serviceProvider, OpenPlayerId);
            _other = EventTestUtil.RegisterCaptureSink(serviceProvider, OtherPlayerId);
            GameUpdater.UpdateOneTick();
            _open.TakeAll();
            _other.TakeAll();
            _packet = serviceProvider.GetService<ChangeBlockStateEventPacket>();
            _blockData = ServerContext.WorldBlockDatastore.GetOriginPosBlock(Pos);
        }

        private void SetScreenOpen(int playerId, Vector3Int pos, bool isOpen)
        {
            var identifier = InventoryIdentifierMessagePack.CreateBlockMessage(pos);
            var payload = MessagePackSerializer.Serialize(new SubscribeInventoryProtocol.SubscribeInventoryRequestMessagePack(identifier, isOpen));
            _packetResponse.GetPacketResponse(payload, Tests.Util.PlayerIdentity.BoundPacketContext.Bind(playerId));
        }

        // 全員向けの項目1つ(Wire)と、出し手が画面用と宣言した項目1つ(MachineBlock)を持つ状態
        // A state with one broadcast item (Wire) and one item its reporter declared open-screen-only (MachineBlock)
        private static BlockState State(byte wire, byte machine)
        {
            return new BlockState(new Dictionary<string, byte[]> { ["Wire"] = new[] { wire }, [MachineKey] = new[] { machine } }, new HashSet<string> { MachineKey });
        }

        private static List<BlockStateMessagePack> StatesOf(CapturedEventSink sink)
        {
            return EventTestUtil.ExtractBlockStates(sink.TakeAll());
        }

        [Test]
        public void 誰も開いていないブロックの画面用の項目は誰にも届かない()
        {
            _packet.QueueChangedState((State(1, 1), _blockData));
            EventTestUtil.CommitBlockStates();

            var states = StatesOf(_other);
            Assert.AreEqual(1, states.Count);
            CollectionAssert.AreEquivalent(new[] { "Wire" }, states[0].CurrentStateDetail.Keys);

            // 画面用の項目だけが変わったtickは、全員向けの束を送らない
            // A tick where only the open-screen item changed sends no broadcast bundle
            _packet.QueueChangedState((State(1, 2), _blockData));
            EventTestUtil.CommitBlockStates();
            Assert.AreEqual(0, StatesOf(_other).Count);
        }

        [Test]
        public void 開いた時点で画面用の項目の現在値がその人にだけ1回届く()
        {
            SetScreenOpen(OpenPlayerId, MachinePos, true);
            EventTestUtil.CommitBlockStates();

            // 本物の機械の状態から、出し手が画面用と宣言した項目(機械の進捗と共通の状態)だけが届く
            // From the real machine state, only the items their reporters declared open-screen-only (machine progress and the common state) arrive
            var states = StatesOf(_open);
            Assert.AreEqual(1, states.Count);
            Assert.AreEqual(BlockStateMessageKind.OpenScreen, states[0].Kind);
            Assert.IsTrue(states[0].CurrentStateDetail.ContainsKey(MachineKey));
            Assert.IsTrue(states[0].CurrentStateDetail.ContainsKey(CommonKey));
            var openScreenOnlyKeys = ServerContext.WorldBlockDatastore.GetOriginPosBlock(MachinePos).Block.GetBlockState().OpenScreenOnlyKeys;
            Assert.IsTrue(states[0].CurrentStateDetail.Keys.All(openScreenOnlyKeys.Contains));
            Assert.AreEqual(0, StatesOf(_other).Count, "other players get nothing");

            // 次のtickに変化が無ければ何も届かない
            // Nothing arrives on the next tick without a change
            EventTestUtil.CommitBlockStates();
            Assert.AreEqual(0, StatesOf(_open).Count);
        }

        [Test]
        public void 開いている間は変わった画面用の項目がその人にだけ届き閉じると届かない()
        {
            // シャフトは画面用の項目を持たないので、開いた時点では何も届かない
            // A shaft has no open-screen item, so nothing arrives at open time
            SetScreenOpen(OpenPlayerId, Pos, true);
            EventTestUtil.CommitBlockStates();
            Assert.AreEqual(0, StatesOf(_open).Count);

            _packet.QueueChangedState((State(1, 5), _blockData));
            EventTestUtil.CommitBlockStates();
            var opened = StatesOf(_open);
            CollectionAssert.AreEqual(new byte[] { 5 }, EventTestUtil.MergeBlockStates(opened, Pos)[MachineKey]);
            Assert.IsTrue(opened.Any(state => state.Kind == BlockStateMessageKind.OpenScreen), "sent as an open-screen state");
            Assert.IsFalse(StatesOf(_other).Any(state => state.CurrentStateDetail.ContainsKey(MachineKey)), "the open-screen item never reaches other players");

            SetScreenOpen(OpenPlayerId, Pos, false);
            _packet.QueueChangedState((State(1, 6), _blockData));
            EventTestUtil.CommitBlockStates();
            Assert.IsFalse(StatesOf(_open).Any(state => state.CurrentStateDetail.ContainsKey(MachineKey)), "nothing after the screen closed");
        }

        [Test]
        public void 変わった後tick末尾までに閉じた人には送らない()
        {
            SetScreenOpen(OpenPlayerId, Pos, true);
            EventTestUtil.CommitBlockStates();
            _open.TakeAll();

            // 変わった時点では開いているが、束を送る前に閉じる
            // Open at change time, but closed before the bundle goes out
            _packet.QueueChangedState((State(1, 5), _blockData));
            SetScreenOpen(OpenPlayerId, Pos, false);
            EventTestUtil.CommitBlockStates();

            Assert.IsFalse(StatesOf(_open).Any(state => state.CurrentStateDetail.ContainsKey(MachineKey)));
        }

        [Test]
        public void 開いた合図の直後に閉じた人には開いた時点の現在値を送らない()
        {
            SetScreenOpen(OpenPlayerId, MachinePos, true);
            SetScreenOpen(OpenPlayerId, MachinePos, false);
            EventTestUtil.CommitBlockStates();

            Assert.AreEqual(0, StatesOf(_open).Count);
        }
    }
}
```

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/BlockState/OpenScreenBlockStateLifecycleTest.cs`（上のファイルが200行を超えないよう、切断・初回取得・撤去と、配り先の集合のテストを分ける。名前空間は親と同じ）:

```csharp
using System;
using System.Collections.Generic;
using Core.Update;
using Game.Block.Interface;
using Game.Block.Interface.State;
using Game.Context;
using Game.PlayerConnection;
using Game.PlayerInventory.Interface.Subscription;
using Game.World.Interface.DataStore;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive;
using Server.Protocol;
using Server.Protocol.PacketResponse;
using Server.Util.MessagePack;
using Tests.Module.TestMod;
using UnityEngine;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    // 画面用のブロック状態の配信の、接続・ブロックの寿命にまたがる場面(切断・初回取得・撤去)と、配り先の集合の持ち方を確かめる(ADR 0109)
    // Verifies open-screen block-state delivery across connection and block lifetimes (disconnect, initial pull, removal) and how the delivery set is held (ADR 0109)
    public class OpenScreenBlockStateLifecycleTest
    {
        private const int OpenPlayerId = 1;
        private const int OtherPlayerId = 2;
        private static readonly Vector3Int Pos = new(3, 0, 3);
        private static readonly Vector3Int MachinePos = new(8, 0, 3);
        private const string MachineKey = MachineBlockStateDetail.BlockStateDetailKey;

        private ServiceProvider _serviceProvider;
        private PacketResponseCreator _packetResponse;
        private ChangeBlockStateEventPacket _packet;
        private CapturedEventSink _open;
        private CapturedEventSink _other;
        private WorldBlockData _blockData;

        [SetUp]
        public void SetUp()
        {
            var (packetResponse, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _packetResponse = packetResponse;
            _serviceProvider = serviceProvider;
            ServerContext.WorldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.Shaft, Pos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            ServerContext.WorldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.MachineId, MachinePos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            _open = EventTestUtil.RegisterCaptureSink(serviceProvider, OpenPlayerId);
            _other = EventTestUtil.RegisterCaptureSink(serviceProvider, OtherPlayerId);
            GameUpdater.UpdateOneTick();
            _open.TakeAll();
            _other.TakeAll();
            _packet = serviceProvider.GetService<ChangeBlockStateEventPacket>();
            _blockData = ServerContext.WorldBlockDatastore.GetOriginPosBlock(Pos);
        }

        private void SetScreenOpen(int playerId, Vector3Int pos, bool isOpen)
        {
            var identifier = InventoryIdentifierMessagePack.CreateBlockMessage(pos);
            var payload = MessagePackSerializer.Serialize(new SubscribeInventoryProtocol.SubscribeInventoryRequestMessagePack(identifier, isOpen));
            _packetResponse.GetPacketResponse(payload, Tests.Util.PlayerIdentity.BoundPacketContext.Bind(playerId));
        }

        private static BlockState State(byte wire, byte machine)
        {
            return new BlockState(new Dictionary<string, byte[]> { ["Wire"] = new[] { wire }, [MachineKey] = new[] { machine } }, new HashSet<string> { MachineKey });
        }

        private static List<BlockStateMessagePack> StatesOf(CapturedEventSink sink)
        {
            return EventTestUtil.ExtractBlockStates(sink.TakeAll());
        }

        [Test]
        public void 同じブロックの状態は毎回同じ配り先の集合を持つ()
        {
            // BlockSystem は配り先の集合を1個だけ持つ。GetBlockState のたびに作ると、稼働中の機械の数だけ毎tick確保する
            // BlockSystem keeps a single delivery set; building one per GetBlockState would allocate every tick per running machine
            var block = ServerContext.WorldBlockDatastore.GetOriginPosBlock(MachinePos).Block;
            var first = block.GetBlockState();
            var second = block.GetBlockState();

            Assert.AreSame(first.OpenScreenOnlyKeys, second.OpenScreenOnlyKeys);
            Assert.IsTrue(first.OpenScreenOnlyKeys.Contains(MachineKey));
            Assert.AreEqual(first.OpenScreenOnlyKeys.Count, second.OpenScreenOnlyKeys.Count);
        }

        [Test]
        public void 画面を開いたまま切断したプレイヤーの購読は消える()
        {
            var subscriptions = _serviceProvider.GetService<IInventorySubscriptionStore>();
            var connections = _serviceProvider.GetService<PlayerConnectionRegistry>();
            connections.Register(OpenPlayerId);
            SetScreenOpen(OpenPlayerId, Pos, true);
            Assert.IsTrue(subscriptions.HasBlockSubscribers(Pos));

            // 切断の確定(本番は tick 末尾の ConnectionDisconnectEntry → PlayerConnectionBinding.Unregister)
            // The disconnect being finalized (in production: ConnectionDisconnectEntry at the tick end → PlayerConnectionBinding.Unregister)
            connections.Unregister(OpenPlayerId);

            Assert.IsFalse(subscriptions.HasBlockSubscribers(Pos), "no subscriber is left after the disconnect");
            Assert.AreEqual(0, subscriptions.GetSubscribers(new BlockInventorySubInventoryIdentifier(Pos)).Count);
        }

        [Test]
        public void 初回取得には画面用の項目を載せず全項目の種類で送る()
        {
            _packet.QueueStateForInitialPull((State(1, 1), _blockData));
            EventTestUtil.CommitBlockStates();

            var states = StatesOf(_other);
            Assert.AreEqual(1, states.Count);
            Assert.AreEqual(BlockStateMessageKind.Full, states[0].Kind);
            CollectionAssert.AreEquivalent(new[] { "Wire" }, states[0].CurrentStateDetail.Keys);

            // 全員向けの項目が無いブロックでも、空の全項目が届く
            // Even a block without broadcast items gets an empty full state
            _packet.QueueStateForInitialPull((new BlockState(new Dictionary<string, byte[]> { [MachineKey] = new byte[] { 1 } }, new HashSet<string> { MachineKey }), _blockData));
            EventTestUtil.CommitBlockStates();
            var machineOnly = StatesOf(_other);
            Assert.AreEqual(1, machineOnly.Count);
            Assert.AreEqual(BlockStateMessageKind.Full, machineOnly[0].Kind);
            Assert.AreEqual(0, machineOnly[0].CurrentStateDetail.Count);
        }

        [Test]
        public void 撤去したブロックへの開いた時点の送信は捨てられる()
        {
            SetScreenOpen(OpenPlayerId, MachinePos, true);
            ServerContext.WorldBlockDatastore.RemoveBlock(MachinePos, BlockRemoveReason.ManualRemove);
            EventTestUtil.CommitBlockStates();

            Assert.AreEqual(0, StatesOf(_open).Count);
        }
    }
}
```

（`ForUnitTestModBlockId.Shaft` は Task 9 以降ブロック状態を出さない（`GearEnergyTransformer` が `IBlockStateObservable` でなくなるため）。テスト用modの `MachineId` の機械が `MachineBlock` と `CommonMachine` の両方を出すことは、`VanillaMachineProcessorComponent.GetBlockStateDetails`（`MachineStateDetailFactory` の2項目）による。`PacketResponseCreator` の名前空間は `Server.Protocol`。名前空間は Task 11 のテストと同じ理由で親と同じにする。）

`moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/Event/BlockState/OpenScreenBlockStateAllocationTest.cs`:

```csharp
using System;
using System.Collections.Generic;
using Core.Update;
using Game.Block.Interface;
using Game.Block.Interface.State;
using Game.Context;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive;
using Tests.Module.TestMod;
using UnityEngine;
using UnityEngine.Profiling;

namespace Tests.CombinedTest.Server.PacketTest.Event
{
    // 誰も画面を開いていないとき、画面用の項目が変わっても送信側が確保しないことを確かめる(ADR 0109)
    // Verifies the sender allocates nothing when open-screen items change while nobody has the screen open (ADR 0109)
    public class OpenScreenBlockStateAllocationTest
    {
        private const int MeasuredCalls = 200;
        private const string MachineKey = MachineBlockStateDetail.BlockStateDetailKey;

        [Test]
        public void 誰も開いていないブロックの画面用の項目の変化は確保しない()
        {
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var pos = new Vector3Int(3, 0, 3);
            ServerContext.WorldBlockDatastore.TryAddBlock(ForUnitTestModBlockId.Shaft, pos, BlockDirection.North, Array.Empty<BlockCreateParam>(), out _);
            GameUpdater.UpdateOneTick();
            var packet = serviceProvider.GetService<ChangeBlockStateEventPacket>();
            var blockData = ServerContext.WorldBlockDatastore.GetOriginPosBlock(pos);

            // 状態は先に作っておく(状態を作る側の確保は計測の対象外)。全員向けの項目は同じ値、画面用の項目だけが交互に変わる
            // States are built up front (allocation on the reporting side is out of scope); the broadcast item stays the same and only the open-screen item alternates
            var states = new[] { State(1), State(2) };
            for (var i = 0; i < 4; i++) packet.QueueChangedState((states[i % 2], blockData));
            EventTestUtil.CommitBlockStates();

            GC.Collect();
            GC.WaitForPendingFinalizers();
            var probeBefore = Profiler.GetMonoUsedSizeLong();
            var probe = new int[4096];
            Assert.Less(probeBefore, Profiler.GetMonoUsedSizeLong(), $"allocation meter is alive ({probe.Length})");

            for (var i = 0; i < MeasuredCalls; i++)
            {
                var before = Profiler.GetMonoUsedSizeLong();
                packet.QueueChangedState((states[i % 2], blockData));
                EventTestUtil.CommitBlockStates();
                Assert.AreEqual(0, Profiler.GetMonoUsedSizeLong() - before, $"call {i} allocated");
            }

            #region Internal

            static BlockState State(byte machine)
            {
                return new BlockState(new Dictionary<string, byte[]> { ["Wire"] = new byte[] { 1 }, [MachineKey] = new[] { machine } }, new HashSet<string> { MachineKey });
            }

            #endregion
        }
    }
}
```

（`EventTestUtil.CommitBlockStates()` が呼ぶ `OnTickEndStatesCommittedInvoke()` 自体が確保する場合は、計測の内側から外し、`QueueChangedState` だけを計る。計器の感度は Task 10 Step 2 の対照で確かめたものと同じ。）

- [ ] **Step 10: コンパイルしテストを実行して通ることを確認する**

Run: `uloop compile --project-path ./moorestech_client`
Expected: ErrorCount 0

Run: `grep -rn "CommonMachineBlockStateChangeProcessor" moorestech_client/Assets --include=*.cs --include=*.prefab --include=*.unity`
Expected: 0 件

Run: `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Tests\.CombinedTest\.|Tests\.UnitTest\.|Client\.Tests\.Block\.|Client\.Tests\.Ui\.State\." --timeout-seconds 1500`
Expected: 全件 PASS（`BlockStateDetail`・`BlockState` のコンストラクタを変えたので、サーバーのテスト全体を回す。600秒で足りなければ `Tests\.CombinedTest\.Core\.`・`Tests\.CombinedTest\.Game\.`・`Tests\.CombinedTest\.Server\.`・`Tests\.UnitTest\.` に分けて回す）

機械・採掘機・ポンプ・発電機の状態をサーバー側で直接読むテスト（`MachineStateDetailsTestHelper`・`PumpBlockStateDetailTest`・`MinerBlockStateDetailTest`・`ElectricGeneratorStateDetailTest` など。コンポーネントの `GetBlockStateDetails()` や `OnChangeBlockState` を直接見ている）は、配り先を変えただけなのでそのまま通る。束から画面用の項目を読んでいるテスト（`ChangeBlockEventPacketTest.MachineChangeStateEvent` など）が落ちた場合は、テストの冒頭で `SubscribeInventoryRequestMessagePack` を送って画面を開いた状態にし、開いたプレイヤーの sink から `EventTestUtil.MergeBlockStates` で読む形に直す（上の `SetScreenOpen` と同じ書き方）。

- [ ] **Step 11: コミットする**

```bash
git add -A moorestech_server/Assets/Scripts/Game.Block.Interface moorestech_server/Assets/Scripts/Game.Block moorestech_server/Assets/Scripts/Game.PlayerInventory moorestech_server/Assets/Scripts/Game.PlayerInventory.Interface moorestech_server/Assets/Scripts/Server.Event/EventReceive moorestech_server/Assets/Scripts/Server.Boot moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/SubscribeInventoryProtocol.cs moorestech_server/Assets/Scripts/Tests moorestech_client/Assets/Scripts/Client.Game/InGame moorestech_client/Assets/Scripts/Client.Starter/Registration/MainGameModelRegistration.cs moorestech_client/Assets/Scripts/Client.Tests
git commit -m "feat(block-state): 機械・採掘機・ポンプ・タンク・発電機の状態を画面を開いているプレイヤーにだけ送る"
```

---

### Task 13: unityプレイ録画テスト

歯車の回転の表示・蒸気機関のエフェクト・ブロックの画面（機械・採掘機・ポンプ・発電機・歯車・変換機）というランタイム挙動を変えたので、実際のプレイで確かめて録画を残す。`unity-playmode-recorded-playtest` スキル（`.agents/skills/unity-playmode-recorded-playtest/SKILL.md`）を最初に読み、その絶対ルール（マスタのピン・固定sleep禁止・PlayMode を止めてから実行・成果物は `moorestech_client/PlaytestResults/` に置きコミットしない等）に従う。

**Files:**
- Create: `.agents/skills/unity-playmode-recorded-playtest/scenarios/gear/gear-tick-diff-sync.cs`
- 既存シナリオの再実行（変更は Task 7・9 で済み）: `scenarios/misc/block-state-tick-bundle.cs`、`scenarios/connect/rotary-generator-ui.cs`、`scenarios/connect/gear-chain-connect-via-ui.cs`

**Interfaces:**
- Consumes: `GearNetworkClientCache.TryReadGear`・`TryReadNetwork`（Task 6）、`GearStateChangeProcessor`（Task 7。`#if UNITY_EDITOR` の `DebugHasGearRotation`・`DebugCurrentGearRotation`）、`BlockGameObject.GetStateDetail<T>(string)`、`ClientDIContext.DIContainer.DIContainerResolver.Resolve<T>()`、プレイテストDSL（`references/write-scenario.md` の Driver API）

- [ ] **Step 1: 手順の下調べ**

スキルの「Step 0（複雑なシナリオでは必須）」に従い、次を先に確かめる（シナリオを書く前に。調べた結果はシナリオ先頭のコメントに残す）:
- 歯車の発電機・シャフト・歯車・歯車機械を UI から置く手順は、既存の `scenarios/connect/rotary-generator-ui.cs`（発電機と変換機を置いて回す）と `scenarios/building/placement-guided-tutorials.cs`（歯車の接続を待つ `WaitForConnectedGears`）が使っている座標・向き・ブロック名をそのまま使う。
- ブロックの画面を開く操作と閉じる操作は、`scenarios/connect/rotary-generator-ui.cs` が変換機の画面を開いている書き方を使う。
- 機械にレシピを選んで材料を入れる操作は、既存シナリオのうち機械の加工を扱うもの（`grep -rl "SelectRecipe\|レシピ" .agents/skills/unity-playmode-recorded-playtest/scenarios`）の書き方を使う。

- [ ] **Step 2: シナリオを書く**

`.agents/skills/unity-playmode-recorded-playtest/scenarios/gear/gear-tick-diff-sync.cs` を（`scenarios/misc/` は既に32ファイルあるので、`scenarios/gear/` を新設して置く）、`scenarios/misc/block-state-tick-bundle.cs` と同じ骨格（`using` の並び・エントリの形・`p.Note` での語り・操作ごとの 0.5 秒間隔）で書く。場面と、各場面で `p.Until` / アサートする条件（固定 sleep は使わない）:

| # | 操作 | 待つ条件・アサート |
|---|---|---|
| 1 | 歯車の発電機・シャフト・歯車を置く | `Cache().TryReadGear(gear.BlockInstanceId, out var r) && 0f < r.CurrentRpm`（複製に歯車が現れ回っている）。歯車の表示物の `GetComponentInChildren<GearStateChangeProcessor>(true).DebugCurrentGearRotation.CurrentRpm` が複製の値と同じ（回転の表示へ値が届いている） |
| 2 | 歯車の Transform の回転を2回読む（`p.Until` で「前回読んだ角度と違う」を待つ） | 回転する Transform（`GearStateChangeProcessor.RotationInfos[0].RotationTransform`）の `localEulerAngles` が進んでいる（見た目が実際に回っている） |
| 3 | 発電機を撤去する | `Cache().TryReadNetwork(gear.BlockInstanceId, out var info) && info.StopReason == GearNetworkStopReason.NoGenerator`、`DebugCurrentGearRotation.CurrentRpm == 0f`（止まった表示になる）。撤去とは別に、離れた場所の2つ目の歯車網（発電機＋歯車。場面1の前に置いておく）の歯車の `DebugCurrentGearRotation.CurrentRpm` が、撤去の前後を通して 0 にならない（網を作り直した tick に、関係の無い歯車が止まって見えない） |
| 4 | 発電機を置き直す | 1 と同じ条件に戻る |
| 5 | 歯車の画面を開く | 画面の歯車の行に回転数が出ている（`rotary-generator-ui.cs` が UI の文字列を読んでいる方法で、回転数の欄が複製の値と同じ表示になっていること）。歯車網の区画に供給と需要が出ている |
| 6 | 歯車機械を歯車に繋いで置き、レシピを選ばず材料も入れない**待機中のまま**画面を開く（状態が変わらないブロック。開いた時点の現在値を取りこぼすと、閉じて開き直すまで区画が出ない） | 画面を開く前: `machine.GetStateDetail<CommonMachineBlockStateDetail>(CommonMachineBlockStateDetail.BlockStateDetailKey) == null`（開いていない間は機械の状態が届いていない）。開いた後: 同じ式が null でなくなる（開いた時点で現在値が届く）。機械の区画が表示される |
| 7 | レシピを選び材料を入れる（画面は開いたまま） | `machine.GetStateDetail<MachineBlockStateDetail>(MachineBlockStateDetail.BlockStateDetailKey).ProcessingRate` が 0 より大きくなり、時間とともに増える（開いている間は毎tick届く）。進捗バーが動く |
| 8 | 画面を閉じる | `machine.GetStateDetail<CommonMachineBlockStateDetail>(…) == null`（閉じると画面用の項目が消える）。その後、サーバーの tick が 20 進むのを `p.Until` で待っても null のまま（加工は続いているので、閉じた後もサーバーでは状態が変わり続ける。閉じた後に遅れて届いた分や、購読の解除が届く前の分を、クライアントが保持へ戻していないこと） |
| 9 | もう一度開く | 6 の「開いた後」と同じ。進捗が 7 の続きの値で表示される |
| 10 | 最後に | `TrainUnitTickState.IsPermanentlyWaiting == false`（`Resolve<TrainUnitTickState>()`。同期が止まっていない）。`uloop get-logs --log-type Error` に `[GearNetwork]`・`[GearNetworkSync]`・`[TrainSynchronization]`・`[BlockState]` のエラーが無い |

`Cache()` は `ClientDIContext.DIContainer.DIContainerResolver.Resolve<GearNetworkClientCache>()`。

- [ ] **Step 3: 調査実行（録画なし）で通す**

```bash
SKILL=.claude/skills/unity-playmode-recorded-playtest
SCRATCH="$PWD/moorestech_client/PlaytestResults/scratch"
mkdir -p "$SCRATCH"
cp "$SKILL/scenarios/gear/gear-tick-diff-sync.cs" "$SCRATCH/gear-tick-diff-sync.cs"
uloop control-play-mode --project-path ./moorestech_client --action stop
"$SKILL/scripts/run-scenario.sh" ./moorestech_client "$SCRATCH/gear-tick-diff-sync.cs"
```

`PlaytestRunOptions.Record=false` で回し、`result.json` の `Success` が true・`Asserts` が全て通るまでシナリオ（と、見つかった本番コードの不具合）を直す。本番コードの不具合を直したら、その修正に対応するユニットテストを該当タスクのテストファイルへ足してからコミットする。

- [ ] **Step 4: 既存シナリオを同じ手順で再実行する**

`scenarios/misc/block-state-tick-bundle.cs`・`scenarios/connect/rotary-generator-ui.cs`・`scenarios/connect/gear-chain-connect-via-ui.cs` を Step 3 と同じ手順（`Record=false`）で実行し、3つとも `Success` が true になること。落ちた場合は、状態の読み方の変更（歯車の値は複製から・画面用の項目は画面を開いている間だけ）に合わせてシナリオを直す。

- [ ] **Step 5: 本番実行（録画あり）**

`gear-tick-diff-sync.cs` を `PlaytestRunOptions.Record=true` で実行する。合格の条件: 動画ファイルが空でない・全アサートが通る・スクリーンショットがある・実プレイの視点で歯車が回っているのが見える（動画を開いて、場面1〜4で歯車が回り・止まり・再び回ること、場面5〜9で画面の値が出ること・進捗バーが動くことを目で確かめる）。

- [ ] **Step 6: 後片付けとコミット**

```bash
"$SKILL/scripts/list-work-saves.sh"
```

で作業用のワールドを探して消す。`.moorestech-external-revisions.json` と `_CompileRequester.cs` の自動書き換えはコミットしない。

```bash
git add .agents/skills/unity-playmode-recorded-playtest/scenarios/gear/gear-tick-diff-sync.cs
git commit -m "test(playtest): 歯車の複製からの回転表示と、画面を開いたときだけ届くブロック状態の録画シナリオを足す"
```

---

### Task 14: 前後の実測を取り、ADR 0109 の Verification に追記する

合否に数値の基準は無い（ADR 0109・`.decisions/2026-11-29-差分同期のPRの合否は数値基準を置かず前後の実測を報告して判断を仰ぐ.md`）。同じ計測用ワールドで前後の実測を取り、結果を ADR へ載せてユーザーの判断を仰ぐ。

**Files:**
- Modify: `docs/adr/0109-gear-tick-diff-sync-and-block-state-delivery-narrowing.md`（`## Verification` の末尾に追記）

**Interfaces:**
- Consumes: `docs/performance/benchmark/snippets/events-start.cs`・`events-collect.cs`（クライアントで受信イベントをタグ別に数える既存の仕込み。`uloop execute-dynamic-code` で実行する）、`docs/performance/benchmark/snippets/profiler-start.cs`・`profiler-collect.cs`、`docs/performance/benchmark/README.md`（実行手順）

**計測の条件（前後で同じにする）:**
- ワールド: ADR 0109 の Context と同じテスターのセーブ（約18,900ブロック）。手元に無ければ、`scripts/playtest/r2_store/fetch-report.sh` で取れるテスターのセーブのうち最もブロック数の多いものを使い、どれを使ったかを ADR に書く。セーブは `moorestech_client/PlaytestResults/` の下へ置き、コミットしない。
- 前: `origin/master`（このブランチの分岐元。`git merge-base HEAD origin/master` のコミット）。後: このブランチの HEAD。
- サーバーは Editor、クライアントは `-batchmode -nographics` の無人クライアント1台（ADR 0109 の Context と同じ構成）。画面は開かない（画面用の項目が届かない状態）。60秒、前後2回ずつ。
- 追加で「後」だけ、機械の画面を1つ開いたまま60秒を1回（開いている人への送信量を見る）。

- [ ] **Step 1: 項目別の送信量を数える仕込みを用意する（コミットしない一時スクリプト）**

`docs/performance/benchmark/snippets/events-start.cs` は、ブロック状態の束を項目の組み合わせごとに「件数」だけ数えている。項目別の「バイト数」を取るため、スクラッチ（`moorestech_client/PlaytestResults/scratch/events-start-bytes.cs`。コミットしない）へ写し、束を1件ずつ `BlockStatesTickBundleMessagePack` に戻して `foreach (var detail in state.CurrentStateDetail) bytesByKey[detail.Key] += detail.Value.Length;` を数える処理を足す。集計は `AppDomain` のデータ `bench_ev_blockstate_bytes`（`Dictionary<string, long>`）に置き、`events-collect.cs` の写しでそれを JSON に足して返す。歯車の3タグ（`va:event:gearNetworkTickDiff`・`gearNetworkRebuiltFullState`・`gearNetworkFullSnapshot`）は既存のタグ別集計（`byKind`）にそのまま出る。

- [ ] **Step 2: 前後を計測する**

`docs/performance/benchmark/README.md` の手順で、前（`git worktree add ../moorestech-tick-diff-before $(git merge-base HEAD origin/master)` で別の worktree を作り、メインの worktree から `Library` を写して起動する。計測後に worktree ごと消す）と後を、それぞれ次の項目で取る:

| 項目 | 取り方 |
|---|---|
| サーバー→クライアント合計（KB/秒） | `events-collect` の `payloadBytesPerSecond` |
| タグ別（KB/秒・件/秒） | `events-collect` の `byKind`（`blockStatesTickBundle`・歯車の3タグ・ベルト・流体・列車の束） |
| ブロック状態の項目別（バイト/tick） | Step 1 の `bench_ev_blockstate_bytes` を tick 数で割る。前は ADR 0109 Context の9項目、後は残った項目 |
| GC 回数（60秒） | `profiler-collect` の GC 回数（サーバーのプロセス。`GC.CollectionCount(0)` の差） |
| tick の止まり | サーバーの tick 間隔の p99 と最大（ms）。ADR 0088 の Verification の表と同じ取り方（`GameUpdater` の tick 間隔を計測の仕込みで記録する。仕込みはコミットしない一時パッチ） |
| 歯車tickの確保 | プロファイラのスレッド別確保バイトのうち歯車tick（`GearTickUpdater.Update`）の分（ADR 0109 Context「歯車網 約4%」と同じ取り方） |
| 同期の停止 | クライアントのログに `[TrainSynchronization] Permanently waiting` が無いこと（60秒×各回） |

- [ ] **Step 3: ADR 0109 の Verification に追記する**

`docs/adr/0109-gear-tick-diff-sync-and-block-state-delivery-narrowing.md` の `## Verification` の末尾（「結果は実装後にこの節へ追記する。」の行の後）に、ADR 0088 の Verification と同じ形（計測条件の1段落＋前後の表＋残ったものの1段落）で追記する。見出しは `- 実測（<計測日>、<使ったセーブ・ブロック数>、…）:` とし、表の列は「項目 / 前（master）1回目 / 2回目 / 後（本PR）1回目 / 2回目」、行は Step 2 の7項目。機械の画面を開いたままの1回は表の下に1行で書く。数値は実測したものだけを書く（取れなかった項目は「未計測」と理由を書く。推測値を実測の顔で書かない）。

- [ ] **Step 4: コミットする**

```bash
git add docs/adr/0109-gear-tick-diff-sync-and-block-state-delivery-narrowing.md
git commit -m "docs(adr): ADR 0109 の Verification に前後の実測を追記する"
```

計測の仕込み（スクラッチのスクリプト・一時パッチ）がコミットに入っていないことを `git status` で確かめる。

---

### Task 15: 全ブランチレビュー

必ず moores-code-review スキルで全ブランチレビューを実行すること（自動実行・ゴール文言による省略不可）。

レビュー指摘の反映がソースの判定経路・条件式・その評価時点に触れたら、このタスクの中で Task 13 の unityプレイ録画テスト（`gear-tick-diff-sync.cs` の本番実行）を反映後のバイナリで再実施してから完了とする。ユニットテスト通過・ログ無音は代替にならない。

レビュー依頼文には、次を「本PR外のリファクタ提案」として載せる（このplanのタスクには足さない）:
- `BlockSystem.GetBlockState()` は、どれか1つのコンポーネントが変化を告げるたびに全コンポーネントの状態を直列化している。送る量は減ったが、サーバーの直列化と確保は残る（ADR 0109 の「ブロック更新の確保はこのPRで扱わない」の範囲）。
- `GearConnect`（`List<GearConnect> GetGearConnects()`）は網の作り直しのたびにリストを確保する（作り直しのtickだけ。毎tickの計算は確保しない）。
- `BlockInventoryUpdateService`・`TrainInventoryUpdateService` と `OpenScreenBlockStateQueue` は、どれも「対象→購読者→購読者ごとに `AddEvent`」の同じ形を別々に持っている。共通化は本PRでは行わない（Phase 2.6 の第3バケツ）。
- 直接応答の `BlockStateProtocol`・`AllBlockStateProtocol` は、クライアントの呼び手が無い（`WorldQueryApi.GetBlockState` は未使用）。本PRでは触らず、全項目を返すまま残している。

### Task 16: セッション終了可能状態にする

セッション終了可能状態にすること: pr-create スキルでPRを作成し、master とのコンフリクトがあれば master をマージして解消・コンパイル確認のうえ push する（解消の実作業は pr-create 経由で opus subagent に委譲される）。全作業がコミット・push 済みで、このセッションをそのまま閉じても PR がマージ可能な状態になっていることを確認して終える。全実装タスク完了＝完了ではない。PR 未作成のまま終わるのは plan 未完了である。

PR は1つ（ブランチ `feat/tick-diff-sync-gear-electric-fluid`。ADR 0109 の裁定）。マージは通常のマージコミットを使い、Squash and merge は使わない。PR の説明には Task 14 の実測の表（ADR 0109 の Verification へのリンク）と、Task 13 の録画の場所を載せる。

---

## 判断記録（ADR）

設計の正本は `docs/adr/0109-gear-tick-diff-sync-and-block-state-delivery-narrowing.md` と、`.decisions/2026-11-29-*.md` の9本（対象範囲／歯車だけ同じ計算／食い違いは全部止める／1つのPR／GCは歯車の確保ゼロまで／合否は実測を報告／機械の進捗も画面を開いた人にだけ／画面を開いた瞬間は現在値が届くまで空欄／累乗は自作の関数に置き換え別プロセスでの10分実測は行わない）。ここには、計画を書く中で決めたことと、検査の指摘の扱いを載せる。ユーザーの裁定は蒸し返さない。

- 設計検査: 配置検査（Phase 1〜2.5）実施済み／Phase 2.6 実施済み（件数と要約は `## 設計検査記録`）。
- 反証検査: 実施済み / Critical 6・Warning 6・設計判断 0 / 全件反映。再検査: Critical 2・Warning 4 / 全件反映（W3 は実コードを確かめた結果「変更なし」。根拠は P26）。第2回の再検査: 配置違反1・弱2、反証 Critical 0・Warning 3 / 全件反映（R19 の「確保ゼロ」を経路全体へ広げる点だけは、元からある確保のため「この計画は確保を足さない」に留めた。P30）。

### ユーザー裁定（計画作成後に受けたもの）

- **A1. 画面を開いた瞬間は、現在値が届くまで空欄。閉じたら画面用の値は捨て、古い値は見せない。**
  出所: ユーザー裁定 2026-11-29（`.decisions/2026-11-29-画面を開いた瞬間は現在値が届くまで空欄にする.md`）。計画の初版が「ユーザー裁定待ち U1」として挙げた3案のうち (a)。
  棄却案: 閉じても最後に見た値を持っておく／値が届くまで画面を開く操作を待たせる
  反映: Task 12（クライアントは購読を送った時点から解除を送る時点までだけ画面用の項目を受け取る・それ以外のブロック宛ては保持せずログに出す・閉じたら消す・サーバーは送る時点の購読者にだけ送る）。
- **A2. 歯車の要求トルクの累乗を、四則演算だけで組んだ自作の関数に置き換える。別プロセスで10分流す実測は行わない。**
  出所: ユーザー裁定 2026-11-29（`.decisions/2026-11-29-歯車の要求トルクの累乗は自作の関数に置き換え別プロセスでの10分実測は行わない.md`）
  反映: Task 2 Step 1a・1b・2（`ClassLibrary.DeterministicMath.Pow`）。初版の Task 14 Step 3（別プロセスでの10分実測）は削除した。
  検証（検査側が実施）: 計画の `DeterministicMath.Pow` をリポジトリ外で同じ手順のまま再現し、指定の底8×指数5の40組で `Math.Pow` を float に丸めた値とビット一致（相対誤差の最大 5.4e-8）、乱数20万点（x は 0.001〜4）で不一致1点・相対誤差の最大 5.9e-8、0.001〜4.000 で単調性の違反0。未確認: C#（Mono／IL2CPP）でのビット一致、ARM の FMA、Mono の float 中間精度。

裁定待ちの項目は無い。

### agent前提（計画時に決めたこと）

- **P1. タスクの切り方と順番。** 16タスク。今の挙動の固定（1）→ 部品の追加と累乗の置き換え（2・3）→ サーバーの載せ替え（4）→ 送受信（5・6）→ クライアントの読み手の移行（7・8）→ サーバーからの状態の削除（9）→ 確保ゼロの固定（10）→ ブロック状態の送り方（11・12）→ 録画・実測（13・14）→ 必須の閉じタスク（15・16）。各タスクのコミット時点でコンパイルが通りテストが緑になる順にしてあり、Task 5 だけはクライアントの順序待ちが歯車の連番を受け取れず赤になるので、コミットせず Task 6 と1つのコミットにする。
  出所: agent前提（検査指摘の反映。根拠: `moorestech_client/Assets/Scripts/Client.Tests/BeltTransport/TickSyncClientRig.cs` の `FlushLikeTheSimulator` は連番が欠けると進まない）
- **P2. 外部入力の変化は、通知された時点では網へ書かず、歯車tickの先頭でまとめて書く。** サーバーの網が「最後の計算の時点の入力」だけを持つので、tick 境界のハッシュと途中参加の全量が、クライアントの複製とそのまま一致する（溜まっている入力は次tickの差分で届く）。
  出所: agent前提（`FluidNetworkDiffRecorder` と同じ「記録→取り出し」の形。入力を即時に網へ書くと、歯車tickの後に変わった入力がサーバーの網にだけ入り、境界のハッシュが複製と合わない）
  棄却案: 入力を即時に網へ書き、ハッシュから入力を外す（入力の食い違いを検出できない）
- **P3. 歯車の差分を送る位置は、tick本体の最後・流体の差分の直後（連番4）。** 中身は歯車tickで確定済みで、送る位置は内容に影響しない。
  出所: agent前提（既存の連番 列車diff=1・ベルト=2・流体=3 と、それを検証している既存テスト `FluidNetworkFullSnapshotEventPacketTest` を動かさない）
- **P4. 全量に回転比は載せず、網ごとの「原点の有無と歯車番号」から複製が探索し直す。** 探索の結果は網の形と原点だけで決まる（入力の値に依らない）。「原点なし」は歯車番号の -1 でなく、有無の bool 列（`NetworkHasOrigin`）で表す。
  出所: agent前提（全量を小さく保つ。番兵値をやめたのは検査指摘の反映。根拠: 同じ計画の中で歯車ごとの有無は `GearHasRotation` の bool 列で表しており、流儀を揃える）
- **P5. 歯車ハッシュに混ぜるのは、外部入力・回転比・網の計算結果（dirty・原点の有無と番号・向きの衝突・停止・停止理由・需要・供給・負荷率・原点回転数）と件数。** 歯数・消費の係数・接続は載せない。
  出所: agent前提（ADR 0088「tick で変わる項目と件数だけ」と同形）
- **P6. 探索順を正準順へ変えることで、旧実装と結果が変わりうる場面。** (1) 輪を含む網で、歯数比の積の浮動小数の丸めが経路で最下位ビットだけ違う場合（ロックの閾値 0.1 に対して桁違いに小さい）。(2) 向きの衝突で探索を打ち切った網で、どの歯車まで探索が届いたか（網は止まっていて回転数は0。向きの表示だけが違いうる）。(3) 登録に無い歯車への古い接続（旧実装の探索は登録を確かめずにたどっていた。新実装は連結成分の探索と同じく登録済みだけを接続にする）。(4) 同じ回転数の発電機が複数あるときの原点は、旧実装も新実装も「BlockInstanceId が小さい方」（同点 fixture を Task 2 のテストに入れた）。(5) 一方向だけの接続（A→B はあるが B→A が無い）: 新実装は別の網へ出ていく接続をたどらず、作り直し時にエラーログを出す。本番の接続の張り方が両方向であることは Task 4 Step 10a で確かめる。
  出所: agent前提（食い違いで全部止める裁定の帰結として列挙順への依存を残せない。Task 1 の特性テストは数値に相対 1e-4 の許容差を置き、(1) を許す。(5) は検査指摘の反映。根拠: `Game.Gear/Topology/GearConnectedComponentFinder.cs` は有向の接続で幅優先に連結成分を作る）
- **P7. `FuelGearGeneratorComponent` は、出力の値が実際に動いた tick に必ず網へ知らせる。** 今は出力の変化が閾値（`FuelGearGeneratorStateService` の `RateChangeThreshold`）未満の tick に知らせない。旧実装は「別の理由で網が計算し直された tick に、知らされていない値も拾う」動きだった。新実装は知らされた値だけで計算するので、知らせ漏れを無くす。
  出所: agent前提（P2 の成立条件。知らせる回数は増えるが、結果は旧実装と同じか、旧実装より1tick早く正しい値になる）
- **P8. ブロック状態の項目単位の差分は、同じ通信形（`BlockStateMessagePack` の辞書に、その送信で届ける項目だけ）で送り、送信の種類（`Kind`: `Changed`／`Full`／`OpenScreen`）を1つ足す。** クライアントの状態処理は、そのブロックの `Full` を1回受け取った後だけ呼ぶ。クライアント側の受信の段階は列挙1本（`NotReceived`／`ChangedItemsOnly`／`FullReceived`）で持ち、null と bool の2本で表さない（`HeldBlockState`。`BlockGameObject.cs` が 200 行を超えないよう、保持している状態の扱いを別クラスにした）。
  出所: agent前提（項目の消滅を表す仕組みは足さない＝1ブロックの項目の集合は寿命中変わらない前提。Task 11 Step 1 で全ての出し手を確かめ、サーバーが破れを `Debug.LogError` で知らせる。判別子1本への畳み込みは検査指摘の反映。根拠: `Client.Game/InGame/Block/BlockGameObject.cs:146-158` は今 `_blockStateMessagePack == null` で未受信を表している）
  棄却案: 項目ごとに別イベントにする（束1つ・座標で振り分ける ADR 0091 の形を崩す）
- **P9. セーブ形式は変わらない（移行タスクは無い）。** 消す・変えるのは通信用の状態詳細（`GearStateDetail`・`FuelGearGeneratorBlockStateDetail`・変換機2種の状態詳細・`BlockStateDetail`・`BlockState`）と歯車網の計算結果で、どれもセーブに含まれない。セーブされるのは `IBlockSaveState.GetSaveState()` の戻り（`FuelGearGeneratorSaveData`・`GearToElectricGeneratorSaveJsonObject`・`ElectricToGearGeneratorSaveJsonObject`・`GearChainPoleSaveDataJsonObject`）で、この計画はどれにも触れない。歯車網はロード完了時の作り直しで組み直され、最初の歯車tickで計算される（今と同じ）。累乗の置き換えは計算結果の最下位の桁を変えうるが、計算結果はセーブされない。
  出所: agent前提（`BlockSystem.GetSaveState()` と各コンポーネントの `SaveKey`・`GetSaveState()` のコード確認）
- **P10. 「画面を開いている」の判定は既存のインベントリ購読（`va:invSubscribe`）に相乗りし、新しいプロトコルを足さない。** 開いた時点の現在値は、購読を処理した tick の末尾に送る。送るイベントは全員向けと同じタグ・同じ束の形で、宛先と `Kind = OpenScreen` だけが違う。宛先は、変わった時点でなく束を送る時点の購読者で決める。クライアントが画面用の項目を受け取り始めるのは購読を送った時点（`SubInventoryState.OnEnter`）、やめるのは解除を送った時点（`OnExit`）で、開始点はこの1つだけ（`OpenBlockDetailTracker` の追跡開始やインベントリの応答には結び付けない。現在値の束はインベントリの応答より先に届くことがあり、待つと取りこぼす）。
  出所: agent前提（ADR 0109「`BlockInventoryUpdateService` の購読と同形」。プロトコルからイベントパケットへ予約する形は `RequestBlockStateProtocol` → `ChangeBlockStateEventPacket.QueueStateForInitialPull` の前例と同じ。送る時点で購読を確かめるのは検査指摘の反映で、A1 の裁定を守るため）
- **P11. どの項目が「画面を開いている人にだけ」かは、状態を出すコンポーネントが宣言する（`BlockStateDetail` の `Delivery`。必須の引数）。** 送信側（`Server.Event`）とクライアントは項目名の一覧を持たない。クライアントは「画面用として届いた項目の名前」を覚え、閉じたときにそれを消す。今回 `OpenScreenOnly` と宣言するのは、ADR 0109 が挙げた6項目（`MachineBlock`・`CommonMachine`・`CommonMiner`・`Pump`・`FluidMachineInventory`・`PowerGenerator`）の出し手だけ。読み手が画面だけの項目はほかにもある（`TrainPlatformTransfer`・`CleanRoomOperability`・`ElectricToGearGenerator`・`GearToElectricGenerator`）が、`Everyone` と宣言して全員向けのまま残す。
  出所: agent前提（検査指摘の反映。初版は全ブロック共通の送信口に項目名6つを直書きする `BlockStateDeliveryPolicy` だった。根拠: AGENTS.md「汎用基盤にドメイン語彙を持ち込まない。判断は具体側で行い、基盤にはプッシュする」。対象を広げるには、その項目の出し手の宣言を変える。残した4つは「変わった項目だけ送る」で、変わらない間は送られない）
- **P12. `GetGearNetworkInfoProtocol`（サーバー）も消す。ただしリプレイが登録の無いタグで止まるなら残す（Task 8 Step 5 で確かめる）。**
  出所: agent前提（呼び手が無くなる。リプレイは記録済みのクライアント→サーバーのパケットを再生するので、古い記録にこの要求が含まれうる）
- **P13. ランタイム挙動を変えるので unityプレイ録画テスト（Task 13）を入れる。** 加えて、束の振り分けを CI に守らせる EditModeInPlayingTest を、歯車の状態からチェーンポールの状態へ替えて残す（Task 11。ADR 0091 の裁定の維持）。
  出所: agent前提（moores-writing-plans の必須事項）
- **P14. 特性テストの正解（Task 1）と、累乗のビット列の期待値（Task 2）は、実装者が初回実行で得た値を貼って固定する。** 期待値を計画に先に書かない。
  出所: agent前提（Task 1 は「今の挙動」を固定するのが目的で、テスト用modのマスタの値から期待値を導くと、導き方の誤りが正解になる。Task 2 のビット列は実装の結果そのものが期待値）
- **P15. 確保ゼロの計器は `UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()`。** 範囲は `GearTickUpdater.Update()` の1回（入力の通知を含む）。送信の直列化・ブロック更新・`FuelGearGeneratorComponent` が燃料の変化を告げるブロック状態の通知（`BlockSystem.GetBlockState()` の直列化）は範囲外。計器が1tickあたり32バイトの確保を拾えることを対照テストで確かめ、拾えなければ判定の仕方・計器を替える（Task 10 Step 2）。
  出所: agent前提（前例 `BeltSimulationParallelismTest.定常状態のtickはアロケーションしない`。対照は検査指摘の反映。根拠: この実行環境では `GC.GetAllocatedBytesForCurrentThread()` が常に0を返す）
- **P16. 回転の表示とUIが読むのは、キャッシュの「最後に計算を済ませた複製」（`GearNetworkClientCache.ReadableReplica`）だけ。「計算済みか」の表現はこの1本にする。** 網を作り直した tick は、同じ tick の連番（歯車の差分→作り直し後の全量）が全部流れてから表示が呼ばれるので、キャッシュの `Replica` は計算前（回転数0）になっているが、`ReadableReplica` は毎tickの `ApplyTickDiff` で「その tick に計算した複製」に更新され、全量の適用では差し替えない。読み手（`TryReadGear`・`TryReadNetwork`・回転の表示）はそれだけを読むので、作り直しのきっかけが何であっても計算前の 0 は出ない。表示を止める関門（「全量から組んだ後に計算したか」のフラグ）は置かない: 置くと、作り直しが何tickも続く間（連続設置・連続撤去）、表示もUIも止まり続ける。
  出所: agent前提（検査指摘の反映。初版は「差分で進んだ回だけ押し込む」だけで、差分→全量の順に適用された直後の0を押し込んでいた。第1回の再検査で読み出しを計算済みの複製に限り、第2回の再検査で残っていた関門 `HasComputedSinceAssembly` を消した。根拠: `moorestech_client/Assets/Scripts/Client.Game/InGame/Train/Unit/TrainUnitClientSimulator.cs:113-122`。テスト: `GearRotationPresenterTest`・`GearNetworkClientCacheReadTest` の「作り直しが3tick続いても」の2件）
- **P17. 機械・採掘機の画面の「歯車駆動かどうか」は、複製の変化では組み直さない。** ブロックの寿命中変わらないため。置いた直後の1tickだけ複製に居ない歯車機械を開くと電力駆動として組まれ、次の状態更新で直る。
  出所: agent前提（複製は毎tick進むので、購読すると開いている間ずっと毎tick組み直すことになる。Phase 2.6 の弱1件として挙がり、容認）
- **P18. Task 4 から Task 9 の間、歯車の状態通知の順番が「網ごとに消費側→発電機」から「網ごとに歯車番号順」になる。** 通知の中身と回数は同じ。Task 9 で通知ごと無くなる。
  出所: agent前提（通知の順番に依存する読み手が無い）
- **P19. 歯車の計算は float のまま。要求トルクの累乗は自作関数へ置き換え済み（A2）で、実行環境の数学ライブラリの差は入らない。四則演算の融合（FMA）が起きる環境（一部の ARM 向けビルド）での一致は未検証。**
  出所: ユーザー裁定 2026-11-29（A2）の帰結。FMA の件は agent前提（推測であり、実測していない）
- **P20. 自作の累乗 `DeterministicMath` の置き場所は `ClassLibrary`。** 歯車専用にせず、数値の決定論的な計算として共有層に置く。
  出所: agent前提（`moorestech_server/Assets/Scripts/ClassLibrary/ClassLibrary.asmdef` は何も参照しない共有ライブラリで、同じ「決定論の部品」である `ElementHash` の置き場所。`Game.Block` は既に参照しており、`Game.Gear` は Task 2 で参照を足す。循環しない）
- **P21. 累乗の置き換えによる最下位の桁の差は、Task 1 の特性テストの許容差（相対 1e-4）で吸収される。** 自作の累乗は double で計算して float へ丸めるので、`Mathf.Pow`（double の `Math.Pow` を float へ丸めたもの）との差は高々 float の最下位1ビット（相対 約1.2e-7）。
  出所: agent前提（Task 2 のテスト「`Math.Pow` との相対誤差 1e-6 以下」と、Task 2 Step 11 の特性テストの再実行で確かめる）
- **P22. 200行を超えている既存ファイルへの追記は、追記分を別クラスへ出して収める。** `TrainUnitClientSimulator.cs`（203行）は、複製を見る表示の呼び出し3つを `TickSyncedViewPresenters` へ出し、歯車の回転はそこへ足す（結果 約190行）。`MainGameInteractionRegistration.cs`（215行）は、tick同期の登録の塊19行を `TickSyncReplicaRegistration` へ出し、歯車の登録はそこへ足す（結果 約197行）。`GearChainPoleComponent.cs`（198行）は、足す行と同じだけ `GetRequiredTorque` を縮めて 200 行以内に収める。`GearCharacterizationScenarios.cs` は世界の組み立てを `GearCharacterizationWorlds.cs` へ分ける。
  出所: agent前提（検査指摘の反映。既存の超過を責務で丸ごと分割するのでなく、関係する塊だけを出した。理由: この計画が触る責務は「tick同期の表示・登録」で、その塊が出せば上限に収まり、ほかの責務の並びを動かさずに済む）
- **P23. 誰も画面を開いていないブロックの画面用の項目が変わっても、送信側は確保しない。** `IInventorySubscriptionStore` に、座標の購読者の有無を確保なしで答える `HasBlockSubscribers(Vector3Int)` を足す（座標ごとの購読者数の索引を持つ）。台帳の取り出しは呼び手の使い回しのリストへ入れ、「変化なし」を null でなく空のリストで表す。
  出所: agent前提（検査指摘の反映。根拠: `moorestech_server/Assets/Scripts/Game.PlayerInventory/InventorySubscriptionStore.cs` の `GetSubscribers` は呼ぶたびに `ToList()` とキーの文字列を確保する。稼働中の機械の数だけ毎tick呼ばれる経路に置けない）

- **P24. 切断したプレイヤーのインベントリ購読を、切断時に消す。** `PlayerConnectionRegistry.OnPlayerDisconnected` を購読する `DisconnectedPlayerSubscriptionCleaner`（`Server.Boot`）が `IInventorySubscriptionStore.UnsubscribeAll` を呼ぶ。`PlayerConnectionBinding.Unregister` の引数は増やさない（呼び手3か所を変えずに済み、切断の通知は既に発火している）。
  出所: agent前提（検査指摘の反映。購読が切断で残るのは既存の欠けだが、本PRの変更で既存の欠けが毎tickの確保になるため、範囲に入れた。根拠: `moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/Util/Handshake/PlayerConnectionBinding.cs` の `Unregister` は購読ストアに触れない。`OnPlayerDisconnected` を購読している本番コードは今は無く、切断時に何かを片付ける前例は無い）
- **P25. `HasOrigin` と `OriginGearIndex` は2列のまま持ち、「`HasOrigin` が false なら `OriginGearIndex` は 0」をテストで固定する。** 番兵値 -1 へは戻さない（P4）。ハッシュは両方を混ぜるので、この不変条件が崩れると同じ状態でもハッシュが食い違う。Task 3 の「原点の無い網の原点の歯車番号は必ず0」が、組んだ直後・計算後・`Clear` の後・全量の切り出し・複製の組み立ての5か所で確かめる。
  出所: agent前提（再検査 Phase 2.6 の強の指摘。型で閉じる案（原点を1つの値にまとめる）は、MessagePack の列形式・ハッシュの混ぜ方・配列の計算の3か所を変えるので採らず、テストで固定した）
- **P26. 画面を開いている最中に同じ座標のブロックが置き換わる場合の、サーバー側の追加は行わない。** 撤去のたびにサーバーは購読者へ `Remove` を送り（`Server.Event/EventReceive/UnifiedInventoryEvent/BlockInventoryUpdateService.cs` の `OnBlockRemove`）、クライアントはそれを受けると必ず画面を閉じる（`SubInventoryLoader.cs:31` が `Remove` を返す → `SubInventoryState.cs:72-78` が `_shouldClose` を立てる → `GetNextUpdate` → `OnExit` で解除を送る）。置き直された新しいブロックの画面は開き直さない限り出ないので、開き直したときの購読で現在値が届く。解除がサーバーへ届くまでの間に新しいブロックの画面用の項目が送られても、クライアントの新しい表示物は受け取り中でないので捨てる（ログに出る）。
  出所: agent前提（再検査 W3。実コードを読んで「必ず閉じる」を確かめた。動かしては確かめていない）
- **P27. 新しいファイルの置き場所は、置く先のディレクトリの `.cs` の数を数えて決めた。** 上限（10）に達していた3か所を避けた: `Game.Block.Interface/Component/`（18）→ 列挙 `BlockStateDelivery` は `IBlockStateDetail.cs` の中、`Client.Game/InGame/Train/Unit/`（10）→ `TickSyncedViewPresenters` は新設の `Client.Game/InGame/TickSync/`、`Tests/CombinedTest/Core/Gear/` 直下（11）→ `GearTickAllocationTest` は `Allocation/`。録画シナリオも `scenarios/misc/`（32）を避けて `scenarios/gear/` を新設した。ほかの置き先の今の数: `Client.Starter/Registration/` 8（+1）、`ClassLibrary/` 4（+1）、`Client.Tests/Gear/` 5（+1）、`Client.Tests/Block/` 7（+2）、`Client.Tests/EditModeInPlayingTest/` 7（+1）、`Client.Tests/Ui/State/BlockInventory/Common/` 2（+1）、`Client.Game/InGame/Block/` 8（新規は `Block/State/` へ）、`Server.Boot/Loop/` 7（新規は `PlayerSubscriptionCleanup/` へ）、`Tests/UnitTest/Game/` 56（新規は `GearSimulation/`・`GearTopology/` へ）、`Tests/CombinedTest/Server/PacketTest/Event/` 24（新規は `BlockState/`・`GearNetworkSync/` へ）。`TickSyncReplicaRegistration` は登録のコードなので `Client.Starter/Registration/` のまま。
  出所: agent前提（再検査の配置検査の指摘。根拠: 各ディレクトリの `.cs` を数えた）
- **P28. `GearSimGraph.TryResolveRotation` が3つの理由（原点なし・探索が届かない・向きの衝突）で同じ false を返すのは据え置く。** 呼び手（`ReadGear`・`GearNetwork.TryResolveRotation`）は理由で分岐せず、どれも「回転数0」として扱う。
  出所: agent前提（再検査 Phase 2.6 の弱の指摘）
- **P29. UI のモデルが `GetStateDetail == null` を「まだ届いていない」と「その項目を持たない」の両方として扱うのは据え置く。** どちらも区画を出さない（`SectionContent.Absent`）で同じ見え方になり、受け取りの開始を購読の送信に結び付けた（P10）ので、「届いているのに出ない」は起きない。
  出所: agent前提（再検査 Phase 2.6 の弱の指摘）

- **P30. `BlockSystem` は配り先の集合（`OpenScreenOnlyKeys`）を1個だけ持ち、`GetBlockState()` のたびに同じインスタンスを渡す。** 項目の集合は寿命中変わらない（P8）。R19 の「確保しない」は、送信側（`ChangeBlockStateEventPacket`）の中は確保ゼロ、状態変化の通知から束の送信までの経路全体は「この計画が確保を足さない」まで。経路全体の確保ゼロは約束しない: `GetBlockState()` は今も呼ばれるたびに辞書を作り、各出し手が MessagePack で直列化する（`moorestech_server/Assets/Scripts/Game.Block/Blocks/BlockSystem.cs:54-69`、例 `MachineBlockStateDetail.cs:45`）。これは元からある確保で、無くすには状態の出し方そのものを変える必要がある（Task 15 の「本PR外のリファクタ提案」に載せてある）。
  出所: agent前提（第2回の再検査 W2。集合の使い回しは反映し、テスト「同じブロックの状態は毎回同じ配り先の集合を持つ」で固定した。受け入れ基準を「通知から送信まで確保ゼロ」へ広げる点は、上の理由で実コードと合わないため文面を「確保を足さない」にした）
- **P31. 切断の通知（`PlayerConnectionRegistry.OnPlayerDisconnected`）は tick スレッドで発火する。** 呼び手を全部たどった結果、`PlayerConnectionRegistry.Unregister` を呼ぶのは `PlayerConnectionBinding.Unregister` だけで、その呼び手3つ（`ConnectionDisconnectEntry.Process`・`TryBind` の失敗経路・`ReplayConnectionContexts.Disconnect`）はどれも tick 末尾の入力適用（`ITickEndPacketEntry.Process`）の中で走る。`PlayerConnectionRegistry.cs:27-30` の「接続ごとの受信スレッドから並行で呼ばれる」というコメントは実態と合っていないので、Task 12 Step 2 で書き換える。購読の掃除にロックは足さない。
  出所: agent前提（第2回の再検査 W3。根拠: Task 12 Step 2 の表。コードを読んで確かめた。動かしては確かめていない）

### 検査の指摘の扱い

| 指摘 | 扱い | 根拠・反映先 |
|---|---|---|
| 配置 B1（= 反証 C2）: `Server.Event` が `Game.Gear` を参照していない | 直した | Task 5 Step 1。出所: agent前提（検査指摘の反映。根拠: `moorestech_server/Assets/Scripts/Server.Event/Server.Event.asmdef`） |
| 配置 B2: `Game.Gear/Common` は既に14ファイル | 直した | `IGearNetworkLookup` を `Game.Gear/Sync/` へ（Task 4）。出所: agent前提（検査指摘の反映。根拠: `Game.Gear/Common/` の `.cs` が14個） |
| 配置 B3: テスト2本の置き場所 | 直した | `Tests/CombinedTest/Server/PacketTest/Event/BlockState/`（Task 11・12）。名前空間は親と同じにする（`…Event.BlockState` を作ると型 `BlockState` と名前がぶつかる） |
| 配置 B4: 200行超 | 直した | P22 |
| 配置 B5: 共通の送信口への項目名の直書き | 直した | P11（Task 12 Step 1） |
| 強 S1（= 反証 C6）: 閉じた後に届いた画面用の値が保持に戻る | 直した | Task 12 Step 4・7（サーバーは送る時点の購読者へ、クライアントは開いていないブロック宛てを捨てる）。テスト「解除を送った後に届いた分は捨て保持していた分も消える」（`OpenScreenBlockStateGateTest`）「変わった後tick末尾までに閉じた人には送らない」。出所: ユーザー裁定 A1 の帰結 |
| 強 S2: 原点なしの番兵値 -1 | 直した | P4（Task 2・3） |
| 強 S3: 未受信の2表現、台帳の「片方 null・両方無ければ false」 | 直した | P8・P23（Task 11・12） |
| 弱 W1: 歯車駆動の判定を複製の変化で組み直さない | 据え置き | P17（容認） |
| 弱 W2: 表示の押し込み方 | 据え置き | 前例 `Client.Game/InGame/FluidNetwork/View/FluidPipeWaterLevelPresenter.cs` と同形（版が進んだ回に全部を押し込む） |
| 弱 W3: `FuelGearGeneratorComponent` の状態変化の発火条件 | 直した | Task 9 Step 2（配る中身＝燃料の残り・総量・負荷率が動いた tick だけ告げる） |
| 弱 W4: 同期の部品の置き方 | 据え置き | 前例 `Game.Fluid/Sync`（`State`・`Diff`・`Replica`・`Message`）と同形 |
| 弱 W5: 重複 | 直した | 束の手組みは `BlockStateBundleWriter` の1か所（Task 11）、配り先の宣言は `BlockState.OpenScreenOnlyKeys` の1か所・項目の振り分けは `BlockStateBundleWriter.SplitByDelivery` の1か所・購読者の取得は `OpenScreenBlockStateQueue.Flush` のローカル関数1つ（Task 12）、網の集計の組み立ては `GearSimGraph.ReadNetworkInfo`、消費側のトルクは `GearSimTorqueFormula.CalcConsumerTorque`（Task 2。サーバーの歯車コンポーネント・網の計算・複製の読み出しが共通で呼ぶ） |
| 弱 W6: 開いた瞬間の見え方 | A1 のとおり | ユーザー裁定 |
| 弱 W7: 直接応答の `BlockStateProtocol`・`AllBlockStateProtocol` | 変えない | 依頼外の既存経路で、クライアントの呼び手が無い（`moorestech_client/Assets/Scripts/Client.Network/API/Requests/WorldQueryApi.cs:94` の `GetBlockState` は未使用）。全項目・`Kind = Full` を返すまま残す |
| 第3バケツ: 購読者ごとの `AddEvent` の共通化 | 本PR外 | Task 15 の「本PR外のリファクタ提案」へ載せた |
| 備考: `GetSubscribers` の毎tickの確保 | 直した | P23（Task 12 Step 2・`OpenScreenBlockStateAllocationTest`） |
| 反証 C1: Task 4 の後でテストがコンパイルできない | 直した | Task 4 Step 10（`SimpleGearServiceNotifyStateChangedTest.cs:59`・`GearOverloadBreakageTest.cs` の偽物）。出所: agent前提（検査指摘の反映。根拠: 両ファイルの実コード） |
| 反証 C3: `BlockDetailStateProbe.cs` が `networkCache.GearNetwork` を読む | 直した | Task 8 Step 5 |
| 反証 C4: 録画シナリオが `DebugCurrentGearState` を読む | 直した | Task 7 Step 10（`scenarios/graphics-quality/quality-reviewed-lifecycle.cs:53,61`） |
| 反証 C5（= Warning W5）: 作り直した tick に全歯車が1tick止まって見える | 直した | P16（Task 6・7・8） |
| Warning W1: 検査用 grep の「0件」が満たせない | 直した | Task 8 Step 8・Task 9 Step 5 の grep の文字列と範囲、`GetTrainTimetableProtocol.cs:52,54` のコメントの書き換え |
| Warning W2: `GearToElectricGenerationStateTest.cs` | 直した | Task 9 Step 2 |
| Warning W3: 列挙順に依存しないことのテストが無い | 直した | Task 4 Step 10b（`GearNetworkOrderIndependenceTest`。輪を含む構成） |
| Warning W4: 確保ゼロの計器の感度 | 直した | P15（Task 10 の対照テスト） |
| Warning W6: 開いた瞬間の見え方 | A1 のとおり | ユーザー裁定 |
| 再検査 C1: 開いた時点の現在値が、インベントリの応答より先に届くと捨てられる | 直した | P10（Task 12 Step 7 の `OpenScreenBlockStateGate`。`OpenScreenBlockStateGateTest` の4件、録画テストの場面6）。出所: agent前提（検査指摘の反映。根拠: `moorestech_client/Assets/Scripts/Client.Game/InGame/UI/UIState/State/SubInventoryState.cs` は `OnEnter` で購読を送ってからインベントリを要求し、`CurrentSubInventory` は応答後の `ApplyInventory` でしか入らない） |
| 再検査 C2: 作り直した tick の通知が配送の時点で計算前の複製を読む | 直した | P16（Task 6 の `ReadableReplica`、Task 8 の通知の順番と `GearNetworkClientCacheReadTest`） |
| 再検査 W1: 10ファイル上限 3件 | 直した | P27 |
| 再検査 W2: 開いたまま切断すると購読が残る | 直した | P24（Task 12 Step 2・テスト「画面を開いたまま切断したプレイヤーの購読は消える」、R19） |
| 再検査 W3: 開いている最中の同じ座標の置き換え | 変えない | P26（撤去で必ず閉じる） |
| 再検査 W4: 文面の食い違い3件 | 直した | Task 11 Step 4 の参照先、全員向け表の「開いた瞬間」の説明、Task 12 Step 2 の既存コメントの説明 |
| 再検査 強: 原点の有無と番号の同居 | 据え置き＋テストで固定 | P25 |
| 再検査 弱: `TryResolveRotation` の false の3理由／UI の null の同一視 | 据え置き | P28・P29 |
| 再検査 弱: 振り分けのループ3か所・購読者の取得2か所 | 直した | Task 12 Step 3・4（`BlockStateBundleWriter.SplitByDelivery`、`Flush` のローカル関数 `SubscribersOf`）。台帳は Task 11 の形のまま |
| 第2回の再検査 W1: 作り直しが続く間、表示とUIが止まり続ける | 直した | P16（`HasComputedSinceAssembly` を消し、`ReadableReplica` の1本にした。Task 6・7・8、テスト2件） |
| 第2回の再検査 W2: `GetBlockState()` のたびに配り先の集合を作る | 直した（受け入れ基準の広げ方は一部だけ） | P30 |
| 第2回の再検査 W3: 件数・テスト名・スレッドの記述 | 直した | R12 の件数、`OpenScreenBlockStateGateTest` の非ブロックの分岐のテスト、P31 |
| 第2回の再検査 配置: テストのコードブロックが216行 | 直した | `OpenScreenBlockStateLifecycleTest.cs` へ分割（Task 12 Step 9） |
| 未検証の懸念: 一方向だけの接続 | 確認手順と歯止めを入れた | P6 (5)（Task 2 の探索の歯止めとテスト、Task 4 Step 10a の確認、作り直し時のエラーログ） |
| 未検証の懸念: 項目の集合が寿命中に変わらないか | 確認手順を入れた | Task 11 Step 1（候補は `VanillaElectricGeneratorComponent.cs:173-177`） |

### 引き継ぎ時の補足（計画作成セッションの会話にしか無かった事実）

- **実測（Task 14）に使う道具の場所:** ブランチ `examine/2026112800` のコミット `67a3acde84`、`tools/examine/2026-11-28-connection-load/`（README に各スクリプトの用途と、この実行環境での計測の注意を書いてある）。本ブランチには入っていない。必要なものだけを一時的に取り出して使い、本ブランチへはコミットしない。
  出所: agent前提（計測用の一時コードはコミットしない。ADR 0088 の Verification と同じ扱い）
- **ADR 0109 の基準値（982KB/秒・項目別の内訳）の測り方:** サーバーを Unity Editor（`moorestech_server` プロジェクト）で再生し、別PCの無人クライアントを繋ぎ、上の `probe_start.cs`／`probe_stop.cs`（イベント種類別）と `probe2_start.cs`／`probe3_stop.cs`（項目別・変化の割合）を `uloop execute-dynamic-code` で差し込んで得た。サーバー全体の送信量はネットワークアダプタの統計の差分。
- **無人クライアントの起動口（`--directConnect --directConnectIp <IP> --directConnectPort <port>`、`-batchmode -nographics` で動かすための UI Toolkit の対処）とサーバーの待ち受けポート固定は `examine/2026112800` だけにあり、master と本ブランチには無い。** 別PCから繋いで前後を測るには、その起動口を持つクライアントのビルドが要る。本ブランチのクライアントを同じ形で動かす必要が出たら、検証用の一時パッチとして当て、コミットしない。繋げない場合は、同じPCの Editor 同士（サーバーとクライアントが同一プロセスの通常再生）で測り、その差を Verification に明記する。
  出所: agent前提（検証用ブランチのコードを本PRへ混ぜない）
- **基準値を測ったワールド:** テスターのセーブ（約18,900ブロック。ベルト約10,500、機械・発電機 約300が稼働）。計測時は他のアプリの負荷で tick 時間の水準が動いた（0.7ms〜1.9ms）。前後は同じ条件で交互に測ること。
- **この PC（Windows）には、新規の実装セッションを自動で起動する手段（cxd・tmux・moores-wt）が無い。** worktree は手作業の `git worktree add` で作ってある（`C:\Users\5080\Documents\GitHub\moorestech-tick-diff`）。Unity を動かす前に、AGENTS.md のとおりメイン worktree から Library をコピーする。
