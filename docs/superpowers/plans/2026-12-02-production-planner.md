# 生産計画画面 Implementation Plan

> **For the controller session (実装を担うsubagentはこのブロックを無視してよい):** このplanの実行は moores-subagent-driven-development スキルが担う。実行モード（規模ゲート未満の単一subagent実装モード／閾値超のタスクごと派遣）は同スキルの規模ゲートに従って決める。ステップはチェックボックス（`- [ ]`）記法で書く。

**Goal:** 目標アイテムと毎分量（複数）から、解放済みレシピの連鎖を逆算して工程ごとの機械台数・原料・電力と歯車動力・矢印ごとのベルト本数を出す「生産計画」画面をゲーム内に作り、計画をワールドのセーブに名前付きで複数保存して全員で共有・編集できるようにする。

**Architecture:** 計算はクライアントだけで完結する純粋ロジック（`Client.Ui.State/ProductionPlanner/Calculation`）で、入力はマスタと解放状態から組む「生産カタログ」と、サーバーから届く計画（目標・工程ごとの手動設定・箱の位置・ベルト種別）だけ。サーバーは新設 `Game.ProductionPlan` に計画を保持してセーブへ書き（`worldVersion` 12→13 の移行同梱）、編集要求を受けたら全員へ計画一覧の放送イベントを出す（イベントパケット＋初期データ＋購読の 3 点セット）。画面は UITK の新しい `UIStateEnum.ProductionPlanner`／`UiScreen.ProductionPlanner` で、レシピビューアのボタンから開き、Esc と右短押しでインベントリへ戻る。グラフは共有部品 `NodeGraphView` に箱のドラッグと矢印ラベルを opt-in で足して使う。

**Tech Stack:** Unity 6000.3 / C#、UI Toolkit（C# で組む View・USS・tss）、UniRx、VContainer、MessagePack、Newtonsoft.Json、NUnit（EditMode）、プレイテスト DSL（Client.Playtest）

## Requirements

出所は `docs/adr/0108-production-planner-screen.md`（以下 ADR）・`docs/adr/0108-production-planner-mock.html`（画面案 第3版）・`.decisions/2026-12-02-生産計画*`（11 件）・`CONTEXT.md` の「### 生産計画」節。

- R1 入口: インベントリのレシピビューアでアイテムを選ぶと、見出しの下に「生産計画に追加」ボタンが出る（品目一覧は「解放済みで、解放済みのクラフトか機械のレシピがある」アイテムだけ〈`ItemRecipeViewerDataContainer.EvaluateVisibility`〉なので、選べるのは解放済み）。押すと選択中の計画（無ければ新しく作る計画）の目標にそのアイテムを毎分 10 で足し、生産計画画面へ移る。目標にできない品目（未解放・機械でも採掘でも作れない手作りだけの品目・目標の上限）で押されたら足さずに理由のトーストで知らせる。専用キーは足さない。受け入れ: `ProductionPlannerEntryCommandsTest`・L3 `ProductionPlannerScreenOpenCloseTest`・録画テスト。
- R2 閉じ方: 生産計画画面で Esc か右短押し（画面のどこでも）を押すとインベントリへ戻る。受け入れ: L3 `ProductionPlannerScreenOpenCloseTest`（遷移の許可表）・`UiStateTransitionRulesTest`・録画テスト（Esc と右短押しの実入力）。
- R3 画面の形: 舞台（1280×720）いっぱいの半透明 `GamePanel`。上の帯に題「生産計画」・計画の選択・タブ「グラフ／合算一覧／ツリー／原料表」・閉じる案内。左の大部分がタブの中身、右の列に「目標（毎分）」の行リスト・「＋目標を追加」（画面の中に検索つきの品目一覧を開き、選んだ品目を目標に足す。裁定「画面の中で品目を選ぶ」）・ベルトの種類・押した工程の設定。グラフタブの下の帯は必要電力と歯車動力だけ（採掘量は出さない）。持ち物・ホットバー・装備 HUD は出さない。受け入れ: L1 `ProductionPlannerViewLayoutTest`・録画テストのスクショ。
- R4 目標: 複数品目（アイテム＋毎分量）。毎分量は入力欄で変え、行の × で外す。足せるのは解放済みで、解放済みの機械のレシピか採掘機・ポンプで作れる品目だけ（画面の中の一覧はそれだけを並べる）。目標は 32 件・計画の名前は 40 字・計画は 64 件までで、超える操作は送る前に理由つきのトーストで止める（上限の数はサーバーの `ProductionPlanValidator` の定数を参照）。共通の中間素材は 1 工程に合算する。受け入れ: `ProductionPlanEditingTest`・`ProductionPlanEditGuardTest`・`TargetPickerRowsBuilderTest`・`ProductionPlanCalculatorTest` の合算ケース・L1 `ProductionPlannerSideColumnTest`。
- R5 単位は毎分（入力・表示とも）。
- R6 自動選定: 工程の機械は、その素材を作れる解放済み機械のうち `sortPriority` 最大。同じ機械に同素材のレシピが複数あれば 1 台あたり毎分出力の多い方。ただし採ると循環するレシピ（入力が、その素材を食う工程でしか賄えない再生レシピ）は自動では採らず次の候補へ進む。判定は計算側が自動で行い、マスタに印は足さない。手動なら選べる。全候補が循環する素材は先頭を採り、未収束の帯とログで見せる（裁定「再生レシピかどうか自動チェックし、ループに陥るなら採用しない」）。判定は「入力から遡ってその素材へ戻る道があり、かつ作り方の無い素材を得られると数えずに入力を賄えない」候補を飛ばす（部分解放で、自動が実際には別の経路を選んでループする形を通さないため。D22）。受け入れ: `ProcessResolverTest`・`DemandSolverTest`（部分解放の再生を含む）・`ProductionPlanV8ConvergenceTest`（v8 全解放で全品目が収束）。
- R7 差し替え: 工程を押すと右の列に候補が「機械＋レシピ」単位で並び（機械アイコン・名前・その候補での台数）、選ぶと手動選定になる。「自動」の候補を選ぶと自動へ戻る。機械を替えると、モジュールはその機械の枠の数に切り詰め、品質を受けない機械では品質モジュールを外す。候補の台数はグラフの箱と同じ式（モジュールを含む）で出す。手動の工程は新しい機械が解放されても維持し、自動の工程は計画を開くたびに最新へ付け替わる（自動は保存せず毎回選び直すことで満たす）。受け入れ: `ProcessResolverTest`・`ProcessSettingsBuilderTest`・`ProductionPlannerCommandsTest`・L1 `ProductionPlannerSideColumnTest`。
- R8 定格前提: 歯車機械は `baseRpm`・`baseTorque`、電気機械は `requiredPower` の定格稼働。工程ごとに解放済みモジュールをスロットへ指定でき、処理時間・電力（歯車はトルク）にモジュールの倍率を掛ける。受け入れ: `ProductionPlanCalculatorTest` のモジュールケース。
- R9 副産物: 計画内の同素材の需要へ先に充当し、余りを「余剰 N/分」と出す。受け入れ: `DemandSolverTest` の副産物ケース。
- R10 台数: 「3台（2.4）」と切り上げと小数を併記。受け入れ: `ProductionNumberTextTest`。
- R11 終点: 既定は採掘機・液体源（ポンプ）まで遡る。工程ごとに「ここで止める（別ラインから供給）」に切り替えるとその先を展開せず「供給 N/分」と出す。文言は未決なので仮の文言で実装し、`Localization/localization.csv` の 1 行で差し替えられるようにする。受け入れ: `ProductionPlanCalculatorTest` の供給ケース・`ProductionPlannerCommandsTest`・L1 `ProductionPlannerSideColumnTest`・CSV のキー `ui.productionPlanner.stopHere`。
- R12 未解放: 解放済みの作り方も取り方も無い素材はそこで止めて「未解放」と出す。受け入れ: `ProcessResolverTest`。
- R13 動力: 電力と歯車動力（回転数ごとのトルクと、トルク×回転数の合計）を工程ごと・計画全体で出す。モジュールの増減を反映する。受け入れ: `ProductionPlanCalculatorTest`・下の帯の L1。
- R14 ベルト: グラフの矢印ごとに必要ベルト本数だけを出す（警告色・上限なし）。計算に使うベルトは解放済み最新（直進の 1 出口ベルトのうち `sortPriority` 最大）を既定に、計画ごとに 1 種へ変えられる。歯車ベルトは定格回転を仮定（`beltSpeedPerSecond` をそのまま使う）。液体の矢印には本数を出さない。受け入れ: `ProductionCatalogFromMasterTest`・`ProductionPlanCalculatorTest`。
- R15 グラフ: 素材ごとに 1 箱（機械アイコン・台数を大きく・機械名・素材名）。自動配置＋パン・ズーム＋箱のドラッグ移動。矢印ラベルは「N/分」と「ベルト N本」。箱を押すとその工程の設定が右の列に開く。工程の追加・削除・接続変更は図ではできない。受け入れ: `NodeGraphViewNodeDragTest`・`NodeGraphViewEdgeLabelTest`・録画テスト。
- R16 合算一覧タブ: 素材名と台数を大きく、毎分は小さく、機械はアイコンだけ。右上の「電力も表示」を入れたときだけ電力の列が出る。末尾に合計台数。受け入れ: `MergedListRowsBuilderTest`・L1 `ProductionPlannerTablesTest`。
- R17 ツリータブ: L 字の線と字下げで目標から原料までたどり、同じ素材も使い先ごとに行を分け、その使い先の分の台数を出す。受け入れ: `PlanTreeBuilderTest`・L1。
- R18 原料表タブ: 採掘・液体源・供給・未解放の素材を「原料・毎分・取り方（機械アイコンと台数、または供給／未解放）」で並べる。受け入れ: `RawMaterialRowsTest`・L1。
- R19 保存: 計画は名前付きで複数、ワールドのセーブ（新しい節 `productionPlans`）に保存し、ワールド全員が同じ一覧を見て編集する。他者の編集は放送イベントで届く。新規・名前変更・削除ができる。受け入れ: `ProductionPlanProtocolTest`（2 人に届く）・`ProductionPlanDatastoreTest`・`SaveMigrationStepV12ToV13Test`・セーブ→ロードの往復テスト。
- R20 セーブ移行: `WorldSaveAllInfo.CurrentVersion` を 13 にし、`V12ToV13` で `productionPlans: []` を補う。受け入れ: `SaveMigrationStepV12ToV13Test`・`SaveMigrationChainTest`。
- やらないこと: 発電機・動力源・燃料ライン・パイプ本数の計算／設置済み工場の読み取りや差分／図の上での工程の追加・削除・接続変更／矢印ごとのベルト変更／警告色・上限／毎秒表示や単位切替／「ここで止める」の最終文言の決定（未決。仮の文言で実装）／目標の毎分量をベルト速度で上限にすること／クリーンルーム機械の実際の出来高（ダイ表など実行時に書き換わる出力。マスタの数のまま計算する）／未来の実際の歯車網の回転数での計算。

## Global Constraints

- 作業場所: `/Users/sakastudio/hermes-agent/data/worktrees/moorestech/production-planner`（ブランチ `feat/production-planner`、土台 origin/master `20986134e3` の上に設計記録 1 コミット）。最初に `pwd` を確かめる。
- master ピン: `.moorestech-external-revisions.json` の moorestech_master は `09e983dbbef429db7a35765fa11b2bdf9b317baa`。手元のピン worktree `/Users/sakastudio/hermes-agent/data/worktrees/moorestech_master/pin-4e5f167f` は `4e5f167` で一致しない。録画テストの前に `git -C /Users/sakastudio/hermes-agent/data/repos/moorestech_master worktree add /Users/sakastudio/hermes-agent/data/worktrees/moorestech_master/pin-09e983db 09e983dbbef429db7a35765fa11b2bdf9b317baa` で互換コミットのピンを作る（`run-scenario.sh` が自動解決する）。この plan はマスタ JSON を変えない。
- テストの数値は v8 マスタに依存させない。計算エンジンのテストは手で組んだ生産カタログで、マスタからの組み立てのテストは `forUnitTest` mod（`TestModDirectory.ForUnitTestModDirectory`）で書く。例外は Task 2 の `ProductionPlanV8ConvergenceTest` 1 本だけ（`[Explicit]`。v8 の実マスタで「既定の自動選定で全品目が収束する」ことを確かめる。CI では走らず、環境変数 `MOORES_PP_V8_SERVER_DIR` で手で流す。通常のテスト実行の正規表現からは外す〈次項〉）。
- Unity: Mac mini で同時に動かす Editor は 1 本まで。`moores-wt status` で自分の Editor を確かめてから使う。足りなければ `~/bin/winunity`（compile/test/play。push 済みブランチを渡す）。
- .cs を変えたら `uloop compile --project-path ./moorestech_client` を通す。テストは `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "<正規表現>"`（サーバーのテストもクライアントの project-path で回る）。Task 2 以降の正規表現は先頭に `^(?!.*\.Calculation\.V8)` を付け、全体を `.*(?:…)` で包む（`[Explicit]` のテストも完全名に当たる正規表現では明示選択として走り、環境変数が無いと `Assert.Fail` するため。前置きの否定先読みは選択肢の全部に効かせる）。EditModeInPlayingTest の後のドメインリロード中は 45 秒待って再試行。
- AGENTS.md の規約: 1 ファイル 200 行未満、1 ディレクトリにコードは 10 ファイルまで、`partial`・`Func<>`・デフォルト引数の禁止、try-catch 禁止（外部境界のみ）、イベントは UniRx（`Action`/`event` で外へ出さない）、初期化は `Initialize`、単純な getter/setter プロパティ禁止（`{ get; private set; }` と MessagePack/JSON の DTO は前例どおり可）、日英 2 行コメント、`.meta` を手で作らない、Prefab/シーン/ScriptableObject を手で書かない。
- UITK の規約は `.agents/skills/ref-uitk-design/SKILL.md` が正本: View は C# で組む（UXML 禁止）、色はトークン（`var(--…)`）だけ、USS は `GameUiTheme.tss` に 1 行 `@import`、部品は `(string testid, …)`・`focusable = false`・描くだけの子は `PickingMode.Ignore`、画面の型（ViewModel/Model/Commands/Presenter/View）、トーストは Commands が `IUiCommandResultToaster.Report` で出す。
- 文言は `Localization/localization.csv`（列 `key,Source,english,japanese,german,korean`）へ足し、同じコミットで `moorestech_client/Assets/Scripts/Client.Localization/_CompileRequester.cs` の `dummyText` を新しい値（例 `PP-2026-12-02-<タスク番号>`）に書き換える（SchemaWatcher の再 compile 印）。キーは `LocalizationKeys.Ui.ProductionPlanner.*` として生成される。
- セーブ形式の変更は `moorestech-save-migration` スキルどおり（版上げ・ステップ・テストを同じ PR）。ステップの中で `MasterHolder` を引かない。
- サーバー可変状態のクライアント同期は「イベントパケット＋初期データ＋購読」。放送は `EventProtocolProvider.AddBroadcastEvent`。
- サーバーのパケットテストは実コードの署名に従う: `packet.GetPacketResponse(payload, Tests.Util.PlayerIdentity.BoundPacketContext.Bind(playerId))`（`creating-server-tests` の `packet-test.md` の書き方は古い）。イベントの DI 登録は `Server.Boot/Composition/SaveAndEventServiceRegistration.cs`、データストアは `Server.Boot/Composition/GameplayServiceRegistration.cs`（`creating-server-protocol` の記述は古い）。ただし `GameplayServiceRegistration.cs`（202 行）と `MainGameInteractionRegistration.cs`（215 行）は既に 200 行を超えているので、この plan は登録を足さず、責務別の登録ファイル（`ProductionPlanServiceRegistration.cs`・`ProductionPlannerGameUiRegistration.cs`）に置く。
- fail-closed で拒否・無視する経路は理由を `Debug.LogWarning`／`LogError` に出す。黙って続ける行には `silent-ok: <理由> / <誰がどこで気づくか>`。
- スキルの正本は `.agents/skills/`（`.claude/skills` は symlink）。録画シナリオは `.agents/skills/unity-playmode-recorded-playtest/scenarios/uitk/production-planner/` に置く。

## 設計検査記録

- 配置検査（spec-architecture-review Phase 1〜2.5）: 実施済み / 違反0件・修正0件 / 注目点5件（判断記録 D33〜D37 に記録。備考 2 件〈Task 1 の「Task 4 で登録」の誤記・D19 の右ドラッグ〉は本文を直した）
- Phase 2.6（型閉包・重複・ADR矛盾）: 実施済み / 強7・弱10・第3バケツ4 / 強1〜6はagent前提で反映（6件とも直さず理由を判断記録 D38〜D43 に記録）、強7・弱は裁定で反映（強7・弱1・2・3・5・7・8・9・10(a)〜(e) を修正、弱4・6・10(f) は据え置きの理由と帰結を D44〜D46 に記録）、第3バケツ4件は「本PR外のリファクタ提案」へ。再検査（差分の範囲）: Critical1・Warning8 を反映（V8 確認を正規表現の実行から外す・再生判定を部分解放でも閉じる〈D22〉・ベルトの行の判別子〈D48〉・品質の可否を 1 か所へ〈第3バケツ1件を追加〉・枠の頭打ち〈D24〉・枠超えログ〈D25〉・ADR 0108／CONTEXT.md の同期・前例の引用・コードブロックの閉じ）

---

## 配置と前例

| 置くもの | 置き場（asmdef） | 前例（役割で選んだもの） |
|---|---|---|
| 計画の保持・セーブ・編集 | 新設 `moorestech_server/Assets/Scripts/Game.ProductionPlan/`（`Game.ProductionPlan`） | `Game.Blueprint/BlueprintDatastore.cs`（ワールドで共有する名前付きの一覧）、読み書きの分離は `Game.Hotbar/HotbarAssignmentDatastore.cs`（`IHotbarAssignmentLookup`/`IHotbarAssignmentMutation`） |
| 編集要求・一覧取得 | `Server.Protocol/PacketResponse/ProductionPlan/ProductionPlanEditProtocol.cs`・`ProductionPlanListProtocol.cs` | `HotbarProtocol.cs`（変更後の状態はイベントで全員へ）、結果コードと一覧取得の応答は `BlueprintProtocol.cs`（編集の応答は成否だけを返し、拒否をトーストに出すため。判断記録 D8） |
| 放送イベント・転送 DTO | `Server.Event/EventReceive/ProductionPlan/` | `HotbarUpdateEventPacket.cs`（形）・`UnlockedEventPacket.cs`（`AddBroadcastEvent`） |
| 初期データ | `Client.Starter/Initialization/MainGameInitializationFinalizer.cs` で `InitializeDispatch` 前に一覧を取得 | `ClientBlueprintLibrary.Refresh`（同じ場所） |
| クライアントの計画の保持と購読 | `Client.Game/InGame/ProductionPlan/` | `Client.Game/InGame/Hotbar/ClientHotbarDatastore.cs`・`HotbarNetworkEventHandler.cs`（楽観更新なし・エコーで反映） |
| 生産カタログ（マスタ＋解放状態） | `Client.Ui.State/ProductionPlanner/Catalog/` | `Client.Ui.State/Recipe/Source/UnlockedMachineRecipeSource.cs`（`UnlockedEventPacket.EventTag` を購読して組み直す）・`Client.Ui.State/Research/Catalog/` |
| 計算エンジン | `Client.Ui.State/ProductionPlanner/Calculation/` | `Client.Ui.State/Research/Logic/`（State 層の純粋ロジック） |
| 画面の状態・コマンド | `Client.Ui.State/ProductionPlanner/` | `Client.Ui.State/Research/`・`Client.Ui.State/Challenge/`（Model・ViewModel・Commands・ScreenVisibility） |
| 画面の描画 | `Client.Ui/Screens/ProductionPlanner/` | `Client.Ui/Screens/Research/`（`ResearchTreePresenter`・`ResearchTreeView`・`OverlayPanel` 層） |
| UI 状態 | `Client.Game/InGame/UI/UIState/State/ProductionPlanner/ProductionPlannerState.cs` | `ResearchTreeState.cs`（閉じ先だけ ADR に合わせて `PlayerInventory`） |
| グラフ | 共有部品 `Client.Ui/Components/NodeGraph/NodeGraphView/` に opt-in の口を足す | 研究・チャレンジが使う同部品（下の判断記録 D4） |
| DI | `Client.Starter/Registration/GameUi/Screens/ProductionPlanner/ProductionPlannerGameUiRegistration.cs`（`Screens/` は 10 ファイルで満杯のためサブディレクトリ） | `GameUi/Screens/Challenge/ChallengeGameUiRegistration.cs` |

データの流れ:

```
（レシピビューアのボタン・画面の操作）→ ProductionPlannerCommands → IProductionPlanEditSender → va:productionPlanEdit
→ ProductionPlanDatastore（保持・セーブ）→ OnPlansChanged → ProductionPlanEventPacket（全員へ放送）
→ ProductionPlanNetworkEventHandler → ClientProductionPlanStore［共有モデル］
→ ProductionPlannerModel（＋ ProductionCatalogSource・ProductionPlannerSession）→ ProductionPlanCalculator → ViewModel → View
```

新しい画面は「書き手」を 1 本だけ足す: 計画の変更はすべてサーバーへの編集要求で、クライアントの共有モデル（`ClientProductionPlanStore`）はサーバーのエコーだけが書く。

---

### Task 1: 計画のモデルと生産カタログ（マスタ＋解放状態）

計算の入力になる 2 つの不変の値を作る。計画の中身（`ProductionPlanSnapshot`）はサーバーから届く形をクライアントで扱う値で、生産カタログ（`ProductionCatalog`）はマスタと解放状態から「今使えるレシピ・取り方・ベルト・モジュール」を引ける表。

**Files:**
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/Model/MaterialKey.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/Model/PlanTarget.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/Model/PlanMachineChoice.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/Model/PlanBeltChoice.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/Model/PlanProcessSetting.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/Model/PlanNodePosition.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/Model/ProductionPlanSnapshot.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog/MachinePowerSpec.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog/ProductionMachine.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog/ProductionRecipe.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog/ProductionSource.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog/ProductionBelt.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog/ProductionModule.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog/ProductionCatalog.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog/ProductionCatalogFromMaster.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog/ProductionBlockSpecReader.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog/ProductionCatalogSource.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/Recipe/Source/FakeGameUnlockStateData.cs`（ブロックとアイテムの解放表も差し替えられるようにする）
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Catalog/ProductionCatalogFromMasterTest.cs`

**Interfaces:**
- Consumes: `IGameUnlockStateData`（`Game.UnlockState`）の `MachineRecipeUnlockStateInfos`・`BlockUnlockStateInfos`・`ItemUnlockStateInfos`、`MasterHolder.MachineRecipesMaster.MachineRecipes.Data`・`MasterHolder.BlockMaster.Blocks.Data`・`MasterHolder.ItemMaster.Items.Modules`、`IModuleSlotStackLimitLookup.CurrentStackLimit`／`OnStackLimitChanged`、`IVanillaApiEvent.SubscribeEventResponse(UnlockedEventPacket.EventTag, …)`
- Produces（`Client.Game.InGame.ProductionPlan.Model`）:
  - `enum MaterialKind { Item, Fluid }`、`readonly struct MaterialKey : IEquatable<MaterialKey>`（`MaterialKind Kind`・`Guid Guid`・`static MaterialKey Item(Guid)`・`static MaterialKey Fluid(Guid)`・`string ToNodeKey()`・`static bool TryParseNodeKey(string key, out MaterialKey material)`）
  - `sealed class PlanTarget(Guid itemGuid, double perMinute)`（`ItemGuid`・`PerMinute`）
  - `abstract class PlanMachineChoice`、`sealed class AutoMachineChoice`（`Instance`）、`sealed class ManualRecipeChoice(Guid recipeGuid)`、`sealed class ManualSourceChoice(Guid blockGuid)`
  - `abstract class PlanBeltChoice`、`sealed class AutoBeltChoice`（`Instance`）、`sealed class FixedBeltChoice(Guid blockGuid)`
  - `enum ProcessEndpoint { Produce, Supply }`、`sealed class PlanProcessSetting(MaterialKey material, PlanMachineChoice machine, IReadOnlyList<Guid> moduleItemGuids, ProcessEndpoint endpoint)`（`static PlanProcessSetting Default(MaterialKey)`・`bool IsDefault`〈機械が自動・モジュールが無いか全部空の枠・作る側〉）
  - `sealed class PlanNodePosition(MaterialKey material, Vector2 position)`
  - `sealed class ProductionPlanSnapshot(Guid planGuid, string name, IReadOnlyList<PlanTarget> targets, PlanBeltChoice belt, IReadOnlyList<PlanProcessSetting> processes, IReadOnlyList<PlanNodePosition> nodePositions)`（`PlanProcessSetting GetProcessSetting(MaterialKey)`〈無ければ `Default`〉・`bool TryGetNodePosition(MaterialKey, out Vector2)`）
- Produces（`Client.Ui.State.ProductionPlanner.Catalog`）:
  - `abstract class MachinePowerSpec`、`sealed class NoPowerSpec`（`Instance`）、`sealed class ElectricPowerSpec(double watts)`、`sealed class GearPowerSpec(double torque, double rpm)`
  - `sealed class ProductionMachine(Guid blockGuid, BlockId blockId, int sortPriority, MachinePowerSpec power, int moduleSlotCount, bool allowQualityModule)`（`AllowQualityModule` は品質モジュールを受けるか。ゲームの `VanillaMachineModuleInventory.IsModuleEffective` と同じ判定に使う）
  - `readonly struct MaterialAmount(MaterialKey material, double amount)`、`sealed class ProductionRecipe(Guid recipeGuid, ProductionMachine machine, double seconds, IReadOnlyList<MaterialAmount> inputs, IReadOnlyList<MaterialAmount> outputs)`（`double OutputPerCraft(MaterialKey)`・`double PerMinutePerMachine(MaterialKey)`〈モジュール無し〉）
  - `sealed class ProductionSource(ProductionMachine machine, MaterialKey material, double perMinutePerMachine)`
  - `sealed class ProductionBelt(Guid blockGuid, BlockId blockId, int sortPriority, double itemsPerMinute)`
  - `sealed class ProductionModule(Guid itemGuid, ItemId itemId, ModuleMasterElement master)`（`bool WorksOn(bool machineAllowsQualityModule)`〈品質を受けない機械では品質モジュールが効かない、の 1 か所。`FitModules`・`ProcessModifiers.From`・`ModuleSlotCycle.Next` が全部ここを通る〉）
  - `sealed class ProductionCatalog`（`IReadOnlyList<ProductionRecipe> RecipesProducing(MaterialKey)`・`IReadOnlyList<ProductionSource> SourcesFor(MaterialKey)`・`bool TryGetRecipe(Guid, out ProductionRecipe)`・`bool TryGetSource(Guid blockGuid, MaterialKey, out ProductionSource)`・`IReadOnlyList<ProductionBelt> Belts`・`bool TryGetBelt(Guid, out ProductionBelt)`・`bool TryGetDefaultBelt(out ProductionBelt)`・`IReadOnlyList<ProductionModule> Modules`・`bool TryGetModule(Guid, out ProductionModule)`・`int ModuleStackLimit`・`bool IsItemUnlocked(Guid)`・`bool CanBeTarget(Guid itemGuid)`〈解放済みで、機械のレシピか採掘・ポンプで作れる＝目標にできる〉・`static ProductionCatalog Empty`）
  - `static class ProductionCatalogFromMaster`（`static ProductionCatalog Build(IGameUnlockStateData unlock, int moduleStackLimit)`）
  - `interface IProductionCatalogLookup { ProductionCatalog GetCurrent(); }`（コマンドが今のカタログを引く口。テストは偽で差し替える）・`sealed class ProductionCatalogSource : IInitializable, IProductionCatalogLookup`（`IReadOnlyReactiveProperty<ProductionCatalog> Current`）

- [x] **Step 1: 計画のモデルを書く**

`MaterialKey.cs`:

```csharp
using System;

namespace Client.Game.InGame.ProductionPlan.Model
{
    public enum MaterialKind
    {
        Item,
        Fluid,
    }

    /// <summary>
    /// 計画の素材（アイテムか液体）。工程とグラフの箱はこれ1つにつき1つ
    /// A plan material (item or fluid); one process and one graph box per key
    /// </summary>
    public readonly struct MaterialKey : IEquatable<MaterialKey>
    {
        public MaterialKind Kind { get; }
        public Guid Guid { get; }

        public MaterialKey(MaterialKind kind, Guid guid)
        {
            Kind = kind;
            Guid = guid;
        }

        public static MaterialKey Item(Guid guid) => new(MaterialKind.Item, guid);
        public static MaterialKey Fluid(Guid guid) => new(MaterialKind.Fluid, guid);

        // グラフのノードキー（"Item:<guid>"）。押下の戻りを素材へ戻すため往復できる形にする
        // Graph node key ("Item:<guid>"); round-trippable so taps map back to the material
        public string ToNodeKey() => $"{Kind}:{Guid}";

        public static bool TryParseNodeKey(string key, out MaterialKey material)
        {
            material = default;
            var parts = key.Split(':');
            if (parts.Length != 2 || !Enum.TryParse(parts[0], out MaterialKind kind) || !Guid.TryParse(parts[1], out var guid)) return false;
            material = new MaterialKey(kind, guid);
            return true;
        }

        public bool Equals(MaterialKey other) => Kind == other.Kind && Guid == other.Guid;
        public override bool Equals(object obj) => obj is MaterialKey other && Equals(other);
        public override int GetHashCode() => HashCode.Combine((int)Kind, Guid);
        public override string ToString() => ToNodeKey();
    }
}
```

`PlanTarget.cs`:

```csharp
using System;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// 計画の目標1行（アイテムと毎分量）
    /// One plan target row (item and per-minute amount)
    /// </summary>
    public sealed class PlanTarget
    {
        public Guid ItemGuid { get; }
        public double PerMinute { get; }

        public PlanTarget(Guid itemGuid, double perMinute)
        {
            ItemGuid = itemGuid;
            PerMinute = perMinute;
        }
    }
}
```

`PlanMachineChoice.cs`（自動か手動かを型で分ける。手動はレシピか取り方〈採掘機・ポンプ〉のどちらか）:

```csharp
using System;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// 工程の機械の選び方。自動は保存せず開くたびに最新を選び直す
    /// How a process picks its machine; Auto is never pinned and re-picks the newest on every open
    /// </summary>
    public abstract class PlanMachineChoice
    {
    }

    public sealed class AutoMachineChoice : PlanMachineChoice
    {
        public static readonly AutoMachineChoice Instance = new();

        private AutoMachineChoice()
        {
        }
    }

    public sealed class ManualRecipeChoice : PlanMachineChoice
    {
        public Guid RecipeGuid { get; }

        public ManualRecipeChoice(Guid recipeGuid)
        {
            RecipeGuid = recipeGuid;
        }
    }

    public sealed class ManualSourceChoice : PlanMachineChoice
    {
        public Guid BlockGuid { get; }

        public ManualSourceChoice(Guid blockGuid)
        {
            BlockGuid = blockGuid;
        }
    }
}
```

`PlanBeltChoice.cs`:

```csharp
using System;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// 計画で本数を数えるベルトの選び方
    /// Which belt the plan counts with
    /// </summary>
    public abstract class PlanBeltChoice
    {
    }

    public sealed class AutoBeltChoice : PlanBeltChoice
    {
        public static readonly AutoBeltChoice Instance = new();

        private AutoBeltChoice()
        {
        }
    }

    public sealed class FixedBeltChoice : PlanBeltChoice
    {
        public Guid BlockGuid { get; }

        public FixedBeltChoice(Guid blockGuid)
        {
            BlockGuid = blockGuid;
        }
    }
}
```

`PlanProcessSetting.cs`:

```csharp
using System;
using System.Collections.Generic;

namespace Client.Game.InGame.ProductionPlan.Model
{
    public enum ProcessEndpoint
    {
        Produce,
        Supply,
    }

    /// <summary>
    /// 工程ごとの手動設定（機械・モジュール・ここで止める）。既定のままの工程は保存しない
    /// Per-process manual settings (machine, modules, stop here); processes left at default are not stored
    /// </summary>
    public sealed class PlanProcessSetting
    {
        public MaterialKey Material { get; }
        public PlanMachineChoice Machine { get; }
        // 枠の順のモジュールのアイテム。空の枠は Guid.Empty（判断記録 D17）
        // Module items in slot order; an empty slot is Guid.Empty (decision D17)
        public IReadOnlyList<Guid> ModuleItemGuids { get; }
        public ProcessEndpoint Endpoint { get; }

        public PlanProcessSetting(MaterialKey material, PlanMachineChoice machine, IReadOnlyList<Guid> moduleItemGuids, ProcessEndpoint endpoint)
        {
            Material = material;
            Machine = machine;
            ModuleItemGuids = moduleItemGuids;
            Endpoint = endpoint;
        }

        public static PlanProcessSetting Default(MaterialKey material)
        {
            return new PlanProcessSetting(material, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Produce);
        }

        // 全部空の枠も既定に数える（枠を一巡して空へ戻した工程を保存から外すため）
        // All-empty slots also count as default (so a process cycled back to empty slots is dropped from the save)
        public bool IsDefault => Machine is AutoMachineChoice && HasNoModule() && Endpoint == ProcessEndpoint.Produce;

        private bool HasNoModule()
        {
            foreach (var guid in ModuleItemGuids)
            {
                if (guid != Guid.Empty) return false;
            }
            return true;
        }
    }
}
```

`PlanNodePosition.cs`:

```csharp
using UnityEngine;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// グラフで手で動かした箱の位置（ツリー座標・Y 上向き）
    /// Position of a box moved by hand in the graph (tree coordinates, Y up)
    /// </summary>
    public sealed class PlanNodePosition
    {
        public MaterialKey Material { get; }
        public Vector2 Position { get; }

        public PlanNodePosition(MaterialKey material, Vector2 position)
        {
            Material = material;
            Position = position;
        }
    }
}
```

`ProductionPlanSnapshot.cs`:

```csharp
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// サーバーが持つ計画1件の不変の写し。計算結果は持たない（マスタと解放状態から毎回出す）
    /// Immutable copy of one server-held plan; carries no results (they are recomputed from master and unlock state)
    /// </summary>
    public sealed class ProductionPlanSnapshot
    {
        public Guid PlanGuid { get; }
        public string Name { get; }
        public IReadOnlyList<PlanTarget> Targets { get; }
        public PlanBeltChoice Belt { get; }
        public IReadOnlyList<PlanProcessSetting> Processes { get; }
        public IReadOnlyList<PlanNodePosition> NodePositions { get; }

        public ProductionPlanSnapshot(Guid planGuid, string name, IReadOnlyList<PlanTarget> targets, PlanBeltChoice belt, IReadOnlyList<PlanProcessSetting> processes, IReadOnlyList<PlanNodePosition> nodePositions)
        {
            PlanGuid = planGuid;
            Name = name;
            Targets = targets;
            Belt = belt;
            Processes = processes;
            NodePositions = nodePositions;
        }

        public PlanProcessSetting GetProcessSetting(MaterialKey material)
        {
            // 保存されていない工程は既定（自動・モジュール無し・作る）
            // A process without a stored setting is the default (auto, no modules, produce)
            foreach (var process in Processes)
            {
                if (process.Material.Equals(material)) return process;
            }
            return PlanProcessSetting.Default(material);
        }

        public bool TryGetNodePosition(MaterialKey material, out Vector2 position)
        {
            foreach (var node in NodePositions)
            {
                if (!node.Material.Equals(material)) continue;
                position = node.Position;
                return true;
            }
            position = default;
            return false;
        }
    }
}
```

- [x] **Step 2: カタログの値の型を書く**

`MachinePowerSpec.cs`:

```csharp
namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 機械1台の定格の動力（電力・歯車・不要）
    /// Rated drive of one machine (electric, gear or none)
    /// </summary>
    public abstract class MachinePowerSpec
    {
    }

    public sealed class NoPowerSpec : MachinePowerSpec
    {
        public static readonly NoPowerSpec Instance = new();

        private NoPowerSpec()
        {
        }
    }

    public sealed class ElectricPowerSpec : MachinePowerSpec
    {
        public double Watts { get; }

        public ElectricPowerSpec(double watts)
        {
            Watts = watts;
        }
    }

    public sealed class GearPowerSpec : MachinePowerSpec
    {
        public double Torque { get; }
        public double Rpm { get; }

        public GearPowerSpec(double torque, double rpm)
        {
            Torque = torque;
            Rpm = rpm;
        }
    }
}
```

`ProductionMachine.cs`:

```csharp
using System;
using Core.Master;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 計画で使える機械1種（加工機・採掘機・ポンプ）
    /// One machine kind usable in plans (processor, miner or pump)
    /// </summary>
    public sealed class ProductionMachine
    {
        public Guid BlockGuid { get; }
        public BlockId BlockId { get; }
        public int SortPriority { get; }
        public MachinePowerSpec Power { get; }
        public int ModuleSlotCount { get; }
        // 品質モジュールを受けるか（ゲームの機械と同じく、受けない機械では品質モジュールは効かない）
        // Whether quality modules are accepted (as in the game, they have no effect on other machines)
        public bool AllowQualityModule { get; }

        public ProductionMachine(Guid blockGuid, BlockId blockId, int sortPriority, MachinePowerSpec power, int moduleSlotCount, bool allowQualityModule)
        {
            BlockGuid = blockGuid;
            BlockId = blockId;
            SortPriority = sortPriority;
            Power = power;
            ModuleSlotCount = moduleSlotCount;
            AllowQualityModule = allowQualityModule;
        }
    }
}
```

`ProductionRecipe.cs`:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    public readonly struct MaterialAmount
    {
        public MaterialKey Material { get; }
        public double Amount { get; }

        public MaterialAmount(MaterialKey material, double amount)
        {
            Material = material;
            Amount = amount;
        }
    }

    /// <summary>
    /// 解放済みの機械レシピ1件。量は1回の加工あたり（アイテムは count、液体は amount。percent はゲームが使っていないので掛けない）
    /// One unlocked machine recipe; amounts are per craft (items count, fluids amount; percent is not applied because the game ignores it)
    /// </summary>
    public sealed class ProductionRecipe
    {
        public Guid RecipeGuid { get; }
        public ProductionMachine Machine { get; }
        public double Seconds { get; }
        public IReadOnlyList<MaterialAmount> Inputs { get; }
        public IReadOnlyList<MaterialAmount> Outputs { get; }

        public ProductionRecipe(Guid recipeGuid, ProductionMachine machine, double seconds, IReadOnlyList<MaterialAmount> inputs, IReadOnlyList<MaterialAmount> outputs)
        {
            RecipeGuid = recipeGuid;
            Machine = machine;
            Seconds = seconds;
            Inputs = inputs;
            Outputs = outputs;
        }

        public double OutputPerCraft(MaterialKey material)
        {
            var total = 0d;
            foreach (var output in Outputs)
            {
                if (output.Material.Equals(material)) total += output.Amount;
            }
            return total;
        }

        public double InputPerCraft(MaterialKey material)
        {
            var total = 0d;
            foreach (var input in Inputs)
            {
                if (input.Material.Equals(material)) total += input.Amount;
            }
            return total;
        }

        // モジュール無しの1台あたり毎分出力（自動選定の同機械内の比較に使う）
        // Per-machine output per minute without modules (used to compare recipes of one machine)
        public double PerMinutePerMachine(MaterialKey material) => OutputPerCraft(material) * 60d / Seconds;
    }
}
```

`ProductionSource.cs`:

```csharp
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 原料の取り方（採掘機・ポンプ）。鉱脈がある前提の1台あたり毎分量
    /// How a raw material is obtained (miner or pump); per-machine rate assuming a vein is present
    /// </summary>
    public sealed class ProductionSource
    {
        public ProductionMachine Machine { get; }
        public MaterialKey Material { get; }
        public double PerMinutePerMachine { get; }

        public ProductionSource(ProductionMachine machine, MaterialKey material, double perMinutePerMachine)
        {
            Machine = machine;
            Material = material;
            PerMinutePerMachine = perMinutePerMachine;
        }
    }
}
```

`ProductionBelt.cs`:

```csharp
using System;
using Core.Master;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 本数を数えるベルト1種。1マスに1個なので beltSpeedPerSecond×60 が毎分の運搬量（BeltConstants.ItemWidth＝1マス）
    /// One belt kind for counting; one item per cell, so beltSpeedPerSecond×60 is items per minute (BeltConstants.ItemWidth = one cell)
    /// </summary>
    public sealed class ProductionBelt
    {
        public Guid BlockGuid { get; }
        public BlockId BlockId { get; }
        public int SortPriority { get; }
        public double ItemsPerMinute { get; }

        public ProductionBelt(Guid blockGuid, BlockId blockId, int sortPriority, double itemsPerMinute)
        {
            BlockGuid = blockGuid;
            BlockId = blockId;
            SortPriority = sortPriority;
            ItemsPerMinute = itemsPerMinute;
        }
    }
}
```

`ProductionModule.cs`:

```csharp
using System;
using Core.Master;
using Mooresmaster.Model.ItemsModule;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 解放済みのモジュール1種
    /// One unlocked module kind
    /// </summary>
    public sealed class ProductionModule
    {
        public Guid ItemGuid { get; }
        public ItemId ItemId { get; }
        public ModuleMasterElement Master { get; }

        public ProductionModule(Guid itemGuid, ItemId itemId, ModuleMasterElement master)
        {
            ItemGuid = itemGuid;
            ItemId = itemId;
            Master = master;
        }

        // 品質を受けない機械では品質モジュールは効かない（ゲームの VanillaMachineModuleInventory.IsModuleEffective と同じ規則）
        // A quality module has no effect on a machine that refuses quality (same rule as the game's VanillaMachineModuleInventory.IsModuleEffective)
        public bool WorksOn(bool machineAllowsQualityModule) => machineAllowsQualityModule || Master.EffectAxis != ModuleMasterElement.EffectAxisConst.Quality;
    }
}
```

- [x] **Step 3: カタログ本体を書く**

`ProductionCatalog.cs`（引き方を内に持つ。自動選定の順位付けは Task 2 の `ProcessResolver` が持ち、ここは「解放済みで使えるもの」だけを返す）:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 今の解放状態で計画に使えるレシピ・取り方・ベルト・モジュールの表
    /// Table of recipes, sources, belts and modules usable in plans under the current unlock state
    /// </summary>
    public sealed class ProductionCatalog
    {
        public static readonly ProductionCatalog Empty = new(Array.Empty<ProductionRecipe>(), Array.Empty<ProductionSource>(), Array.Empty<ProductionBelt>(), Array.Empty<ProductionModule>(), 0, new HashSet<Guid>());

        private readonly Dictionary<MaterialKey, List<ProductionRecipe>> _recipesByOutput = new();
        private readonly Dictionary<MaterialKey, List<ProductionSource>> _sourcesByMaterial = new();
        private readonly Dictionary<Guid, ProductionRecipe> _recipeByGuid = new();
        private readonly IReadOnlyCollection<Guid> _unlockedItemGuids;

        public IReadOnlyList<ProductionBelt> Belts { get; }
        public IReadOnlyList<ProductionModule> Modules { get; }
        public int ModuleStackLimit { get; }

        public ProductionCatalog(IReadOnlyList<ProductionRecipe> recipes, IReadOnlyList<ProductionSource> sources, IReadOnlyList<ProductionBelt> belts, IReadOnlyList<ProductionModule> modules, int moduleStackLimit, IReadOnlyCollection<Guid> unlockedItemGuids)
        {
            // 出力素材ごとにレシピを引けるようにする。公称出力が消費入力を上回るときだけその素材の作り方に数える
            // Index recipes by output; a recipe counts as a way to make a material only when its nominal output exceeds its consumed input
            foreach (var recipe in recipes)
            {
                _recipeByGuid[recipe.RecipeGuid] = recipe;
                foreach (var output in recipe.Outputs)
                {
                    if (recipe.OutputPerCraft(output.Material) <= recipe.InputPerCraft(output.Material)) continue;
                    if (!_recipesByOutput.TryGetValue(output.Material, out var list)) _recipesByOutput[output.Material] = list = new List<ProductionRecipe>();
                    if (!list.Contains(recipe)) list.Add(recipe);
                }
            }
            foreach (var source in sources)
            {
                if (!_sourcesByMaterial.TryGetValue(source.Material, out var list)) _sourcesByMaterial[source.Material] = list = new List<ProductionSource>();
                list.Add(source);
            }
            Belts = belts;
            Modules = modules;
            ModuleStackLimit = moduleStackLimit;
            _unlockedItemGuids = unlockedItemGuids;
        }

        public IReadOnlyList<ProductionRecipe> RecipesProducing(MaterialKey material)
        {
            return _recipesByOutput.TryGetValue(material, out var list) ? list : Array.Empty<ProductionRecipe>();
        }

        public IReadOnlyList<ProductionSource> SourcesFor(MaterialKey material)
        {
            return _sourcesByMaterial.TryGetValue(material, out var list) ? list : Array.Empty<ProductionSource>();
        }

        public bool TryGetRecipe(Guid recipeGuid, out ProductionRecipe recipe) => _recipeByGuid.TryGetValue(recipeGuid, out recipe);

        public bool TryGetSource(Guid blockGuid, MaterialKey material, out ProductionSource source)
        {
            source = SourcesFor(material).FirstOrDefault(s => s.Machine.BlockGuid == blockGuid);
            return source != null;
        }

        public bool TryGetBelt(Guid blockGuid, out ProductionBelt belt)
        {
            belt = Belts.FirstOrDefault(b => b.BlockGuid == blockGuid);
            return belt != null;
        }

        public bool TryGetDefaultBelt(out ProductionBelt belt)
        {
            // 研究で後に解放されるもの（sortPriority 最大）。同点は速い方、次に Guid の順で決める
            // The one unlocked later in research (largest sortPriority); ties go to the faster, then by Guid
            belt = Belts.OrderByDescending(b => b.SortPriority).ThenByDescending(b => b.ItemsPerMinute).ThenBy(b => b.BlockGuid.ToString(), StringComparer.Ordinal).FirstOrDefault();
            return belt != null;
        }

        public bool TryGetModule(Guid itemGuid, out ProductionModule module)
        {
            module = Modules.FirstOrDefault(m => m.ItemGuid == itemGuid);
            return module != null;
        }

        public bool IsItemUnlocked(Guid itemGuid) => _unlockedItemGuids.Contains(itemGuid);

        // 目標にできるか: 解放済みで、機械のレシピか採掘・ポンプで作れる（手作りだけの品目は機械の計画に乗らないので外す）
        // Whether it can be a target: unlocked and made by a machine recipe or a miner/pump (hand-craft-only items are excluded)
        public bool CanBeTarget(Guid itemGuid)
        {
            var material = MaterialKey.Item(itemGuid);
            return IsItemUnlocked(itemGuid) && (0 < RecipesProducing(material).Count || 0 < SourcesFor(material).Count);
        }
    }
}
```

`ProductionBlockSpecReader.cs`（ブロック種別ごとの param を機械・取り方・ベルトへ読み替える。種別の判定はここ 1 か所）:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Core.Master;
using Mooresmaster.Model.BlocksModule;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// ブロックのマスタを生産計画の機械・取り方・ベルトへ読み替える
    /// Reads block masters into production machines, sources and belts
    /// </summary>
    internal static class ProductionBlockSpecReader
    {
        // 加工機（機械レシピを持つ 3 種）。それ以外は false
        // Processors (the three kinds with machine recipes); false for anything else
        public static bool TryReadProcessor(BlockMasterElement block, out ProductionMachine machine)
        {
            machine = block.BlockParam switch
            {
                ElectricMachineBlockParam p => Create(block, new ElectricPowerSpec(p.RequiredPower), p.ModuleSlotCount, p.AllowQualityModule),
                CleanRoomMachineBlockParam p => Create(block, new ElectricPowerSpec(p.RequiredPower), p.ModuleSlotCount, p.AllowQualityModule),
                GearMachineBlockParam p => Create(block, new GearPowerSpec(p.GearConsumption.BaseTorque, p.GearConsumption.BaseRpm), p.ModuleSlotCount, p.AllowQualityModule),
                _ => null,
            };
            return machine != null;
        }

        // 採掘機とポンプを、取れる素材ごとの取り方へ展開する（採掘は 60/time 個/分、ポンプは amount/generateTime×60）
        // Expand miners and pumps into one source per material (mining 60/time per minute, pumps amount/generateTime×60)
        public static List<ProductionSource> ReadSources(BlockMasterElement block)
        {
            // mineSettings・generateFluid は配列でなく .items を持つ入れ物（前例 VanillaMinerProcessorComponent・PumpFluidGenerationUtility）
            // mineSettings and generateFluid are containers with .items, not arrays (precedents VanillaMinerProcessorComponent, PumpFluidGenerationUtility)
            var sources = new List<ProductionSource>();
            switch (block.BlockParam)
            {
                case ElectricMinerBlockParam p:
                    var electricMiner = Create(block, new ElectricPowerSpec(p.RequiredPower), 0, false);
                    foreach (var setting in p.MineSettings.items) sources.Add(Mining(electricMiner, setting.ItemGuid, setting.Time));
                    break;
                case GearMinerBlockParam p:
                    var gearMiner = Create(block, new GearPowerSpec(p.GearConsumption.BaseTorque, p.GearConsumption.BaseRpm), 0, false);
                    foreach (var setting in p.MineSettings.items) sources.Add(Mining(gearMiner, setting.ItemGuid, setting.Time));
                    break;
                case ElectricPumpBlockParam p:
                    var electricPump = Create(block, new ElectricPowerSpec(p.RequiredPower), 0, false);
                    foreach (var fluid in p.GenerateFluid.items) sources.Add(Pumping(electricPump, fluid.FluidGuid, fluid.Amount, fluid.GenerateTime));
                    break;
                case GearPumpBlockParam p:
                    var gearPump = Create(block, new GearPowerSpec(p.GearConsumption.BaseTorque, p.GearConsumption.BaseRpm), 0, false);
                    foreach (var fluid in p.GenerateFluid.items) sources.Add(Pumping(gearPump, fluid.FluidGuid, fluid.Amount, fluid.GenerateTime));
                    break;
            }
            return sources;
        }

        private static ProductionSource Mining(ProductionMachine machine, System.Guid itemGuid, double seconds) => new(machine, MaterialKey.Item(itemGuid), 60d / seconds);

        private static ProductionSource Pumping(ProductionMachine machine, System.Guid fluidGuid, double amount, double generateSeconds) => new(machine, MaterialKey.Fluid(fluidGuid), amount / generateSeconds * 60d);

        // 直進で出口が1つのベルトだけを数える（坂と分岐器を除く。分岐器は直進でも出口が3つ）
        // Count only straight belts with a single exit (slopes and splitters excluded; splitters are straight but have three exits)
        public static bool TryReadBelt(BlockMasterElement block, out ProductionBelt belt)
        {
            belt = block.BlockParam switch
            {
                BeltConveyorBlockParam p when p.SlopeType == BeltConveyorBlockParam.SlopeTypeConst.Straight && p.InventoryConnectors.OutputConnects.Length == 1 => CreateBelt(block, p.BeltSpeedPerSecond),
                GearBeltConveyorBlockParam p when p.SlopeType == GearBeltConveyorBlockParam.SlopeTypeConst.Straight && p.InventoryConnectors.OutputConnects.Length == 1 => CreateBelt(block, p.BeltSpeedPerSecond),
                _ => null,
            };
            return belt != null;
        }

        private static ProductionMachine Create(BlockMasterElement block, MachinePowerSpec power, int moduleSlotCount, bool allowQualityModule)
        {
            // 消費 0 の電気機械（石窯など）は動力不要として扱う
            // Electric machines with zero draw (kilns etc.) count as needing no power
            if (power is ElectricPowerSpec electric && electric.Watts <= 0) power = NoPowerSpec.Instance;
            return new ProductionMachine(block.BlockGuid, MasterHolder.BlockMaster.GetBlockId(block.BlockGuid), SortPriorityOf(block), power, moduleSlotCount, allowQualityModule);
        }

        private static ProductionBelt CreateBelt(BlockMasterElement block, double beltSpeedPerSecond)
        {
            return new ProductionBelt(block.BlockGuid, MasterHolder.BlockMaster.GetBlockId(block.BlockGuid), SortPriorityOf(block), beltSpeedPerSecond * 60d);
        }

        // sortPriority はスキーマで optional・default: 0 なので生成物は int?。?? 0 はスキーマの既定値そのもので、欠損の補完ではない（前例 UnlockedElectricPoleLister）
        // sortPriority is optional with default: 0 in the schema, so the generated type is int?; ?? 0 is that schema default, not gap-filling (precedent UnlockedElectricPoleLister)
        private static int SortPriorityOf(BlockMasterElement block) => block.SortPriority ?? 0;
    }
}
```

生成物の形は実コードで確かめた: `MineSettings`・`GenerateFluid` は `.items` を持つ入れ物（`VanillaMinerProcessorComponent.cs:94`・`PumpFluidGenerationUtility.cs:35`）、`SortPriority` は `int?`（`UnlockedElectricPoleLister.cs:24`）、`AllowQualityModule` は 3 種の加工機が共通に持つ `IMachineParam` のキー（`BlockTemplateUtil.cs:67`）。要素の型名は `var` で受けて書かない。数値が `double` か `float` かだけはコンパイルエラーに従って合わせる（`float` は `double` 引数へ暗黙に広がる。値の意味は変えない）。

`ProductionCatalogFromMaster.cs`:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Core.Master;
using Game.UnlockState;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// マスタと解放状態から生産カタログを組む（解放済みのものだけを入れる）
    /// Builds the production catalog from master and unlock state (unlocked entries only)
    /// </summary>
    public static class ProductionCatalogFromMaster
    {
        public static ProductionCatalog Build(IGameUnlockStateData unlock, int moduleStackLimit)
        {
            // 解放済みのブロックを加工機・取り方・ベルトへ振り分ける
            // Sort unlocked blocks into processors, sources and belts
            var processors = new Dictionary<Guid, ProductionMachine>();
            var sources = new List<ProductionSource>();
            var belts = new List<ProductionBelt>();
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data)
            {
                if (!IsBlockUnlocked(block.BlockGuid)) continue;
                if (ProductionBlockSpecReader.TryReadProcessor(block, out var machine)) processors[block.BlockGuid] = machine;
                sources.AddRange(ProductionBlockSpecReader.ReadSources(block));
                if (ProductionBlockSpecReader.TryReadBelt(block, out var belt)) belts.Add(belt);
            }

            return new ProductionCatalog(BuildRecipes(), sources, belts, BuildModules(), moduleStackLimit, BuildUnlockedItems());

            #region Internal

            bool IsBlockUnlocked(Guid blockGuid) => unlock.BlockUnlockStateInfos.TryGetValue(blockGuid, out var info) && info.IsUnlocked;

            List<ProductionRecipe> BuildRecipes()
            {
                // 解放済みレシピのうち、機械も解放済みのものを入れる。機械でないブロックを指すレシピはマスタの誤りとして知らせる
                // Add unlocked recipes whose machine is unlocked too; a recipe pointing at a non-machine block is a master error and is reported
                var recipes = new List<ProductionRecipe>();
                foreach (var recipe in MasterHolder.MachineRecipesMaster.MachineRecipes.Data)
                {
                    if (!unlock.MachineRecipeUnlockStateInfos.TryGetValue(recipe.MachineRecipeGuid, out var info) || !info.IsUnlocked) continue;
                    if (!IsBlockUnlocked(recipe.BlockGuid)) continue;
                    if (!processors.TryGetValue(recipe.BlockGuid, out var machine))
                    {
                        Debug.LogWarning($"[ProductionCatalogFromMaster] recipe {recipe.MachineRecipeGuid} points at block {recipe.BlockGuid}, which is not a processing machine; skipped");
                        continue;
                    }
                    recipes.Add(new ProductionRecipe(recipe.MachineRecipeGuid, machine, recipe.Time, Inputs(), Outputs()));

                    List<MaterialAmount> Inputs()
                    {
                        // 消費しない入力（isRemain）は需要に入れない
                        // Inputs that are not consumed (isRemain) add no demand
                        var list = new List<MaterialAmount>();
                        foreach (var input in recipe.InputItems)
                        {
                            if (input.IsRemain.HasValue && input.IsRemain.Value) continue;
                            list.Add(new MaterialAmount(MaterialKey.Item(input.ItemGuid), input.Count));
                        }
                        foreach (var input in recipe.InputFluids) list.Add(new MaterialAmount(MaterialKey.Fluid(input.FluidGuid), input.Amount));
                        return list;
                    }

                    List<MaterialAmount> Outputs()
                    {
                        // アイテムは count、液体は amount。ゲーム（MachineOutputFactoryUtil）は percent を見ず count をそのまま出すので、計画もそれに合わせる
                        // Items use count and fluids amount; the game (MachineOutputFactoryUtil) ignores percent and emits count as is, so the plan follows it
                        var list = new List<MaterialAmount>();
                        foreach (var output in recipe.OutputItems) list.Add(new MaterialAmount(MaterialKey.Item(output.ItemGuid), output.Count));
                        foreach (var output in recipe.OutputFluids) list.Add(new MaterialAmount(MaterialKey.Fluid(output.FluidGuid), output.Amount));
                        return list;
                    }
                }
                return recipes;
            }

            List<ProductionModule> BuildModules()
            {
                // モジュールの節は任意。無いマスタではモジュールを選べない
                // The modules section is optional; a master without it offers no modules
                var modules = new List<ProductionModule>();
                var masterModules = MasterHolder.ItemMaster.Items.Modules;
                if (masterModules == null) return modules; // silent-ok: マスタに modules の節が無いだけ / 工程の設定でモジュール欄が空になり見える
                foreach (var module in masterModules)
                {
                    var itemId = MasterHolder.ItemMaster.GetItemId(module.ItemGuid);
                    if (!unlock.ItemUnlockStateInfos.TryGetValue(itemId, out var info) || !info.IsUnlocked) continue;
                    modules.Add(new ProductionModule(module.ItemGuid, itemId, module));
                }
                return modules;
            }

            HashSet<Guid> BuildUnlockedItems()
            {
                var items = new HashSet<Guid>();
                foreach (var (itemId, info) in unlock.ItemUnlockStateInfos)
                {
                    if (info.IsUnlocked) items.Add(MasterHolder.ItemMaster.GetItemGuid(itemId));
                }
                return items;
            }

            #endregion
        }
    }
}
```

`ProductionCatalogSource.cs`（前例 `Client.Ui.State/Recipe/Source/UnlockedMachineRecipeSource.cs`。解放の放送と、モジュールのスタック上限の変化で組み直す）:

```csharp
using Client.Network.API;
using Game.Block.Interface.MachineUpgrade;
using Game.UnlockState;
using Server.Event.EventReceive;
using UniRx;
using VContainer.Unity;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 今の生産カタログを引く口（目標にできるかの判定でコマンドが使う）
    /// Port to read the current production catalog (commands use it to judge targets)
    /// </summary>
    public interface IProductionCatalogLookup
    {
        ProductionCatalog GetCurrent();
    }

    /// <summary>
    /// 解放状態の変化を購読して生産カタログを組み直す
    /// Rebuilds the production catalog by following unlock-state changes
    /// </summary>
    public sealed class ProductionCatalogSource : IInitializable, IProductionCatalogLookup
    {
        private readonly IGameUnlockStateData _unlockState;
        private readonly IModuleSlotStackLimitLookup _stackLimit;
        private readonly IVanillaApiEvent _vanillaApiEvent;
        private readonly ReactiveProperty<ProductionCatalog> _current = new(ProductionCatalog.Empty);

        public IReadOnlyReactiveProperty<ProductionCatalog> Current => _current;

        public ProductionCatalog GetCurrent() => _current.Value;

        // 解放状態を ctor で受けると、その購読（ClientGameUnlockStateData）が先に登録され、組み直しは反映後の値を読む
        // Taking the unlock state in the ctor registers its subscription first, so rebuilds read the applied values
        public ProductionCatalogSource(IGameUnlockStateData unlockState, IModuleSlotStackLimitLookup stackLimit, IVanillaApiEvent vanillaApiEvent)
        {
            _unlockState = unlockState;
            _stackLimit = stackLimit;
            _vanillaApiEvent = vanillaApiEvent;
        }

        public void Initialize()
        {
            Rebuild();
            _vanillaApiEvent.SubscribeEventResponse(UnlockedEventPacket.EventTag, _ => Rebuild());
            _stackLimit.OnStackLimitChanged.Subscribe(_ => Rebuild());

            #region Internal

            void Rebuild()
            {
                _current.Value = ProductionCatalogFromMaster.Build(_unlockState, _stackLimit.CurrentStackLimit);
            }

            #endregion
        }
    }
}
```

スタック上限は `IModuleSlotStackLimitLookup`（`Game.Block.Interface.MachineUpgrade`）で受ける。`ClientModuleSlotStackLimitDatastore` は `MainGameModelRegistration.cs:97` でこの口としてだけ登録されていて具象では引けない。DI 登録は Task 5 の `ProductionPlannerGameUiRegistration` で行う（`IProductionCatalogLookup` としても引けるようにする）。`Catalog/` は 10 ファイルで満杯なので、口の interface は同じファイルに置く。

- [x] **Step 4: 偽の解放状態にブロックとアイテムを足す**

`FakeGameUnlockStateData.cs` の `BlockUnlockStateInfos`・`ItemUnlockStateInfos` を差し替え可能な辞書にし、口を 2 つ足す（既存の `SetMachineRecipe` は変えない）:

```csharp
        private readonly Dictionary<Guid, BlockUnlockStateInfo> _blocks = new();
        private readonly Dictionary<ItemId, ItemUnlockStateInfo> _items = new();

        public IReadOnlyDictionary<ItemId, ItemUnlockStateInfo> ItemUnlockStateInfos => _items;
        public IReadOnlyDictionary<Guid, BlockUnlockStateInfo> BlockUnlockStateInfos => _blocks;

        public void SetBlock(Guid blockGuid, bool unlocked)
        {
            _blocks[blockGuid] = new BlockUnlockStateInfo(blockGuid, unlocked);
        }

        public void SetItem(ItemId itemId, bool unlocked)
        {
            _items[itemId] = new ItemUnlockStateInfo(itemId, unlocked);
        }
```

- [x] **Step 5: カタログの組み立てのテストを書く**

`ProductionCatalogFromMasterTest.cs`（`forUnitTest` mod の値: `TestElectricMachine` `00000000-0000-0000-0000-000000000001` は電力 100・スロット 4、レシピ `bd3d4d7d-9c3b-4ae1-875b-950327eedd9d` は 1.5 秒で item1×3＋item2×1→item3×1、`TestElectricMiner` `…0006` は item1 を time 1、`ElectricPump` は液体 `00000000-0000-0000-1234-000000000001` を 10/4 秒、ベルトは全部 `sortPriority` 無しで `FastBelt` `7b3e1a10-0001-4000-8000-000000000013` が最速の直進 1 出口〈10 マス/秒〉、`BeltConveyorSplitter` `…00b1` は 10 マス/秒だが出口 3）:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.State.Recipe.Source;
using Client.Ui.State.ProductionPlanner.Catalog;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;

namespace Client.Tests.Ui.State.ProductionPlanner.Catalog
{
    public class ProductionCatalogFromMasterTest
    {
        private static readonly Guid TestElectricMachine = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private static readonly Guid TestElectricMiner = Guid.Parse("00000000-0000-0000-0000-000000000006");
        private static readonly Guid Recipe1 = Guid.Parse("bd3d4d7d-9c3b-4ae1-875b-950327eedd9d");
        private static readonly Guid Item1 = Guid.Parse("00000000-0000-0000-1234-000000000001");
        private static readonly Guid Item3 = Guid.Parse("00000000-0000-0000-1234-000000000003");
        private static readonly Guid FastBelt = Guid.Parse("7b3e1a10-0001-4000-8000-000000000013");
        private static readonly Guid BeltConveyorSplitter = Guid.Parse("00000000-0000-0000-0000-0000000000b1");
        private FakeGameUnlockStateData _unlock;

        [SetUp]
        public void SetUp()
        {
            // テスト用 mod をロードし、ブロック・アイテム・レシピを全部解放した偽を作る
            // Load the test mod and build a fake with every block, item and recipe unlocked
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _unlock = new FakeGameUnlockStateData();
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data) _unlock.SetBlock(block.BlockGuid, true);
            foreach (var itemId in MasterHolder.ItemMaster.GetItemAllIds()) _unlock.SetItem(itemId, true);
            foreach (var recipe in MasterHolder.MachineRecipesMaster.MachineRecipes.Data) _unlock.SetMachineRecipe(recipe.MachineRecipeGuid, true);
        }

        [Test]
        public void 解放済みのレシピは1回あたりの量と機械の定格で入る()
        {
            var catalog = ProductionCatalogFromMaster.Build(_unlock, 3);
            Assert.IsTrue(catalog.TryGetRecipe(Recipe1, out var recipe));
            Assert.AreEqual(1.5d, recipe.Seconds, 1e-9);
            Assert.AreEqual(3d, recipe.InputPerCraft(MaterialKey.Item(Item1)), 1e-9);
            Assert.AreEqual(1d, recipe.OutputPerCraft(MaterialKey.Item(Item3)), 1e-9);
            Assert.AreEqual(TestElectricMachine, recipe.Machine.BlockGuid);
            Assert.AreEqual(100d, ((ElectricPowerSpec)recipe.Machine.Power).Watts, 1e-9);
            Assert.AreEqual(4, recipe.Machine.ModuleSlotCount);
            Assert.AreEqual(3, catalog.ModuleStackLimit);
        }

        [Test]
        public void 未解放のレシピと未解放の機械のレシピは入らない()
        {
            _unlock.SetMachineRecipe(Recipe1, false);
            Assert.IsFalse(ProductionCatalogFromMaster.Build(_unlock, 3).TryGetRecipe(Recipe1, out _), "レシピが未解放");

            _unlock.SetMachineRecipe(Recipe1, true);
            _unlock.SetBlock(TestElectricMachine, false);
            Assert.IsFalse(ProductionCatalogFromMaster.Build(_unlock, 3).TryGetRecipe(Recipe1, out _), "機械が未解放");
        }

        [Test]
        public void 採掘機とポンプは毎分の取り方になる()
        {
            var catalog = ProductionCatalogFromMaster.Build(_unlock, 3);
            Assert.IsTrue(catalog.TryGetSource(TestElectricMiner, MaterialKey.Item(Item1), out var miner));
            Assert.AreEqual(60d, miner.PerMinutePerMachine, 1e-9);
            var water = catalog.SourcesFor(MaterialKey.Fluid(Item1));
            Assert.IsTrue(water.Any(s => Math.Abs(s.PerMinutePerMachine - 150d) < 1e-9), "ポンプは 10/4 秒 = 150/分");
        }

        [Test]
        public void ベルトは直進1出口だけで既定は同点なら最速()
        {
            var catalog = ProductionCatalogFromMaster.Build(_unlock, 3);
            Assert.IsFalse(catalog.TryGetBelt(BeltConveyorSplitter, out _), "分岐器は数えない");
            Assert.IsTrue(catalog.TryGetDefaultBelt(out var belt));
            Assert.AreEqual(FastBelt, belt.BlockGuid);
            Assert.AreEqual(600d, belt.ItemsPerMinute, 1e-3);
        }

        [Test]
        public void ブロックが1つも解放されていなければベルトの既定は無い()
        {
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data) _unlock.SetBlock(block.BlockGuid, false);
            var catalog = ProductionCatalogFromMaster.Build(_unlock, 3);
            Assert.IsFalse(catalog.TryGetDefaultBelt(out _));
            Assert.AreEqual(0, catalog.Belts.Count);
        }
    }
}
```

- [x] **Step 6: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^Client\.Tests\.Ui\.State\.(ProductionPlanner|Recipe)\."`
Expected: ErrorCount 0 / 全 PASS（`FakeGameUnlockStateData` を使う既存の Recipe のテストも通る）

- [x] **Step 7: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog moorestech_client/Assets/Scripts/Client.Tests/Ui/State/Recipe/Source/FakeGameUnlockStateData.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner
git commit -m "生産計画の計画モデルと、マスタと解放状態から組む生産カタログを足す"
```

### Task 2: 計算エンジン（工程の決定・需要の解・台数・動力・ベルト）

数値をテストで固定する。入力は Task 1 の `ProductionCatalog` と `ProductionPlanSnapshot` だけで、MasterHolder も解放状態も直接は読まない（モジュールの効果だけはサーバーの純粋計算 `MachineModuleEffect.Aggregate` を共用する。ゲーム内の機械と同じ式で数えるため）。

**Files:**
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ResolvedProcess.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ProcessResolver.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ProcessModifiers.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ProcessTable.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/DemandSolution.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/DemandSolver.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ProcessResult.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/PlanEdge.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ProductionPlanResult.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ProductionPlanCalculator.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/Rules/RecyclingRecipeFilter.cs`（`Calculation/` が 10 ファイルで満杯のためサブディレクトリ。名前空間は親と同じ `Client.Ui.State.ProductionPlanner.Calculation`）
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/Rules/ProcessMachineMath.cs`（同上）
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/ProductionCatalogFixture.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/ProcessResolverTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/DemandSolverTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/ProductionPlanCalculatorTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/ProductionPlanModuleTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/V8/ProductionPlanV8ConvergenceTest.cs`（`[Explicit]`。v8 実マスタ全解放で全品目を解く確認。Global Constraints の「テストの数値は v8 マスタに依存させない」の唯一の例外で、CI では走らない）

**Interfaces:**
- Consumes: Task 1 の `ProductionCatalog`・`ProductionRecipe`・`ProductionSource`・`ProductionBelt`・`ProductionModule`・`MachinePowerSpec` 系・`ProductionPlanSnapshot`・`PlanProcessSetting`・`PlanMachineChoice` 系・`PlanBeltChoice` 系・`MaterialKey`、`Game.Block.Blocks.Machine.Module.MachineModuleEffect.Aggregate(IReadOnlyList<MachineModuleEffect.EquippedModule>)`
- Produces（`Client.Ui.State.ProductionPlanner.Calculation`）:
  - `abstract class ResolvedProcess`（`MaterialKey Material`・`bool IsAuto`）と派生 `RecipeProcess(material, isAuto, ProductionRecipe recipe)`・`SourceProcess(material, isAuto, ProductionSource source)`・`SuppliedProcess(material)`・`LockedProcess(material)`。`ResolvedProcess` は `bool SameChoiceAs(ResolvedProcess other)` を持つ（候補の「選択中」判定）
  - `static class ProcessResolver`（`static ResolvedProcess Resolve(ProductionCatalog catalog, PlanProcessSetting setting)`・`static ResolvedProcess ResolveAuto(ProductionCatalog catalog, MaterialKey material)`〈自動が今選ぶもの。循環する候補を飛ばした最初の候補〉・`static IReadOnlyList<ResolvedProcess> ListCandidates(ProductionCatalog catalog, MaterialKey material)`〈自動の順位どおり。先頭が自動の選択とは限らない（循環する候補は自動では採らない）。「自動で選ばれる」の印は `ResolveAuto` と `SameChoiceAs` で付ける〉）
  - `static class RecyclingRecipeFilter`（`static bool FeedsWithoutConsuming(ProductionCatalog catalog, ProductionRecipe recipe, MaterialKey material)`〈入力から遡ってその素材へ戻る道が無いか、入力がすべてその素材を食わずに賄えるか。作り方の無い素材は得られると数えない〉）
  - `static class ProcessMachineMath`（`static int Ceiling(double)`・`static bool TryGetMachine(ResolvedProcess, out ProductionMachine)`・`static double RunRateFor(ResolvedProcess, double perMinute, ProcessModifiers)`・`static double MachineCount(ResolvedProcess, double runRate, ProcessModifiers)`・`static double OutputPerMinute(MaterialAmount output, ProcessModifiers, double runRate)`・`static IReadOnlyList<Guid> FitModules(IReadOnlyList<Guid> moduleItemGuids, int slotCount, bool allowQualityModule, ProductionCatalog catalog)`〈枠の数は呼び手が決める。右の列はサーバーの上限で頭打ちにした数を渡す〉。工程の機械・台数・切り上げ・モジュールの収まりの式の 1 か所で、グラフ・表・右の列・電力が共用する）
  - `readonly struct ProcessModifiers(double timeMultiplier, double powerMultiplier, double extraOutputChance)`（`static ProcessModifiers None`・`double YieldOf(MaterialKey)`〈アイテムは 1＋extra、液体は 1〉）
  - `sealed class ProcessTable(ProductionCatalog catalog, ProductionPlanSnapshot plan)`（`ResolvedProcess Get(MaterialKey)`・`ProcessModifiers ModifiersOf(MaterialKey)`・`ProductionBelt Belt`〈無ければ null ではなく `bool TryGetBelt(out ProductionBelt)`〉）
  - `enum DemandSolveStatus { Converged, NotConverged }`、`sealed class DemandSolution`（`DemandSolveStatus Status`・`IReadOnlyDictionary<MaterialKey, double> RunRate`〈レシピは毎分の加工回数、それ以外は毎分量〉・`IReadOnlyDictionary<MaterialKey, double> GrossDemand`・`IReadOnlyDictionary<MaterialKey, double> ByproductCredit`・`IReadOnlyList<MaterialKey> Materials`〈目標から近い順〉）
  - `static class DemandSolver`（`const int MaxIterations = 200`・`static DemandSolution Solve(IReadOnlyList<PlanTarget> targets, ProcessTable table)`。同じレシピに解決された素材どうしは稼働量を共有し、先に需要が見つかった素材の箱が機械を持つ〈判断記録 D21〉）
  - `sealed class ProcessPower(double electricWatts, double gearTorque, double gearRpm)`（`static ProcessPower None`）
  - `sealed class ProcessResult(ResolvedProcess process, double producedPerMinute, double demandPerMinute, double surplusPerMinute, double machineCount, ProcessPower power, bool isTarget)`（`int MachineCountCeiling`）
  - `abstract class EdgeBeltLoad`、`sealed class ItemBeltLoad(int belts)`・`sealed class NoBeltLoad`（`Instance`。ベルトが1種も解放されていない）・`sealed class FluidLoad`（`Instance`）、`enum PlanEdgeKind { Input, Byproduct }`、`sealed class PlanEdge(MaterialKey from, MaterialKey to, double perMinute, PlanEdgeKind kind, EdgeBeltLoad belt)`
  - `sealed class GearRpmTotal(double rpm, double torque)`、`sealed class PowerTotals(double electricWatts, IReadOnlyList<GearRpmTotal> gearByRpm)`（`double GearPower`＝Σトルク×回転数）
  - `sealed class ProductionPlanResult(DemandSolveStatus status, IReadOnlyList<ProcessResult> processes, IReadOnlyList<PlanEdge> edges, PowerTotals power, EdgeBeltSummary belt)`（`bool TryGetProcess(MaterialKey, out ProcessResult)`・`static ProductionPlanResult Empty`）。`EdgeBeltSummary` は `ProductionPlanResult.cs` 内の `sealed class EdgeBeltSummary(bool hasBelt, ProductionBelt belt, bool isAuto)`
  - `static class ProductionPlanCalculator`（`static ProductionPlanResult Calculate(ProductionCatalog catalog, ProductionPlanSnapshot plan)`）

- [x] **Step 1: 失敗するテストを書く（手で組んだカタログ）**

`ProductionCatalogFixture.cs`（鉱石→粉→インゴットの 3 段と、循環・発散・副産物・液体の小さなカタログを組む。数はこの fixture の中だけで決める）:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using Core.Master;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 計算エンジンのテスト用に手で組む生産カタログ
    /// Hand-built production catalogs for calculation-engine tests
    /// </summary>
    public static class ProductionCatalogFixture
    {
        public static readonly MaterialKey Ore = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a001"));
        public static readonly MaterialKey Dust = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a002"));
        public static readonly MaterialKey Ingot = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a003"));
        public static readonly MaterialKey Slag = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a004"));
        public static readonly MaterialKey Water = MaterialKey.Fluid(Guid.Parse("00000000-0000-0000-0000-00000000a005"));
        public static readonly MaterialKey EmptyTank = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a006"));
        public static readonly MaterialKey FullTank = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a007"));
        public static readonly MaterialKey Oxygen = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a008"));
        public static readonly MaterialKey Graphene = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a009"));
        public static readonly MaterialKey SpentIngot = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00a"));
        public static readonly MaterialKey Silicon = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00b"));
        public static readonly MaterialKey Wafer = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00c"));
        public static readonly MaterialKey FailedWafer = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00d"));
        public static readonly MaterialKey LayeredWafer = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00e"));
        public static readonly MaterialKey FailedDie = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a00f"));

        public static readonly ProductionMachine Miner = Machine(1, 0, new ElectricPowerSpec(50), 0);
        public static readonly ProductionMachine Crusher = Machine(2, 0, new ElectricPowerSpec(40), 0);
        public static readonly ProductionMachine Furnace = Machine(3, 0, new ElectricPowerSpec(30), 2);
        public static readonly ProductionMachine NewFurnace = Machine(4, 5, new GearPowerSpec(10, 100), 2);
        public static readonly ProductionMachine Pump = Machine(5, 0, NoPowerSpec.Instance, 0);

        public static readonly Guid CrushRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b001");
        public static readonly Guid SmeltRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b002");
        public static readonly Guid NewSmeltRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b003");
        public static readonly Guid NewSmeltFastRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b004");
        public static readonly Guid WetSmeltRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b005");
        public static readonly Guid RegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b031");
        public static readonly Guid SplitRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b041");
        public static readonly Guid SiliconRegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b051");
        public static readonly Guid SiliconFromDieRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b052");
        public static readonly Guid FailedFromWaferRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b054");

        // 採掘 60/分 → 粉砕 4 秒 1 鉱石→2 粉 → 精錬 8 秒 1 粉→2 インゴット
        // Mining 60/min → crushing 4 s 1 ore→2 dust → smelting 8 s 1 dust→2 ingot
        public static ProductionCatalog OreChain()
        {
            var recipes = new List<ProductionRecipe>
            {
                Recipe(CrushRecipe, Crusher, 4, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 2) }),
                Recipe(SmeltRecipe, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
            };
            return Catalog(recipes, new[] { new ProductionSource(Miner, Ore, 60) });
        }

        // 新しい炉（sortPriority 5）に、同じインゴットを作る遅いレシピと速いレシピがある
        // The newer furnace (sortPriority 5) has a slow and a fast recipe for the same ingot
        public static ProductionCatalog OreChainWithNewFurnace()
        {
            var recipes = new List<ProductionRecipe>
            {
                Recipe(CrushRecipe, Crusher, 4, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 2) }),
                Recipe(SmeltRecipe, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
                Recipe(NewSmeltRecipe, NewFurnace, 6, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
                Recipe(NewSmeltFastRecipe, NewFurnace, 3, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
            };
            return Catalog(recipes, new[] { new ProductionSource(Miner, Ore, 60) });
        }

        // 精錬が鉱滓を副産物に出し、水（液体）も使う。鉱滓は鉱石からも直接作れる（30/分で精錬より速く自動で選ばれる）
        // Smelting yields slag as a by-product and uses water (a fluid); slag can also be made from ore (30/min, auto-picked over smelting)
        public static ProductionCatalog WetSmeltWithSlag()
        {
            var recipes = new List<ProductionRecipe>
            {
                Recipe(CrushRecipe, Crusher, 4, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 2) }),
                Recipe(WetSmeltRecipe, Furnace, 8, new[] { Amount(Dust, 1), Amount(Water, 100) }, new[] { Amount(Ingot, 2), Amount(Slag, 1) }),
                Recipe(Guid.Parse("00000000-0000-0000-0000-00000000b006"), Crusher, 2, new[] { Amount(Ore, 1) }, new[] { Amount(Slag, 1) }),
            };
            return Catalog(recipes, new[] { new ProductionSource(Miner, Ore, 60), new ProductionSource(Pump, Water, 600) });
        }

        // 空タンク→満タン→（酸素＋空タンク）の往復（空タンクは酸素の副産物で賄える）
        // Empty tank → full tank → (oxygen + empty tank) round trip; empty tanks are covered by the oxygen by-product
        public static ProductionCatalog TankCycle()
        {
            var recipes = new List<ProductionRecipe>
            {
                Recipe(Guid.Parse("00000000-0000-0000-0000-00000000b011"), Crusher, 2, new[] { Amount(EmptyTank, 1) }, new[] { Amount(FullTank, 1) }),
                Recipe(Guid.Parse("00000000-0000-0000-0000-00000000b012"), Furnace, 2, new[] { Amount(FullTank, 1) }, new[] { Amount(Oxygen, 1), Amount(EmptyTank, 1) }),
            };
            return Catalog(recipes, Array.Empty<ProductionSource>());
        }

        // 鉱石チェーンに、インゴットを食って使用済みを出す工程と、新しい炉の再生（使用済み→インゴット）を足す（v8 の銅板と電気炉の形）
        // The ore chain plus a process that eats ingots and yields spent ones, and a newer-furnace regen (spent → ingot), like v8 copper plates
        public static ProductionCatalog RegenCycle()
        {
            var recipes = new List<ProductionRecipe>
            {
                Recipe(CrushRecipe, Crusher, 4, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 2) }),
                Recipe(SmeltRecipe, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
                Recipe(Guid.Parse("00000000-0000-0000-0000-00000000b032"), Crusher, 4, new[] { Amount(Ingot, 1) }, new[] { Amount(Graphene, 1), Amount(SpentIngot, 1) }),
                Recipe(RegenRecipe, NewFurnace, 2, new[] { Amount(SpentIngot, 1) }, new[] { Amount(Ingot, 1) }),
            };
            return Catalog(recipes, new[] { new ProductionSource(Miner, Ore, 60) });
        }

        // 部分解放の再生（v8 の金属シリコンの形）。失敗ウェハは作り方の無い 2 層ウェハからも作れるが、自動が選ぶのはシリコンを食うウェハの経路
        // Partial-unlock regen (like v8 metal silicon): failed wafers could come from a no-way layered wafer, but auto picks the silicon-eating wafer route
        public static ProductionCatalog PartialRegen()
        {
            var recipes = new List<ProductionRecipe>
            {
                Recipe(SiliconRegenRecipe, NewFurnace, 4, new[] { Amount(FailedWafer, 1) }, new[] { Amount(Silicon, 5) }),
                Recipe(SiliconFromDieRecipe, Crusher, 4, new[] { Amount(FailedDie, 1) }, new[] { Amount(Silicon, 1) }),
                Recipe(Guid.Parse("00000000-0000-0000-0000-00000000b053"), Furnace, 8, new[] { Amount(Silicon, 10) }, new[] { Amount(Wafer, 1) }),
                Recipe(FailedFromWaferRecipe, NewFurnace, 10, new[] { Amount(Wafer, 1) }, new[] { Amount(FailedWafer, 1) }),
                Recipe(Guid.Parse("00000000-0000-0000-0000-00000000b055"), Crusher, 15, new[] { Amount(LayeredWafer, 1) }, new[] { Amount(FailedWafer, 1) }),
            };
            return Catalog(recipes, new[] { new ProductionSource(Miner, FailedDie, 60) });
        }

        // 1 回で粉と鉱滓を 1 つずつ出す分離（v8 の精密切断機の形）
        // A splitter yielding one dust and one slag per craft (like v8's precision cutter)
        public static ProductionCatalog Splitter()
        {
            var recipes = new List<ProductionRecipe>
            {
                Recipe(SplitRecipe, Crusher, 2, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 1), Amount(Slag, 1) }),
            };
            return Catalog(recipes, new[] { new ProductionSource(Miner, Ore, 60) });
        }

        // 粉とインゴットが互いを 1:1 で要求し合い、需要が際限なく増える
        // Dust and ingot each require the other 1:1, so demand grows without bound
        public static ProductionCatalog DivergentCycle()
        {
            var recipes = new List<ProductionRecipe>
            {
                Recipe(Guid.Parse("00000000-0000-0000-0000-00000000b021"), Crusher, 1, new[] { Amount(Ingot, 1) }, new[] { Amount(Dust, 1) }),
                Recipe(Guid.Parse("00000000-0000-0000-0000-00000000b022"), Furnace, 1, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 1) }),
            };
            return Catalog(recipes, Array.Empty<ProductionSource>());
        }

        public static ProductionBelt Belt(int id, int sortPriority, double itemsPerMinute)
        {
            return new ProductionBelt(Guid.Parse($"00000000-0000-0000-0000-0000000c{id:D4}"), new BlockId(100 + id), sortPriority, itemsPerMinute);
        }

        public static ProductionCatalog WithBelts(ProductionCatalog source, IReadOnlyList<ProductionRecipe> recipes, IReadOnlyList<ProductionSource> sources, IReadOnlyList<ProductionBelt> belts)
        {
            return new ProductionCatalog(recipes, sources, belts, source.Modules, source.ModuleStackLimit, new HashSet<Guid>());
        }

        public static ProductionRecipe Recipe(Guid guid, ProductionMachine machine, double seconds, MaterialAmount[] inputs, MaterialAmount[] outputs)
        {
            return new ProductionRecipe(guid, machine, seconds, inputs, outputs);
        }

        public static MaterialAmount Amount(MaterialKey material, double amount) => new(material, amount);

        public static ProductionCatalog Catalog(IReadOnlyList<ProductionRecipe> recipes, IReadOnlyList<ProductionSource> sources)
        {
            return new ProductionCatalog(recipes, sources, new[] { Belt(1, 0, 120) }, Array.Empty<ProductionModule>(), 1, new HashSet<Guid>());
        }

        public static ProductionPlanSnapshot Plan(IReadOnlyList<PlanTarget> targets, IReadOnlyList<PlanProcessSetting> processes)
        {
            return new ProductionPlanSnapshot(Guid.Parse("00000000-0000-0000-0000-00000000d001"), "test", targets, AutoBeltChoice.Instance, processes, Array.Empty<PlanNodePosition>());
        }

        public static PlanTarget Target(MaterialKey item, double perMinute) => new(item.Guid, perMinute);

        private static ProductionMachine Machine(int id, int sortPriority, MachinePowerSpec power, int slots)
        {
            return new ProductionMachine(Guid.Parse($"00000000-0000-0000-0000-0000000e{id:D4}"), new BlockId(id), sortPriority, power, slots, false);
        }
    }
}
```

`ProcessResolverTest.cs`:

```csharp
using System;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    public class ProcessResolverTest
    {
        [Test]
        public void 自動はsortPriorityの大きい機械の中で毎分出力の多いレシピを選ぶ()
        {
            var process = ProcessResolver.Resolve(OreChainWithNewFurnace(), PlanProcessSetting.Default(Ingot));
            var recipe = (RecipeProcess)process;
            Assert.AreEqual(NewSmeltFastRecipe, recipe.Recipe.RecipeGuid);
            Assert.IsTrue(process.IsAuto);
        }

        [Test]
        public void 候補は自動の順で並び先頭が自動の選択と同じ()
        {
            var candidates = ProcessResolver.ListCandidates(OreChainWithNewFurnace(), Ingot);
            Assert.AreEqual(new[] { NewSmeltFastRecipe, NewSmeltRecipe, SmeltRecipe }, new[] { RecipeAt(0), RecipeAt(1), RecipeAt(2) });

            Guid RecipeAt(int index) => ((RecipeProcess)candidates[index]).Recipe.RecipeGuid;
        }

        [Test]
        public void 同じ機械で毎分出力も同じならGuidの順で決まる()
        {
            var tieA = System.Guid.Parse("00000000-0000-0000-0000-00000000f00a");
            var tieB = System.Guid.Parse("00000000-0000-0000-0000-00000000f00b");
            var catalog = Catalog(new[]
            {
                Recipe(tieB, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
                Recipe(tieA, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
            }, System.Array.Empty<Client.Ui.State.ProductionPlanner.Catalog.ProductionSource>());
            Assert.AreEqual(tieA, ((RecipeProcess)ProcessResolver.Resolve(catalog, PlanProcessSetting.Default(Ingot))).Recipe.RecipeGuid);
        }

        [Test]
        public void 手動のレシピは新しい機械があっても維持される()
        {
            var setting = new PlanProcessSetting(Ingot, new ManualRecipeChoice(SmeltRecipe), System.Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var process = ProcessResolver.Resolve(OreChainWithNewFurnace(), setting);
            Assert.AreEqual(SmeltRecipe, ((RecipeProcess)process).Recipe.RecipeGuid);
            Assert.IsFalse(process.IsAuto);
        }

        [Test]
        public void 取り方は採掘機で作り方も取り方も無ければ未解放()
        {
            Assert.IsInstanceOf<SourceProcess>(ProcessResolver.Resolve(OreChain(), PlanProcessSetting.Default(Ore)));
            Assert.IsInstanceOf<LockedProcess>(ProcessResolver.Resolve(OreChain(), PlanProcessSetting.Default(Slag)));
        }

        [Test]
        public void ここで止めると供給になり手動の機械より優先する()
        {
            var setting = new PlanProcessSetting(Dust, new ManualRecipeChoice(CrushRecipe), System.Array.Empty<Guid>(), ProcessEndpoint.Supply);
            Assert.IsInstanceOf<SuppliedProcess>(ProcessResolver.Resolve(OreChain(), setting));
        }

        [Test]
        public void 自動は採ると循環する再生レシピを飛ばして次の候補を選ぶ()
        {
            // 再生（使用済み→インゴット）は新しい炉で順位が上だが、使用済みはインゴットを食う工程からしか出ない
            // Regen ranks higher on the newer furnace, but spent ingots only come from a process that eats ingots
            var process = ProcessResolver.Resolve(RegenCycle(), PlanProcessSetting.Default(Ingot));
            Assert.AreEqual(SmeltRecipe, ((RecipeProcess)process).Recipe.RecipeGuid);
            Assert.AreEqual(RegenRecipe, ((RecipeProcess)ProcessResolver.ListCandidates(RegenCycle(), Ingot)[0]).Recipe.RecipeGuid, "候補の並びは順位どおりで、再生は先頭に残る");
        }

        [Test]
        public void 部分解放で作り方の無い素材を経てしか賄えない再生は自動で採らない()
        {
            // 失敗ウェハは未解放の 2 層ウェハからも作れるが、作り方の無い素材は得られると数えないので再生は飛ばす
            // Failed wafers could come from the locked layered wafer, but a material with no way is not obtainable, so regen is skipped
            Assert.AreEqual(SiliconFromDieRecipe, ((RecipeProcess)ProcessResolver.Resolve(PartialRegen(), PlanProcessSetting.Default(Silicon))).Recipe.RecipeGuid);
            Assert.AreEqual(FailedFromWaferRecipe, ((RecipeProcess)ProcessResolver.Resolve(PartialRegen(), PlanProcessSetting.Default(FailedWafer))).Recipe.RecipeGuid, "シリコンを食う経路でも、シリコンが外から得られるので順位どおり先頭を採る");
        }

        [Test]
        public void 素材へ戻る道の無い候補は入力に作り方が無くても順位どおり採る()
        {
            // 新しい炉の鉱滓→インゴットは鉱滓の作り方が無いが、インゴットへ戻る道も無くループしないので先頭のまま（未解放の箱で止まる）
            // The newer furnace's slag→ingot has no way to make slag, but no path back to ingot, so it cannot loop and stays first (stops at a locked box)
            var fromSlag = Guid.Parse("00000000-0000-0000-0000-00000000b061");
            var catalog = Catalog(new[]
            {
                Recipe(CrushRecipe, Crusher, 4, new[] { Amount(Ore, 1) }, new[] { Amount(Dust, 2) }),
                Recipe(SmeltRecipe, Furnace, 8, new[] { Amount(Dust, 1) }, new[] { Amount(Ingot, 2) }),
                Recipe(fromSlag, NewFurnace, 4, new[] { Amount(Slag, 1) }, new[] { Amount(Ingot, 2) }),
            }, new[] { new ProductionSource(Miner, Ore, 60) });
            Assert.AreEqual(fromSlag, ((RecipeProcess)ProcessResolver.Resolve(catalog, PlanProcessSetting.Default(Ingot))).Recipe.RecipeGuid);
        }

        [Test]
        public void 再生レシピも手動なら選べる()
        {
            var setting = new PlanProcessSetting(Ingot, new ManualRecipeChoice(RegenRecipe), System.Array.Empty<Guid>(), ProcessEndpoint.Produce);
            Assert.AreEqual(RegenRecipe, ((RecipeProcess)ProcessResolver.Resolve(RegenCycle(), setting)).Recipe.RecipeGuid);
        }

        [Test]
        public void 全候補が循環するなら先頭を採りログに出す()
        {
            // TankCycle は外からタンクを得る道が無く、空タンクの作り方は満タンを食う工程だけ
            // TankCycle has no outside source of tanks; the only way to an empty tank eats a full one
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("ProcessResolver.*loops"));
            Assert.IsInstanceOf<RecipeProcess>(ProcessResolver.Resolve(TankCycle(), PlanProcessSetting.Default(EmptyTank)));
        }

        [Test]
        public void 手動のレシピがカタログに無ければ未解放として出す()
        {
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("ProcessResolver"));
            var setting = new PlanProcessSetting(Ingot, new ManualRecipeChoice(NewSmeltRecipe), System.Array.Empty<Guid>(), ProcessEndpoint.Produce);
            Assert.IsInstanceOf<LockedProcess>(ProcessResolver.Resolve(OreChain(), setting));
        }
    }
}
```

`DemandSolverTest.cs`:

```csharp
using System;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    public class DemandSolverTest
    {
        [Test]
        public void 鉱石チェーンは目標から毎分の需要を逆算する()
        {
            var solution = Solve(OreChain(), Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            Assert.AreEqual(15d, solution.RunRate[Ingot], 1e-9, "精錬は毎分 15 回");
            Assert.AreEqual(7.5d, solution.RunRate[Dust], 1e-9, "粉砕は毎分 7.5 回");
            Assert.AreEqual(7.5d, solution.RunRate[Ore], 1e-9, "鉱石は毎分 7.5 個");
            Assert.AreEqual(new[] { Ingot, Dust, Ore }, solution.Materials);
        }

        [Test]
        public void 副産物は同素材の需要へ先に充当する()
        {
            // 目標は インゴット 30 と 鉱滓 20。精錬が 15 回で鉱滓 15 を出すので、鉱滓の工程は残り 5 だけ作る
            // Targets ingot 30 and slag 20; smelting 15 times yields 15 slag, so the slag process makes only the remaining 5
            var solution = Solve(WetSmeltWithSlag(), Plan(new[] { Target(Ingot, 30), Target(Slag, 20) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(15d, solution.ByproductCredit[Slag], 1e-9);
            Assert.AreEqual(5d, solution.RunRate[Slag], 1e-9);
            Assert.AreEqual(1500d, solution.RunRate[Water], 1e-9, "水は 15 回 × 100");
        }

        [Test]
        public void 往復する循環は収束する()
        {
            // TankCycle は全候補が循環するので自動は先頭を採る（ProcessResolver の警告が出る）。酸素だけなら往復で賄える
            // Every TankCycle candidate loops, so auto keeps the top one (ProcessResolver warns); oxygen alone is covered by the round trip
            var solution = Solve(TankCycle(), Plan(new[] { Target(Oxygen, 10) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            Assert.AreEqual(10d, solution.RunRate[FullTank], 1e-9);
            Assert.IsFalse(solution.RunRate.ContainsKey(EmptyTank), "空タンクは副産物で足りる");
        }

        [Test]
        public void 同じレシピの2出力を目標にすると稼働量を共有して収束する()
        {
            // 粉 10・鉱滓 20 → 分離は 20 回。持ち主は先に見つかった粉で、鉱滓は副産物で賄い、粉は 10 余る
            // Dust 10 and slag 20 → 20 splits; dust (found first) owns the run, slag is covered as a by-product and dust has 10 spare
            var solution = Solve(Splitter(), Plan(new[] { Target(Dust, 10), Target(Slag, 20) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            Assert.AreEqual(20d, solution.RunRate[Dust], 1e-9);
            Assert.IsFalse(solution.RunRate.ContainsKey(Slag), "鉱滓の箱は機械を持たない（二重に数えない）");
            Assert.AreEqual(20d, solution.RunRate[Ore], 1e-9);
        }

        [Test]
        public void 再生レシピを自動で避けると収束し手動で選ぶと未収束になる()
        {
            var auto = Solve(RegenCycle(), Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, auto.Status);
            Assert.AreEqual(5d, auto.RunRate[Ingot], 1e-9, "精錬 1 回 2 個");

            var regen = new PlanProcessSetting(Ingot, new ManualRecipeChoice(RegenRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            Assert.AreEqual(DemandSolveStatus.NotConverged, Solve(RegenCycle(), Plan(new[] { Target(Ingot, 10) }, new[] { regen })).Status);
        }

        [Test]
        public void 部分解放の再生を自動で避けると収束する()
        {
            // 旧い判定（作り方の無い素材を得られると数える）では再生を採り、シリコン→ウェハ→失敗ウェハ→シリコンが回って未収束だった
            // The old check (counting no-way materials as obtainable) took regen and silicon → wafer → failed wafer → silicon never converged
            var solution = Solve(PartialRegen(), Plan(new[] { Target(Silicon, 10) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            Assert.AreEqual(10d, solution.RunRate[Silicon], 1e-9, "失敗ダイ 1 個→シリコン 1 個を毎分 10 回");
            Assert.AreEqual(10d, solution.RunRate[FailedDie], 1e-9);
        }

        [Test]
        public void 発散する循環は打ち切って未収束を返す()
        {
            var solution = Solve(DivergentCycle(), Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.NotConverged, solution.Status);
        }

        [Test]
        public void 供給にした素材はその先を展開しない()
        {
            var supply = new PlanProcessSetting(Dust, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Supply);
            var solution = Solve(OreChain(), Plan(new[] { Target(Ingot, 30) }, new[] { supply }));
            Assert.AreEqual(15d, solution.RunRate[Dust], 1e-9, "供給は毎分量");
            Assert.IsFalse(solution.GrossDemand.ContainsKey(Ore));
        }

        private static DemandSolution Solve(Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog catalog, ProductionPlanSnapshot plan)
        {
            return DemandSolver.Solve(plan.Targets, new ProcessTable(catalog, plan));
        }
    }
}
```

`ProductionPlanCalculatorTest.cs`:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    public class ProductionPlanCalculatorTest
    {
        [Test]
        public void 台数は小数と切り上げを持ち電力は切り上げた台数で数える()
        {
            var result = ProductionPlanCalculator.Calculate(OreChain(), Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanProcessSetting>()));
            AssertCount(result, Ingot, 2.0, 2);
            AssertCount(result, Dust, 0.5, 1);
            AssertCount(result, Ore, 0.125, 1);
            // 炉 2 台 × 30 ＋ 粉砕機 1 台 × 40 ＋ 採掘機 1 台 × 50
            // Furnace 2 × 30 + crusher 1 × 40 + miner 1 × 50
            Assert.AreEqual(150d, result.Power.ElectricWatts, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot) && ingot.IsTarget);
        }

        [Test]
        public void 共通の中間素材は1工程に合算する()
        {
            var result = ProductionPlanCalculator.Calculate(OreChain(), Plan(new[] { Target(Ingot, 30), Target(Dust, 15) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(1, result.Processes.Count(p => p.Process.Material.Equals(Dust)));
            Assert.IsTrue(result.TryGetProcess(Dust, out var dust));
            Assert.AreEqual(30d, dust.DemandPerMinute, 1e-9, "精錬の 15 と目標の 15");
        }

        [Test]
        public void 矢印ごとにベルト本数を出し液体には出さない()
        {
            var result = ProductionPlanCalculator.Calculate(WetSmeltWithSlag(), Plan(new[] { Target(Ingot, 300) }, Array.Empty<PlanProcessSetting>()));
            var dustEdge = result.Edges.Single(e => e.From.Equals(Dust) && e.To.Equals(Ingot));
            Assert.AreEqual(150d, dustEdge.PerMinute, 1e-9);
            Assert.AreEqual(2, ((ItemBeltLoad)dustEdge.Belt).Belts, "150/分 ÷ 120/分 を切り上げ");
            Assert.IsInstanceOf<FluidLoad>(result.Edges.Single(e => e.From.Equals(Water)).Belt);
            var slagEdge = result.Edges.Single(e => e.From.Equals(Ingot) && e.To.Equals(Slag));
            Assert.AreEqual(PlanEdgeKind.Byproduct, slagEdge.Kind);
            Assert.IsTrue(result.TryGetProcess(Slag, out var slag));
            Assert.AreEqual(150d, slag.SurplusPerMinute, 1e-9, "誰も使わない鉱滓は余剰");
        }

        [Test]
        public void ベルトの既定はsortPriority最大で計画ごとに固定できる()
        {
            var baseCatalog = OreChain();
            var slow = Belt(2, 9, 60);
            var fast = Belt(3, 1, 600);
            var catalog = WithBelts(baseCatalog, RecipesOf(baseCatalog), baseCatalog.SourcesFor(Ore).ToList(), new[] { fast, slow });
            var plan = Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanProcessSetting>());
            Assert.AreEqual(slow.BlockGuid, ProductionPlanCalculator.Calculate(catalog, plan).Belt.Belt.BlockGuid);

            var fixedPlan = new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, new FixedBeltChoice(fast.BlockGuid), plan.Processes, plan.NodePositions);
            var result = ProductionPlanCalculator.Calculate(catalog, fixedPlan);
            Assert.AreEqual(fast.BlockGuid, result.Belt.Belt.BlockGuid);
            Assert.IsFalse(result.Belt.IsAuto);
        }

        [Test]
        public void 歯車機械は回転数ごとにトルクを合計する()
        {
            var result = ProductionPlanCalculator.Calculate(OreChainWithNewFurnace(), Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanProcessSetting>()));
            // 速いレシピ 3 秒で 15 回/分 → 0.75 台 → 1 台。トルク 10 を 100 rpm で
            // Fast recipe 3 s at 15 crafts/min → 0.75 machines → 1; torque 10 at 100 rpm
            var gear = result.Power.GearByRpm.Single();
            Assert.AreEqual(100d, gear.Rpm, 1e-9);
            Assert.AreEqual(10d, gear.Torque, 1e-9);
            Assert.AreEqual(1000d, result.Power.GearPower, 1e-9);
        }

        [Test]
        public void 未収束は状態で返し台数は打ち切り時点の値()
        {
            var result = ProductionPlanCalculator.Calculate(DivergentCycle(), Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.NotConverged, result.Status);
        }

        private static System.Collections.Generic.List<Client.Ui.State.ProductionPlanner.Catalog.ProductionRecipe> RecipesOf(Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog catalog)
        {
            return catalog.RecipesProducing(Dust).Concat(catalog.RecipesProducing(Ingot)).ToList();
        }

        private static void AssertCount(ProductionPlanResult result, MaterialKey material, double expected, int ceiling)
        {
            Assert.IsTrue(result.TryGetProcess(material, out var process), material.ToString());
            Assert.AreEqual(expected, process.MachineCount, 1e-9, material.ToString());
            Assert.AreEqual(ceiling, process.MachineCountCeiling, material.ToString());
        }
    }
}
```

`ProductionPlanModuleTest.cs`（モジュールの値は `forUnitTest` mod の `TestSpeedModule`〈速度 0.5・トレードオフ 0.5〉と `TestProductivityModule`〈生産性 1.0・トレードオフ 0.5〉を使う。スタック上限 1 で 1 スロット）:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation
{
    public class ProductionPlanModuleTest
    {
        private ProductionModule _speed;
        private ProductionModule _productivity;

        [SetUp]
        public void SetUp()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _speed = ModuleNamed("TestSpeedModule");
            _productivity = ModuleNamed("TestProductivityModule");
        }

        [Test]
        public void 速度モジュールは処理時間を縮め電力を増やす()
        {
            // 処理時間 1/1.5・電力 1.5 倍 → 炉 2.0 台が 1.333 台（2 台）、電力 2 × 30 × 1.5
            // Time ×1/1.5 and power ×1.5 → furnace 2.0 becomes 1.333 (2 machines), power 2 × 30 × 1.5
            var result = Calculate(_speed);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(4d / 3d, ingot.MachineCount, 1e-6);
            Assert.AreEqual(90d, ingot.Power.ElectricWatts, 1e-6);
        }

        [Test]
        public void 生産性モジュールはアイテムの出力を期待値で増やす()
        {
            // 追加出力の確率 1 で 1 回 4 個 → 7.5 回/分、処理時間 1.5 倍 → 1.5 台。粉の需要は半分の 7.5
            // Extra-output chance 1 gives 4 per craft → 7.5 crafts/min, time ×1.5 → 1.5 machines; dust demand halves to 7.5
            var result = Calculate(_productivity);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(1.5d, ingot.MachineCount, 1e-6);
            Assert.IsTrue(result.TryGetProcess(Dust, out var dust));
            Assert.AreEqual(7.5d, dust.DemandPerMinute, 1e-6);
        }

        [Test]
        public void 空の枠はログを出さず効果も無い()
        {
            // 枠 0 が空・枠 1 が速度モジュールなら、速度モジュール 1 つと同じ台数
            // Slot 0 empty and slot 1 a speed module gives the same count as one speed module
            var result = Calculate(_speed, new[] { Guid.Empty, _speed.ItemGuid });
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(4d / 3d, ingot.MachineCount, 1e-6);
            UnityEngine.TestTools.LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void 枠より多いモジュールは枠の数に切り詰め全部空なら既定の空の列にする()
        {
            // 炉は 2 枠。3 つ渡すと 2 つに切り、空の枠だけなら空の列（PlanProcessSetting.IsDefault になる）
            // The furnace has 2 slots; three become two, and empty-only becomes the empty list (PlanProcessSetting.IsDefault)
            var catalog = CatalogWith(_speed);
            Assert.AreEqual(2, ProcessMachineMath.FitModules(new[] { _speed.ItemGuid, _speed.ItemGuid, _speed.ItemGuid }, Furnace.ModuleSlotCount, Furnace.AllowQualityModule, catalog).Count);
            CollectionAssert.IsEmpty(ProcessMachineMath.FitModules(new[] { Guid.Empty, Guid.Empty }, Furnace.ModuleSlotCount, Furnace.AllowQualityModule, catalog));
            Assert.IsTrue(new PlanProcessSetting(Ingot, AutoMachineChoice.Instance, new[] { Guid.Empty, Guid.Empty }, ProcessEndpoint.Produce).IsDefault);
        }

        private ProductionPlanResult Calculate(ProductionModule module) => Calculate(module, new[] { module.ItemGuid });

        private ProductionPlanResult Calculate(ProductionModule module, Guid[] slots)
        {
            var catalog = CatalogWith(module);
            var setting = new PlanProcessSetting(Ingot, AutoMachineChoice.Instance, slots, ProcessEndpoint.Produce);
            return ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(Ingot, 30) }, new[] { setting }));
        }

        private static ProductionCatalog CatalogWith(ProductionModule module)
        {
            var source = OreChain();
            return new ProductionCatalog(source.RecipesProducing(Dust).Concat(source.RecipesProducing(Ingot)).ToList(), source.SourcesFor(Ore), source.Belts, new[] { module }, 1, new System.Collections.Generic.HashSet<Guid>());
        }

        private static ProductionModule ModuleNamed(string name)
        {
            var master = MasterHolder.ItemMaster.Items.Modules.Single(m => m.Name == name);
            return new ProductionModule(master.ItemGuid, MasterHolder.ItemMaster.GetItemId(master.ItemGuid), master);
        }
    }
}
```

`TestSpeedModule`・`TestProductivityModule` は forUnitTest の `items.json` の `modules` 節の `name`（アイテムの `itemGuid` は `00000000-0000-0000-1234-00000000000{1,2}`）。

- [x] **Step 2: テストが失敗することを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `ProcessResolver`・`DemandSolver`・`ProductionPlanCalculator` が無いコンパイルエラー

- [x] **Step 3: 工程の決定を書く**

`ResolvedProcess.cs`:

```csharp
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 素材1つの決まった作り方（レシピ・取り方・供給・未解放のどれか）
    /// The resolved way to obtain one material (recipe, source, supplied or locked)
    /// </summary>
    public abstract class ResolvedProcess
    {
        public MaterialKey Material { get; }
        public bool IsAuto { get; }

        protected ResolvedProcess(MaterialKey material, bool isAuto)
        {
            Material = material;
            IsAuto = isAuto;
        }

        public abstract bool SameChoiceAs(ResolvedProcess other);
    }

    public sealed class RecipeProcess : ResolvedProcess
    {
        public ProductionRecipe Recipe { get; }

        public RecipeProcess(MaterialKey material, bool isAuto, ProductionRecipe recipe) : base(material, isAuto)
        {
            Recipe = recipe;
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is RecipeProcess r && r.Recipe.RecipeGuid == Recipe.RecipeGuid;
    }

    public sealed class SourceProcess : ResolvedProcess
    {
        public ProductionSource Source { get; }

        public SourceProcess(MaterialKey material, bool isAuto, ProductionSource source) : base(material, isAuto)
        {
            Source = source;
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is SourceProcess s && s.Source.Machine.BlockGuid == Source.Machine.BlockGuid;
    }

    public sealed class SuppliedProcess : ResolvedProcess
    {
        public SuppliedProcess(MaterialKey material) : base(material, false)
        {
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is SuppliedProcess;
    }

    public sealed class LockedProcess : ResolvedProcess
    {
        public LockedProcess(MaterialKey material) : base(material, true)
        {
        }

        public override bool SameChoiceAs(ResolvedProcess other) => other is LockedProcess;
    }
}
```

`ProcessResolver.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 工程の設定と生産カタログから、その素材の作り方を決める
    /// Decides how a material is obtained from its process setting and the production catalog
    /// </summary>
    public static class ProcessResolver
    {
        public static ResolvedProcess Resolve(ProductionCatalog catalog, PlanProcessSetting setting)
        {
            // 「ここで止める」は機械の選択より優先する
            // "Stop here" takes precedence over the machine choice
            var material = setting.Material;
            if (setting.Endpoint == ProcessEndpoint.Supply) return new SuppliedProcess(material);

            switch (setting.Machine)
            {
                case ManualRecipeChoice manual:
                    if (catalog.TryGetRecipe(manual.RecipeGuid, out var recipe) && 0 < recipe.OutputPerCraft(material)) return new RecipeProcess(material, false, recipe);
                    return Unavailable($"manual recipe {manual.RecipeGuid}");
                case ManualSourceChoice manual:
                    if (catalog.TryGetSource(manual.BlockGuid, material, out var source)) return new SourceProcess(material, false, source);
                    return Unavailable($"manual source block {manual.BlockGuid}");
                default:
                    return ResolveAuto(catalog, material);
            }

            #region Internal

            ResolvedProcess Unavailable(string what)
            {
                // 手動で選んだものが今のカタログに無い。黙って自動へ替えず未解放として見せる
                // A manual pick is missing from the current catalog; show it as locked instead of silently switching to auto
                Debug.LogWarning($"[ProcessResolver] {what} for {material} is not available under the current unlock state; shown as locked");
                return new LockedProcess(material);
            }

            #endregion
        }

        public static ResolvedProcess ResolveAuto(ProductionCatalog catalog, MaterialKey material)
        {
            // 順位どおりに見て、採ると循環する（入力がこの素材を食う工程でしか賄えない）レシピは飛ばす。手動なら選べる
            // Walk in rank order and skip recipes that would loop (an input only obtainable by consuming this material); manual picks still allow them
            var candidates = ListCandidates(catalog, material);
            if (candidates.Count == 0) return new LockedProcess(material);
            foreach (var candidate in candidates)
            {
                if (candidate is not RecipeProcess recipe || RecyclingRecipeFilter.FeedsWithoutConsuming(catalog, recipe.Recipe, material)) return candidate;
            }

            // 全候補が循環する。先頭を採って計算を続け、需要が回り続ければ画面の「未収束」の帯で見え、ここでもログに残す
            // Every candidate loops: keep the top one, so a runaway demand shows the "not converged" banner, and log it here too
            Debug.LogWarning($"[ProcessResolver] every candidate for {material} loops back through a process that consumes it; auto keeps the top candidate");
            return candidates[0];
        }

        public static IReadOnlyList<ResolvedProcess> ListCandidates(ProductionCatalog catalog, MaterialKey material)
        {
            // 機械の sortPriority が大きい順 → 1 台あたり毎分出力の多い順 → Guid 順
            // Larger machine sortPriority first, then higher per-machine output, then Guid order
            var candidates = new List<(ResolvedProcess process, int priority, double perMinute, string key)>();
            foreach (var recipe in catalog.RecipesProducing(material)) candidates.Add((new RecipeProcess(material, true, recipe), recipe.Machine.SortPriority, recipe.PerMinutePerMachine(material), recipe.RecipeGuid.ToString()));
            foreach (var source in catalog.SourcesFor(material)) candidates.Add((new SourceProcess(material, true, source), source.Machine.SortPriority, source.PerMinutePerMachine, source.Machine.BlockGuid.ToString()));
            return candidates
                .OrderByDescending(c => c.priority)
                .ThenByDescending(c => c.perMinute)
                .ThenBy(c => c.key, StringComparer.Ordinal)
                .Select(c => c.process)
                .ToList();
        }
    }
}
```

`Rules/RecyclingRecipeFilter.cs`（裁定「再生レシピかどうか自動チェックし、ループに陥るなら採用しない」。判定は生産カタログだけで決まり、計画には依らない）:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 自動選定で再生レシピ（入力がその素材を食う工程でしか賄えずループに陥るもの）を見分ける
    /// Detects recycling recipes for auto selection (an input only obtainable by consuming the material, which loops)
    /// </summary>
    public static class RecyclingRecipeFilter
    {
        public static bool FeedsWithoutConsuming(ProductionCatalog catalog, ProductionRecipe recipe, MaterialKey material)
        {
            // 入力から遡れる素材を集め、その素材を食わずに得られるものを不動点で広げる
            // Collect materials reachable from the inputs, then grow the set obtainable without consuming the material to a fixed point
            var reachesMaterial = false;
            var reachable = CollectReachable();

            // 入力からこの素材へ戻る道が無ければループしようがない（未解放で止まるだけの候補も順位どおり採る）
            // With no path from the inputs back to this material it cannot loop (a candidate that only stops at locked materials keeps its rank)
            if (!reachesMaterial) return true;
            var obtainable = new HashSet<MaterialKey>();
            var changed = true;
            while (changed)
            {
                changed = false;
                foreach (var candidate in reachable)
                {
                    if (obtainable.Contains(candidate) || !IsObtainable(candidate)) continue;
                    obtainable.Add(candidate);
                    changed = true;
                }
            }
            return AllInputsIn(recipe);

            #region Internal

            HashSet<MaterialKey> CollectReachable()
            {
                var found = new HashSet<MaterialKey>();
                var queue = new Queue<MaterialKey>();
                foreach (var input in recipe.Inputs) queue.Enqueue(input.Material);
                while (0 < queue.Count)
                {
                    var next = queue.Dequeue();
                    if (next.Equals(material))
                    {
                        reachesMaterial = true;
                        continue;
                    }
                    if (!found.Add(next)) continue;
                    foreach (var producer in catalog.RecipesProducing(next))
                    {
                        foreach (var input in producer.Inputs) queue.Enqueue(input.Material);
                    }
                }
                return found;
            }

            bool IsObtainable(MaterialKey candidate)
            {
                // 採掘・ポンプか入力が全部得られるレシピがある。作り方の無い素材は数えない（数えると自動が別の経路を選んだときにループを見逃す）
                // Has a miner/pump or a fully fed recipe; no-way materials do not count (counting them misses loops when auto picks another route)
                if (0 < catalog.SourcesFor(candidate).Count) return true;
                foreach (var producer in catalog.RecipesProducing(candidate))
                {
                    if (AllInputsIn(producer)) return true;
                }
                return false;
            }

            bool AllInputsIn(ProductionRecipe target)
            {
                foreach (var input in target.Inputs)
                {
                    if (input.Material.Equals(material) || !obtainable.Contains(input.Material)) return false;
                }
                return true;
            }

            #endregion
        }
    }
}
```

v8 実マスタ全解放（ピン 09e983db と 4e5f167f）でこの判定と下の `DemandSolver` を Python へ逐語移植して確かめた: 機械レシピの出力 69 品目を各 10/分で解いて未収束 0（判定なしでは 13）、全候補が循環する素材 0、自動の選択が変わるのは 銅板（電気炉の再生→電気汎用工作装置）・空気タンク（ふいご付き精錬炉→原始的な加工機）・ゼオライト（同じ炉の再生→新規生成）の 3 品目。部分解放（v8 全解放から 電気炉の「砂＋石炭→金属シリコン」と EUV の「1層→2層パターンウェハ」を外す）でも、金属シリコンは失敗したパターンウェハの再生を飛ばして失敗したシリコンダイの経路（未解放の 2層パターンウェハで止まる）を採り収束する（作り方の無い素材を得られると数える旧い判定では再生を採り、金属シリコン→シリコンウェハ→…→失敗したパターンウェハ→金属シリコンが回って未収束だった）。機械レシピをランダムに 50〜90% 解放した 300 通りでも、未収束になった目標はすべて、連鎖の中に `ProcessResolver` の「全候補が循環」の警告が出る素材を含んでいた（警告なしの未収束は 0。旧い判定では 4 通り 20 目標）。forUnitTest のマスタでは自動の選択は旧い判定と 1 つも変わらない。実機での確認は Step 7 の `ProductionPlanV8ConvergenceTest`、部分解放の形は手で組んだ `PartialRegen` のテスト。

`Rules/ProcessMachineMath.cs`（台数・切り上げ・機械の引き当て・モジュールの収まりの式の 1 か所。グラフの箱・表の欄・右の列の候補・電力が全部ここを通る）:

```csharp
using System;
using System.Collections.Generic;
using Client.Ui.State.ProductionPlanner.Catalog;
using Mooresmaster.Model.ItemsModule;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 工程の機械・台数・切り上げ・モジュールの収まりを決める式の 1 か所
    /// Single home of the rules for a process's machine, count, round-up and module fit
    /// </summary>
    public static class ProcessMachineMath
    {
        // 浮動小数の誤差（2.0000000001 → 3）を避けて切り上げる。台数とベルト本数で共用
        // Round up while ignoring float noise (2.0000000001 must not become 3); shared by machine and belt counts
        public static int Ceiling(double value) => (int)Math.Ceiling(value - 1e-9);

        public static bool TryGetMachine(ResolvedProcess process, out ProductionMachine machine)
        {
            machine = process switch
            {
                RecipeProcess r => r.Recipe.Machine,
                SourceProcess s => s.Source.Machine,
                _ => null,
            };
            return machine != null;
        }

        // 毎分 perMinute を得るのに要る稼働量（レシピは毎分の加工回数、それ以外は毎分量）
        // Run rate needed for perMinute (crafts per minute for recipes, the amount itself otherwise)
        public static double RunRateFor(ResolvedProcess process, double perMinute, ProcessModifiers modifiers)
        {
            return process is RecipeProcess r ? perMinute / (r.Recipe.OutputPerCraft(process.Material) * modifiers.YieldOf(process.Material)) : perMinute;
        }

        // レシピは 毎分の回数×秒×時間倍率÷60、取り方は 毎分量÷1 台の毎分量。供給・未解放は機械を数えない
        // Recipes: crafts/min × seconds × time multiplier ÷ 60; sources: amount ÷ per-machine rate; supply and locked count none
        public static double MachineCount(ResolvedProcess process, double runRate, ProcessModifiers modifiers)
        {
            return process switch
            {
                RecipeProcess r => runRate * r.Recipe.Seconds * modifiers.TimeMultiplier / 60d,
                SourceProcess s => runRate / s.Source.PerMinutePerMachine,
                _ => 0d,
            };
        }

        // 出力 1 つの毎分量（追加出力はアイテムだけ）。需要の充当と矢印で共用
        // Per-minute amount of one output (extra output applies to items only); shared by crediting and arrows
        public static double OutputPerMinute(MaterialAmount output, ProcessModifiers modifiers, double runRate) => output.Amount * modifiers.YieldOf(output.Material) * runRate;

        // 呼び手が渡す枠の数に収める。超えた分は切り、効かない品質は空の枠、全部空なら空の列（既定）
        // Fit to the caller's slot count: cut the excess, empty ineffective quality slots, and all empty becomes the empty list (default)
        public static IReadOnlyList<Guid> FitModules(IReadOnlyList<Guid> moduleItemGuids, int slotCount, bool allowQualityModule, ProductionCatalog catalog)
        {
            var count = Math.Min(moduleItemGuids.Count, slotCount);
            var fitted = new Guid[count];
            var hasModule = false;
            for (var i = 0; i < count; i++)
            {
                var guid = moduleItemGuids[i];
                if (catalog.TryGetModule(guid, out var module) && !module.WorksOn(allowQualityModule)) guid = Guid.Empty;
                fitted[i] = guid;
                hasModule |= guid != Guid.Empty;
            }
            return hasModule ? fitted : Array.Empty<Guid>();
        }
    }
}
```

- [x] **Step 4: モジュールの倍率と工程表を書く**

`ProcessModifiers.cs`:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using Game.Block.Blocks.Machine.Module;
using Mooresmaster.Model.ItemsModule;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 工程に挿したモジュールの倍率（処理時間・電力・追加出力）
    /// Multipliers from the modules placed in a process (time, power, extra output)
    /// </summary>
    public readonly struct ProcessModifiers
    {
        public static readonly ProcessModifiers None = new(1d, 1d, 0d);

        public double TimeMultiplier { get; }
        public double PowerMultiplier { get; }
        public double ExtraOutputChance { get; }

        public ProcessModifiers(double timeMultiplier, double powerMultiplier, double extraOutputChance)
        {
            TimeMultiplier = timeMultiplier;
            PowerMultiplier = powerMultiplier;
            ExtraOutputChance = extraOutputChance;
        }

        // 追加出力はアイテムだけに効く（液体の出力は増えない）
        // Extra output applies to items only (fluid outputs do not grow)
        public double YieldOf(MaterialKey material) => material.Kind == MaterialKind.Item ? 1d + ExtraOutputChance : 1d;

        public static ProcessModifiers From(ProductionCatalog catalog, ProductionMachine machine, IReadOnlyList<System.Guid> moduleItemGuids)
        {
            // 1 スロットにスタック上限まで挿した前提。枠を超える分は数えず、空でないモジュールを捨てたときだけログへ（自動の機械が替わったときに起きる）
            // Assume full stacks per slot; entries beyond the slots are ignored, logged only when a real module is dropped (happens when auto switches machines)
            for (var i = machine.ModuleSlotCount; i < moduleItemGuids.Count; i++)
            {
                if (moduleItemGuids[i] == System.Guid.Empty) continue;
                Debug.LogWarning($"[ProcessModifiers] module {moduleItemGuids[i]} in slot {i} is beyond the {machine.ModuleSlotCount} slots of machine {machine.BlockGuid}; ignored in the calculation");
            }
            var equipped = new List<MachineModuleEffect.EquippedModule>();
            for (var i = 0; i < moduleItemGuids.Count && i < machine.ModuleSlotCount; i++)
            {
                // 空の枠（Guid.Empty）は飛ばす。保存の形は枠の数だけの Guid の列
                // Skip empty slots (Guid.Empty); the saved form is one Guid per slot
                if (moduleItemGuids[i] == System.Guid.Empty) continue;
                if (!catalog.TryGetModule(moduleItemGuids[i], out var module))
                {
                    Debug.LogWarning($"[ProcessModifiers] module {moduleItemGuids[i]} is not unlocked; ignored in the calculation");
                    continue;
                }
                // 品質を受けない機械の品質モジュールはゲームでも効かない（規則は ProductionModule.WorksOn の 1 か所）
                // A quality module on a machine that refuses it has no effect in the game either (rule lives in ProductionModule.WorksOn)
                if (!module.WorksOn(machine.AllowQualityModule))
                {
                    Debug.LogWarning($"[ProcessModifiers] quality module {module.ItemGuid} is not accepted by machine {machine.BlockGuid}; ignored in the calculation");
                    continue;
                }
                equipped.Add(new MachineModuleEffect.EquippedModule(module.Master, catalog.ModuleStackLimit));
            }
            if (equipped.Count == 0) return None;
            var effect = MachineModuleEffect.Aggregate(equipped);
            return new ProcessModifiers(effect.ProcessingTimeMultiplier, effect.PowerMultiplier, effect.ExtraOutputChance);
        }
    }
}
```

`ProcessTable.cs`（解は同じ素材を何度も引くので決定とモジュールを素材ごとに覚える）:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 1 回の計算の中で、素材ごとの工程とモジュール倍率を引く表
    /// Per-calculation table of each material's process and module multipliers
    /// </summary>
    public sealed class ProcessTable
    {
        private readonly ProductionCatalog _catalog;
        private readonly ProductionPlanSnapshot _plan;
        private readonly Dictionary<MaterialKey, ResolvedProcess> _processes = new();
        private readonly Dictionary<MaterialKey, ProcessModifiers> _modifiers = new();

        public ProcessTable(ProductionCatalog catalog, ProductionPlanSnapshot plan)
        {
            _catalog = catalog;
            _plan = plan;
        }

        public ResolvedProcess Get(MaterialKey material)
        {
            if (_processes.TryGetValue(material, out var cached)) return cached;
            var process = ProcessResolver.Resolve(_catalog, _plan.GetProcessSetting(material));
            _processes[material] = process;
            return process;
        }

        public ProcessModifiers ModifiersOf(MaterialKey material)
        {
            if (_modifiers.TryGetValue(material, out var cached)) return cached;
            var modifiers = Get(material) is RecipeProcess recipe ? ProcessModifiers.From(_catalog, recipe.Recipe.Machine, _plan.GetProcessSetting(material).ModuleItemGuids) : ProcessModifiers.None;
            _modifiers[material] = modifiers;
            return modifiers;
        }

        public bool TryGetBelt(out ProductionBelt belt, out bool isAuto)
        {
            // 固定したベルトが解放から外れていたら既定へ戻し、そのことをログに出す
            // If the fixed belt is no longer unlocked, fall back to the default and log it
            isAuto = _plan.Belt is AutoBeltChoice;
            if (_plan.Belt is FixedBeltChoice fixedBelt)
            {
                if (_catalog.TryGetBelt(fixedBelt.BlockGuid, out belt)) return true;
                Debug.LogWarning($"[ProcessTable] fixed belt {fixedBelt.BlockGuid} is not unlocked; counting with the default belt");
                isAuto = true;
            }
            return _catalog.TryGetDefaultBelt(out belt);
        }
    }
}
```

（Interfaces の `ProductionBelt Belt` はこの `TryGetBelt(out ProductionBelt, out bool isAuto)` を正とする。）

- [x] **Step 5: 需要の解を書く**

`DemandSolution.cs`:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    public enum DemandSolveStatus
    {
        Converged,
        NotConverged,
    }

    /// <summary>
    /// 需要の解。RunRate はレシピなら毎分の加工回数、それ以外は毎分量
    /// Demand solution; RunRate is crafts per minute for recipes, amount per minute otherwise
    /// </summary>
    public sealed class DemandSolution
    {
        public DemandSolveStatus Status { get; }
        public IReadOnlyDictionary<MaterialKey, double> RunRate { get; }
        public IReadOnlyDictionary<MaterialKey, double> GrossDemand { get; }
        public IReadOnlyDictionary<MaterialKey, double> ByproductCredit { get; }
        public IReadOnlyList<MaterialKey> Materials { get; }

        public DemandSolution(DemandSolveStatus status, IReadOnlyDictionary<MaterialKey, double> runRate, IReadOnlyDictionary<MaterialKey, double> grossDemand, IReadOnlyDictionary<MaterialKey, double> byproductCredit, IReadOnlyList<MaterialKey> materials)
        {
            Status = status;
            RunRate = runRate;
            GrossDemand = grossDemand;
            ByproductCredit = byproductCredit;
            Materials = materials;
        }
    }
}
```

`DemandSolver.cs`（不動点反復。循環があっても往復で賄えるなら収束し、需要が増え続けるなら 200 回で打ち切る。同じレシピに解決された素材は稼働量を共有する）:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 目標から各素材の毎分の稼働量を不動点反復で解く。同じレシピに解決された素材は 1 つの稼働量を共有する
    /// Solves per-minute run rates from the targets by fixed-point iteration; materials resolved to one recipe share one run rate
    /// </summary>
    public static class DemandSolver
    {
        public const int MaxIterations = 200;
        private const double Epsilon = 1e-9;

        public static DemandSolution Solve(IReadOnlyList<PlanTarget> targets, ProcessTable table)
        {
            var rate = new Dictionary<MaterialKey, double>();
            var order = new List<MaterialKey>();
            for (var iteration = 0; iteration < MaxIterations; iteration++)
            {
                // 今の稼働量から総需要と副産物を数え、正味の需要で次の稼働量を出す
                // Count gross demand and by-products from the current rates, then derive the next rates from net demand
                var (gross, credit, ownRecipeCredit) = Accumulate(rate);
                foreach (var material in gross.Keys) if (!order.Contains(material)) order.Add(material);
                var next = NextRates(gross, credit, ownRecipeCredit);
                if (IsSame(rate, next)) return new DemandSolution(DemandSolveStatus.Converged, next, gross, credit, Present(gross, credit));
                rate = next;
            }

            Debug.LogWarning($"[DemandSolver] demand did not converge in {MaxIterations} iterations (a recipe cycle needs more than it returns)");
            var (lastGross, lastCredit, _) = Accumulate(rate);
            return new DemandSolution(DemandSolveStatus.NotConverged, rate, lastGross, lastCredit, Present(lastGross, lastCredit));

            #region Internal

            (Dictionary<MaterialKey, double>, Dictionary<MaterialKey, double>, Dictionary<MaterialKey, double>) Accumulate(Dictionary<MaterialKey, double> current)
            {
                // ownRecipeCredit は「その素材自身と同じレシピ」から来た副産物（自分の稼働で賄う分なので需要から引かない）
                // ownRecipeCredit is by-product from the material's own recipe (covered by its own run, so not subtracted from demand)
                var gross = new Dictionary<MaterialKey, double>();
                var credit = new Dictionary<MaterialKey, double>();
                var ownRecipeCredit = new Dictionary<MaterialKey, double>();
                foreach (var target in targets) Add(gross, MaterialKey.Item(target.ItemGuid), target.PerMinute);
                foreach (var (material, runRate) in current)
                {
                    // レシピだけが入力を要求し副産物を出す（取り方・供給・未解放はそこで止まる）
                    // Only recipes demand inputs and yield by-products (sources, supply and locked stop there)
                    if (table.Get(material) is not RecipeProcess recipe) continue;
                    var modifiers = table.ModifiersOf(material);
                    foreach (var input in recipe.Recipe.Inputs) Add(gross, input.Material, input.Amount * runRate);
                    foreach (var output in recipe.Recipe.Outputs)
                    {
                        if (output.Material.Equals(material)) continue;
                        var amount = ProcessMachineMath.OutputPerMinute(output, modifiers, runRate);
                        Add(credit, output.Material, amount);
                        if (table.Get(output.Material) is RecipeProcess other && other.Recipe.RecipeGuid == recipe.Recipe.RecipeGuid) Add(ownRecipeCredit, output.Material, amount);
                    }
                }
                return (gross, credit, ownRecipeCredit);
            }

            Dictionary<MaterialKey, double> NextRates(Dictionary<MaterialKey, double> gross, Dictionary<MaterialKey, double> credit, Dictionary<MaterialKey, double> ownRecipeCredit)
            {
                // 同じレシピの素材は、先に見つかった素材（持ち主）の稼働量にまとめ、各素材の必要回数の最大を採る
                // Materials of one recipe share the run rate of the first-found one (the owner), taking the largest required crafts
                var next = new Dictionary<MaterialKey, double>();
                var runsByRecipe = new Dictionary<Guid, double>();
                var ownerByRecipe = new Dictionary<Guid, MaterialKey>();
                foreach (var material in order)
                {
                    if (!gross.TryGetValue(material, out var demand)) continue;
                    var process = table.Get(material);
                    if (process is not RecipeProcess recipe)
                    {
                        var rest = demand - Value(credit, material);
                        if (Epsilon < rest) next[material] = rest;
                        continue;
                    }
                    var need = demand - (Value(credit, material) - Value(ownRecipeCredit, material));
                    if (need <= Epsilon) continue;
                    var guid = recipe.Recipe.RecipeGuid;
                    if (!ownerByRecipe.TryGetValue(guid, out var owner)) ownerByRecipe[guid] = owner = material;
                    var runs = ProcessMachineMath.RunRateFor(process, need, table.ModifiersOf(owner));
                    runsByRecipe[guid] = Math.Max(Value(runsByRecipe, guid), runs);
                }
                foreach (var (guid, runs) in runsByRecipe) next[ownerByRecipe[guid]] = runs;
                return next;
            }

            bool IsSame(Dictionary<MaterialKey, double> a, Dictionary<MaterialKey, double> b)
            {
                if (a.Count != b.Count) return false;
                foreach (var (material, value) in b)
                {
                    if (!a.TryGetValue(material, out var previous) || Epsilon * Math.Max(1d, Math.Abs(value)) < Math.Abs(previous - value)) return false;
                }
                return true;
            }

            List<MaterialKey> Present(Dictionary<MaterialKey, double> gross, Dictionary<MaterialKey, double> credit)
            {
                // 目標を先頭に、需要が見つかった順（目標から近い順）、最後に誰も使わない副産物（余剰の箱）
                // Targets first, then discovery order (closest first), then unused by-products (surplus boxes)
                var materials = new List<MaterialKey>();
                foreach (var target in targets)
                {
                    var key = MaterialKey.Item(target.ItemGuid);
                    if (!materials.Contains(key)) materials.Add(key);
                }
                foreach (var material in order) if (!materials.Contains(material)) materials.Add(material);
                foreach (var material in gross.Keys) if (!materials.Contains(material)) materials.Add(material);
                foreach (var material in credit.Keys) if (!materials.Contains(material)) materials.Add(material);
                return materials;
            }

            #endregion
        }

        private static void Add(Dictionary<MaterialKey, double> map, MaterialKey material, double amount)
        {
            map[material] = Value(map, material) + amount;
        }

        private static double Value<TKey>(Dictionary<TKey, double> map, TKey key) => map.TryGetValue(key, out var value) ? value : 0d;
    }
}
```

同じレシピに解決された 2 つ目以降の素材は稼働量を持たず（`RunRate` に載らない）、持ち主の箱からの副産物の矢印で賄われる。箱は素材ごとに 1 つのまま（R15）で、機械と電力は持ち主の箱だけが数える（二重に数えない。判断記録 D21）。持ち主のモジュール倍率がその稼働の全出力に効く。

`DemandSolverTest` の「鉱石チェーン」で `Materials` が `Ingot, Dust, Ore` になるのは、反復 1 回目で Ingot、2 回目で Dust、3 回目で Ore が `order` に入るため。

- [x] **Step 6: 結果の型と計算の本体を書く**

`ProcessResult.cs`:

```csharp
using System;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 工程1つの動力（電気は W、歯車はトルクと回転数）
    /// One process's drive (electric W, gear torque and rpm)
    /// </summary>
    public sealed class ProcessPower
    {
        public static readonly ProcessPower None = new(0d, 0d, 0d);

        public double ElectricWatts { get; }
        public double GearTorque { get; }
        public double GearRpm { get; }

        public ProcessPower(double electricWatts, double gearTorque, double gearRpm)
        {
            ElectricWatts = electricWatts;
            GearTorque = gearTorque;
            GearRpm = gearRpm;
        }
    }

    /// <summary>
    /// 工程1つの計算結果（毎分量・台数・動力・余剰）
    /// One process's result (per-minute amounts, machine count, drive, surplus)
    /// </summary>
    public sealed class ProcessResult
    {
        public ResolvedProcess Process { get; }
        public double ProducedPerMinute { get; }
        public double DemandPerMinute { get; }
        public double SurplusPerMinute { get; }
        public double MachineCount { get; }
        public ProcessPower Power { get; }
        public bool IsTarget { get; }

        public ProcessResult(ResolvedProcess process, double producedPerMinute, double demandPerMinute, double surplusPerMinute, double machineCount, ProcessPower power, bool isTarget)
        {
            Process = process;
            ProducedPerMinute = producedPerMinute;
            DemandPerMinute = demandPerMinute;
            SurplusPerMinute = surplusPerMinute;
            MachineCount = machineCount;
            Power = power;
            IsTarget = isTarget;
        }

        // 切り上げは ProcessMachineMath の 1 か所（表・右の列・電力と同じ式）
        // Rounding up goes through ProcessMachineMath (the same rule as tables, the side column and power)
        public int MachineCountCeiling => ProcessMachineMath.Ceiling(MachineCount);
    }
}
```

`PlanEdge.cs`:

```csharp
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    public enum PlanEdgeKind
    {
        Input,
        Byproduct,
    }

    /// <summary>
    /// 矢印1本に載せるベルトの負荷
    /// Belt load shown on one arrow
    /// </summary>
    public abstract class EdgeBeltLoad
    {
    }

    public sealed class ItemBeltLoad : EdgeBeltLoad
    {
        public int Belts { get; }

        public ItemBeltLoad(int belts)
        {
            Belts = belts;
        }
    }

    public sealed class NoBeltLoad : EdgeBeltLoad
    {
        public static readonly NoBeltLoad Instance = new();

        private NoBeltLoad()
        {
        }
    }

    public sealed class FluidLoad : EdgeBeltLoad
    {
        public static readonly FluidLoad Instance = new();

        private FluidLoad()
        {
        }
    }

    /// <summary>
    /// 素材の箱から箱への流れ（入力は 供給側→使う側、副産物は 作る側→副産物）
    /// Flow between material boxes (inputs supplier→consumer, by-products producer→by-product)
    /// </summary>
    public sealed class PlanEdge
    {
        public MaterialKey From { get; }
        public MaterialKey To { get; }
        public double PerMinute { get; }
        public PlanEdgeKind Kind { get; }
        public EdgeBeltLoad Belt { get; }

        public PlanEdge(MaterialKey from, MaterialKey to, double perMinute, PlanEdgeKind kind, EdgeBeltLoad belt)
        {
            From = from;
            To = to;
            PerMinute = perMinute;
            Kind = kind;
            Belt = belt;
        }
    }
}
```

`ProductionPlanResult.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    public sealed class GearRpmTotal
    {
        public double Rpm { get; }
        public double Torque { get; }

        public GearRpmTotal(double rpm, double torque)
        {
            Rpm = rpm;
            Torque = torque;
        }
    }

    public sealed class PowerTotals
    {
        public double ElectricWatts { get; }
        public IReadOnlyList<GearRpmTotal> GearByRpm { get; }
        public double GearPower => GearByRpm.Sum(g => g.Rpm * g.Torque);

        public PowerTotals(double electricWatts, IReadOnlyList<GearRpmTotal> gearByRpm)
        {
            ElectricWatts = electricWatts;
            GearByRpm = gearByRpm;
        }
    }

    public sealed class EdgeBeltSummary
    {
        public bool HasBelt { get; }
        public ProductionBelt Belt { get; }
        public bool IsAuto { get; }

        public EdgeBeltSummary(bool hasBelt, ProductionBelt belt, bool isAuto)
        {
            HasBelt = hasBelt;
            Belt = belt;
            IsAuto = isAuto;
        }
    }

    /// <summary>
    /// 計画1件の計算結果
    /// Calculation result of one plan
    /// </summary>
    public sealed class ProductionPlanResult
    {
        public static readonly ProductionPlanResult Empty = new(DemandSolveStatus.Converged, Array.Empty<ProcessResult>(), Array.Empty<PlanEdge>(), new PowerTotals(0d, Array.Empty<GearRpmTotal>()), new EdgeBeltSummary(false, null, true));

        public DemandSolveStatus Status { get; }
        public IReadOnlyList<ProcessResult> Processes { get; }
        public IReadOnlyList<PlanEdge> Edges { get; }
        public PowerTotals Power { get; }
        public EdgeBeltSummary Belt { get; }

        public ProductionPlanResult(DemandSolveStatus status, IReadOnlyList<ProcessResult> processes, IReadOnlyList<PlanEdge> edges, PowerTotals power, EdgeBeltSummary belt)
        {
            Status = status;
            Processes = processes;
            Edges = edges;
            Power = power;
            Belt = belt;
        }

        public bool TryGetProcess(MaterialKey material, out ProcessResult process)
        {
            process = Processes.FirstOrDefault(p => p.Process.Material.Equals(material));
            return process != null;
        }
    }
}
```

`EdgeBeltSummary` の `Belt` は `HasBelt == false` のとき null。読む側は必ず `HasBelt` を先に見る（Task 6 のベルト欄だけが読む）。

`ProductionPlanCalculator.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 計画1件を解き、工程ごとの台数・動力と矢印ごとのベルト本数を出す
    /// Solves one plan into per-process machine counts and drive, and per-arrow belt counts
    /// </summary>
    public static class ProductionPlanCalculator
    {
        public static ProductionPlanResult Calculate(ProductionCatalog catalog, ProductionPlanSnapshot plan)
        {
            var table = new ProcessTable(catalog, plan);
            var solution = DemandSolver.Solve(plan.Targets, table);
            var hasBelt = table.TryGetBelt(out var belt, out var beltIsAuto);
            var targets = new HashSet<MaterialKey>(plan.Targets.Select(t => MaterialKey.Item(t.ItemGuid)));

            var processes = solution.Materials.Select(BuildProcess).ToList();
            return new ProductionPlanResult(solution.Status, processes, BuildEdges(), SumPower(), new EdgeBeltSummary(hasBelt, belt, beltIsAuto));

            #region Internal

            ProcessResult BuildProcess(MaterialKey material)
            {
                // 作った量は 稼働量×1 回の出力（取り方などは稼働量そのもの）。余剰は 作った量＋副産物−需要
                // Produced is run rate × output per craft (or the run rate itself); surplus is produced + by-products − demand
                var process = table.Get(material);
                var runRate = Value(solution.RunRate, material);
                var demand = Value(solution.GrossDemand, material);
                var modifiers = table.ModifiersOf(material);
                var produced = process is RecipeProcess r ? runRate * r.Recipe.OutputPerCraft(material) * modifiers.YieldOf(material) : runRate;
                var surplus = Math.Max(0d, produced + Value(solution.ByproductCredit, material) - demand);
                var count = ProcessMachineMath.MachineCount(process, runRate, modifiers);
                return new ProcessResult(process, produced, demand, surplus < 1e-9 ? 0d : surplus, count, Power(process, count, modifiers), targets.Contains(material));
            }

            List<PlanEdge> BuildEdges()
            {
                var edges = new List<PlanEdge>();
                foreach (var material in solution.Materials)
                {
                    if (table.Get(material) is not RecipeProcess recipe) continue;
                    var runRate = Value(solution.RunRate, material);
                    if (runRate <= 0d) continue;
                    var modifiers = table.ModifiersOf(material);
                    foreach (var input in recipe.Recipe.Inputs) edges.Add(Edge(input.Material, material, input.Amount * runRate, PlanEdgeKind.Input));
                    foreach (var output in recipe.Recipe.Outputs)
                    {
                        if (!output.Material.Equals(material)) edges.Add(Edge(material, output.Material, ProcessMachineMath.OutputPerMinute(output, modifiers, runRate), PlanEdgeKind.Byproduct));
                    }
                }
                return edges;
            }

            PlanEdge Edge(MaterialKey from, MaterialKey to, double perMinute, PlanEdgeKind kind)
            {
                // ベルトは運ぶ素材がアイテムの矢印にだけ数える
                // Belts are counted only on arrows that carry items
                var carried = kind == PlanEdgeKind.Input ? from : to;
                EdgeBeltLoad load = carried.Kind == MaterialKind.Fluid ? FluidLoad.Instance
                    : hasBelt ? new ItemBeltLoad(ProcessMachineMath.Ceiling(perMinute / belt.ItemsPerMinute))
                    : NoBeltLoad.Instance;
                return new PlanEdge(from, to, perMinute, kind, load);
            }

            PowerTotals SumPower()
            {
                var gear = processes.Where(p => 0d < p.Power.GearTorque)
                    .GroupBy(p => p.Power.GearRpm)
                    .OrderBy(g => g.Key)
                    .Select(g => new GearRpmTotal(g.Key, g.Sum(p => p.Power.GearTorque)))
                    .ToList();
                return new PowerTotals(processes.Sum(p => p.Power.ElectricWatts), gear);
            }

            #endregion
        }

        private static ProcessPower Power(ResolvedProcess process, double count, ProcessModifiers modifiers)
        {
            // 電力は切り上げた台数で数える（稼働率で割り引かない。裁定「切り上げた台数で数える」）
            // Drive is counted on the rounded-up machine count (not discounted by utilisation; ruling "count rounded-up machines")
            if (!ProcessMachineMath.TryGetMachine(process, out var machine)) return ProcessPower.None;
            var ceiling = ProcessMachineMath.Ceiling(count);
            return machine.Power switch
            {
                ElectricPowerSpec e => new ProcessPower(ceiling * e.Watts * modifiers.PowerMultiplier, 0d, 0d),
                GearPowerSpec g => new ProcessPower(0d, ceiling * g.Torque * modifiers.PowerMultiplier, g.Rpm),
                _ => ProcessPower.None,
            };
        }

        private static double Value(IReadOnlyDictionary<MaterialKey, double> map, MaterialKey material) => map.TryGetValue(material, out var value) ? value : 0d;
    }
}
```

台数・電力・ベルト本数の切り上げは全部 `ProcessMachineMath.Ceiling` を通す（Task 7 の表・Task 8 の右の列も同じ）。

`V8/ProductionPlanV8ConvergenceTest.cs`（`[Explicit]`。裁定「ループに陥るなら採用しない」を v8 の実データで閉じる確認。サーバーのディレクトリは環境変数 `MOORES_PP_V8_SERVER_DIR`〈`<master のピン worktree>/server_v8`〉で受け、無ければ黙って通さず失敗する）:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.State.Recipe.Source;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.V8
{
    /// <summary>
    /// v8 実マスタ全解放で、機械レシピの出力になる全品目を 10/分で解き、既定の自動選定で未収束が 0 件であることを確かめる
    /// With the real v8 master fully unlocked, solves every machine-recipe output at 10/min and checks the default auto selection never fails to converge
    /// </summary>
    [Explicit("v8 の実マスタを読む確認。MOORES_PP_V8_SERVER_DIR を設定して手で流す")]
    public class ProductionPlanV8ConvergenceTest
    {
        private const string ServerDirVariable = "MOORES_PP_V8_SERVER_DIR";

        [TearDown]
        public void RestoreTestMaster()
        {
            // 後続のテストが forUnitTest のマスタを前提にするので戻す
            // Later tests assume the forUnitTest master, so restore it
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [Test]
        public void v8全解放で全品目が既定の自動選定で収束する()
        {
            // マスタの場所が無ければ失敗させる（黙って通すと確認したことにならない）
            // Fail when the master location is missing (passing silently would not be a check)
            var serverDir = Environment.GetEnvironmentVariable(ServerDirVariable);
            if (string.IsNullOrEmpty(serverDir)) Assert.Fail($"{ServerDirVariable} is not set; point it at <master pin worktree>/server_v8");
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(serverDir));

            var unlock = new FakeGameUnlockStateData();
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data) unlock.SetBlock(block.BlockGuid, true);
            foreach (var itemId in MasterHolder.ItemMaster.GetItemAllIds()) unlock.SetItem(itemId, true);
            foreach (var recipe in MasterHolder.MachineRecipesMaster.MachineRecipes.Data) unlock.SetMachineRecipe(recipe.MachineRecipeGuid, true);
            var catalog = ProductionCatalogFromMaster.Build(unlock, 1);

            // 機械レシピのアイテム出力を 1 品目ずつ目標にして解く
            // Solve each machine-recipe item output as the only target
            var outputs = MasterHolder.MachineRecipesMaster.MachineRecipes.Data.SelectMany(r => r.OutputItems).Select(o => o.ItemGuid).Distinct().ToList();
            var notConverged = new List<string>();
            foreach (var itemGuid in outputs)
            {
                var plan = new ProductionPlanSnapshot(Guid.NewGuid(), "v8", new[] { new PlanTarget(itemGuid, 10) }, AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanNodePosition>());
                if (ProductionPlanCalculator.Calculate(catalog, plan).Status == DemandSolveStatus.NotConverged) notConverged.Add(MasterHolder.ItemMaster.GetItemMaster(itemGuid).Name);
            }
            CollectionAssert.IsEmpty(notConverged, $"{outputs.Count} 品目中 {notConverged.Count} 品目が未収束: {string.Join(", ", notConverged)}");
        }
    }
}
```

- [x] **Step 7: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^(?!.*\.Calculation\.V8)Client\.Tests\.Ui\.State\.ProductionPlanner\."`
Expected: ErrorCount 0 / 全 PASS。期待値が合わないときは期待値を書き換えず、式（上のコメントの式）とテストのどちらが ADR と食い違うかを確かめてから直す。

続けて v8 の確認（`[Explicit]` なので名前で指して流す）。環境変数は Editor のプロセスで読むので、`uloop execute-dynamic-code` で同じプロセスへ設定してから流す。ピンは `.moorestech-external-revisions.json` の moorestech_master の commitHash（今は `09e983db`）の worktree を使う（無ければ Global Constraints の手順で作る）:

```bash
uloop execute-dynamic-code --project-path ./moorestech_client --code 'System.Environment.SetEnvironmentVariable("MOORES_PP_V8_SERVER_DIR", "/Users/sakastudio/hermes-agent/data/worktrees/moorestech_master/pin-09e983db/server_v8"); return "set";'
uloop run-tests --project-path ./moorestech_client --filter-type class --filter-value "Client.Tests.Ui.State.ProductionPlanner.Calculation.V8.ProductionPlanV8ConvergenceTest"
```

Expected: 実行数 1 / PASS（未収束 0）。実行数 0 で通ったときは確かめたことにならない（class フィルタがフィクスチャに当たらなかった）ので、`--filter-type regex --filter-value "^Client\.Tests\.Ui\.State\.ProductionPlanner\.Calculation\.V8\."` で流し直して実行数 1 を確かめる。落ちたら失敗文の品目名を見て、`RecyclingRecipeFilter` が見逃した循環か、ゲームとして作れない連鎖（外から得られない素材）かを切り分ける。判定を緩めて通さない。

- [x] **Step 8: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation
git commit -m "生産計画の計算エンジン（自動選定・需要の解・台数・動力・ベルト本数）を足す"
```

### Task 3: サーバーの計画データストア・セーブ（版 12→13）・編集プロトコル・放送イベント

実装時の確認（R4・D8・D10）: 作成と更新を分ける。通信・データストアの実装は `CreateNew`／`Create`、`CreateUpdate`／`Update`、`CreateDelete`／`Delete`。削除済みの計画への更新は `NotFound` で放送しない。残る計画の更新同士は後着が勝つ。ロード経路では計画の要素ごとに不正な JSON を警告して除き、正常な計画を最大64件復元する。下の Upsert の見本はこの実装時の確認を優先する。

計画をワールドに保存し、全員へ配る。`moorestech-save-migration` スキルの手順を先に読む。前例は `Game.Blueprint`（ワールド共有の名前付き一覧・`IBlueprintDatastore`）と `Game.Hotbar`（Lookup/Mutation 分離・イベントで返す）。

**Files:**
- Create: `moorestech_server/Assets/Scripts/Game.ProductionPlan/Game.ProductionPlan.asmdef`（`Game.Blueprint.asmdef` を写し、references は `UniRx` と `Newtonsoft.Json` 相当の参照〈`Game.Blueprint.asmdef` で JSON 属性が通っている参照そのまま〉だけにする。`.meta` は Unity に作らせる）
- Create: `moorestech_server/Assets/Scripts/Game.ProductionPlan/ProductionPlanJsonObject.cs`
- Create: `moorestech_server/Assets/Scripts/Game.ProductionPlan/ProductionPlanPartsJsonObject.cs`
- Create: `moorestech_server/Assets/Scripts/Game.ProductionPlan/ProductionPlanEnums.cs`
- Create: `moorestech_server/Assets/Scripts/Game.ProductionPlan/IProductionPlanLookup.cs`
- Create: `moorestech_server/Assets/Scripts/Game.ProductionPlan/IProductionPlanMutation.cs`
- Create: `moorestech_server/Assets/Scripts/Game.ProductionPlan/ProductionPlanValidator.cs`
- Create: `moorestech_server/Assets/Scripts/Game.ProductionPlan/ProductionPlanDatastore.cs`
- Create: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/ProductionPlan/ProductionPlanMessagePack.cs`
- Create: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/ProductionPlan/ProductionPlanPartsMessagePack.cs`
- Create: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/ProductionPlan/ProductionPlanEventPacket.cs`
- Create: `moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/ProductionPlan/ProductionPlanEditProtocol.cs`
- Create: `moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/ProductionPlan/ProductionPlanListProtocol.cs`
- Create: `moorestech_server/Assets/Scripts/Game.SaveLoad/Migration/Steps/V12ToV13/SaveMigrationStepV12ToV13.cs`
- Create: `moorestech_server/Assets/Scripts/Game.SaveLoad/Migration/Steps/V12ToV13/ProductionPlansFiller.cs`
- Modify: `moorestech_server/Assets/Scripts/Server.Event/Server.Event.asmdef`・`Server.Protocol/Server.Protocol.asmdef`・`Game.SaveLoad/Game.SaveLoad.asmdef`・`Server.Boot/Server.Boot.asmdef`・`Tests/Server.Tests.asmdef`（references に `Game.ProductionPlan`）、`moorestech_client/Assets/Scripts/Client.Game/Client.Game.asmdef`・`Client.Network/Client.Network.asmdef`・`Client.Ui.State/Client.Ui.State.asmdef`・`Client.Tests/Client.Tests.asmdef`（同。実ファイル名は `git ls-files '*.asmdef' | grep <名前>` で確かめる）
- Modify: `moorestech_server/Assets/Scripts/Game.SaveLoad/Json/WorldVersions/WorldSaveAllInfo.cs`（`CurrentVersion = 13`、ctor 引数と `[JsonProperty("productionPlans")]`）
- Modify: `moorestech_server/Assets/Scripts/Game.SaveLoad/Json/AssembleSaveJsonText.cs`（`IProductionPlanLookup` を受けて `Capture` で渡す）
- Modify: `moorestech_server/Assets/Scripts/Game.SaveLoad/Json/WorldSaveDataRestorer.cs`（`ProductionPlanDatastore.LoadPlans`。現在 192 行なので足すのは 5 行まで）
- Modify: `moorestech_server/Assets/Scripts/Game.SaveLoad/Json/WorldSaveRequiredFieldGuard.cs`（`productionPlans` の欠損で止める）
- Modify: `moorestech_server/Assets/Scripts/Game.SaveLoad/Pruning/MissingMasterPruner.cs`（`SectionsWithoutMasterPruning` に `productionPlans`）
- Create: `moorestech_server/Assets/Scripts/Server.Boot/Composition/ProductionPlanServiceRegistration.cs`（データストアの登録。`GameplayServiceRegistration.cs` は今 202 行で 200 行を超えているので足さない。前例 `OrbitServiceRegistration.cs`）
- Modify: `moorestech_server/Assets/Scripts/Server.Boot/MoorestechServerDIContainerGenerator.cs`（`OrbitServiceRegistration.Register(services);` の直後に 1 行。今 97 行）
- Modify: `moorestech_server/Assets/Scripts/Server.Boot/Composition/SaveAndEventServiceRegistration.cs`・`moorestech_server/Assets/Scripts/Server.Protocol/PacketResponseCreator.cs`
- Modify（移行連鎖の配列に `new SaveMigrationStepV12ToV13()` を足す 5 か所）: `Server.Boot/Composition/SaveAndEventServiceRegistration.cs:127`・`Tests/CombinedTest/Game/SaveLoadPreparerTestFixture.cs:47`・`Tests/UnitTest/Game/SaveLoad/Migration/SaveMigrationStepV7ToV8Test.cs:133`・`Tests/UnitTest/Game/SaveLoad/Migration/SaveMigrationStepV8ToV9Test.cs:172`・`Tests/UnitTest/Game/SaveLoad/SaveMigrationChainTest.cs:147`
- Test: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/ProductionPlan/ProductionPlanDatastoreTest.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/SaveLoad/Migration/V12ToV13/SaveMigrationStepV12ToV13Test.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Server/PacketTest/ProductionPlanProtocolTest.cs`
- Test: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/ProductionPlanSaveLoadTest.cs`

**Interfaces:**
- Consumes: `EventProtocolProvider.AddBroadcastEvent(string tag, byte[] payload)`、`IBootInitializable`（`Game.Context`）、`ISaveMigrationStep`・`ISaveMigrationPart`・`MigrationSaveJson.RunParts`／`IsAbsentOrNull`、`IPacketResponse.GetResponse(byte[] payload, int requesterPlayerId)`、`ProtocolMessagePackBase`
- Produces（`Game.ProductionPlan`）:
  - `enum PlanMaterialKindJson { Item = 0, Fluid = 1 }`・`enum PlanMachineModeJson { Auto = 0, Recipe = 1, Source = 2 }`・`enum PlanBeltModeJson { Auto = 0, Fixed = 1 }`・`enum PlanEndpointJson { Produce = 0, Supply = 1 }`
  - `class ProductionPlanJsonObject`（`PlanGuidStr`・`Name`・`Targets`・`Belt`・`Processes`・`NodePositions`、`Guid PlanGuid`）と部品 `ProductionPlanTargetJsonObject`（`ItemGuidStr`・`PerMinute`）・`ProductionPlanBeltJsonObject`（`Mode`・`BlockGuidStr`）・`ProductionPlanProcessJsonObject`（`MaterialKind`・`MaterialGuidStr`・`MachineMode`・`ChoiceGuidStr`・`ModuleItemGuidStrs`・`Endpoint`）・`ProductionPlanNodePositionJsonObject`（`MaterialKind`・`MaterialGuidStr`・`X`・`Y`）
  - `interface IProductionPlanLookup { IReadOnlyList<ProductionPlanJsonObject> Plans; IObservable<Unit> OnPlansChanged; }`
  - `enum ProductionPlanEditResult { Success = 0, Invalid = 1, NotFound = 2, TooManyPlans = 3 }`、`interface IProductionPlanMutation { ProductionPlanEditResult Upsert(ProductionPlanJsonObject plan); ProductionPlanEditResult Delete(Guid planGuid); }`
  - `static class ProductionPlanValidator { const int MaxPlans = 64; static bool TryValidate(ProductionPlanJsonObject plan, out string reason); }`
  - `sealed class ProductionPlanDatastore : IProductionPlanLookup, IProductionPlanMutation`（`List<ProductionPlanJsonObject> GetSaveJsonObject()`・`void LoadPlans(List<ProductionPlanJsonObject> plans)`）
- Produces（`Server.Event.EventReceive.ProductionPlan`）: `ProductionPlanMessagePack`（`static FromJson(ProductionPlanJsonObject)`・`ProductionPlanJsonObject ToJson()`）と部品 4 種、`ProductionPlanListMessagePack`（`List<ProductionPlanMessagePack> Plans`）、`ProductionPlanEventPacket : IBootInitializable`（`const string EventTag = "va:event:productionPlans"`）
- Produces（`Server.Protocol.PacketResponse`）: `ProductionPlanEditProtocol`（`ProtocolTag = "va:productionPlanEdit"`、要求 `ProductionPlanEditRequestMessagePack.CreateUpsert(ProductionPlanMessagePack)`／`CreateDelete(Guid)`、応答 `ProductionPlanEditResponseMessagePack`〈`ProductionPlanEditResult Result`〉）、`ProductionPlanListProtocol`（`ProtocolTag = "va:productionPlanList"`、要求 `ProductionPlanListRequestMessagePack`、応答 `ProductionPlanListResponseMessagePack`〈`List<ProductionPlanMessagePack> Plans`〉）
- セーブ: 節 `productionPlans`（配列。`WorldSaveAllInfo.CurrentVersion = 13`）

- [x] **Step 1: 失敗するテストを書く**

`ProductionPlanDatastoreTest.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Game.ProductionPlan;
using NUnit.Framework;
using UniRx;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.UnitTest.Game.ProductionPlan
{
    public class ProductionPlanDatastoreTest
    {
        private static readonly Guid PlanA = Guid.Parse("10000000-0000-4000-8000-000000000001");
        private static readonly Guid ItemA = Guid.Parse("00000000-0000-0000-1234-000000000001");

        [Test]
        public void 追加と同じGuidでの上書きと削除が一覧と通知に出る()
        {
            var datastore = new ProductionPlanDatastore();
            var changes = 0;
            datastore.OnPlansChanged.Subscribe(_ => changes++);

            Assert.AreEqual(ProductionPlanEditResult.Success, datastore.Upsert(Plan(PlanA, "鉄", 30)));
            Assert.AreEqual(ProductionPlanEditResult.Success, datastore.Upsert(Plan(PlanA, "鉄板", 60)));
            Assert.AreEqual(1, datastore.Plans.Count);
            Assert.AreEqual("鉄板", datastore.Plans[0].Name);
            Assert.AreEqual(60d, datastore.Plans[0].Targets[0].PerMinute);

            Assert.AreEqual(ProductionPlanEditResult.Success, datastore.Delete(PlanA));
            Assert.AreEqual(0, datastore.Plans.Count);
            Assert.AreEqual(3, changes);
        }

        [Test]
        public void 無いGuidの削除はNotFoundで通知しない()
        {
            var datastore = new ProductionPlanDatastore();
            var changes = 0;
            datastore.OnPlansChanged.Subscribe(_ => changes++);
            LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanDatastore"));
            Assert.AreEqual(ProductionPlanEditResult.NotFound, datastore.Delete(PlanA));
            Assert.AreEqual(0, changes);
        }

        [TestCase("", 30d)]
        [TestCase("名前", 0d)]
        [TestCase("名前", double.NaN)]
        public void 形の悪い計画は拒否して理由をログに出す(string name, double perMinute)
        {
            var datastore = new ProductionPlanDatastore();
            LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanDatastore"));
            Assert.AreEqual(ProductionPlanEditResult.Invalid, datastore.Upsert(Plan(PlanA, name, perMinute)));
            Assert.AreEqual(0, datastore.Plans.Count);
        }

        [Test]
        public void 上限を超える新しい計画は拒否する()
        {
            var datastore = new ProductionPlanDatastore();
            for (var i = 0; i < ProductionPlanValidator.MaxPlans; i++) datastore.Upsert(Plan(Guid.NewGuid(), $"p{i}", 1));
            LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanDatastore"));
            Assert.AreEqual(ProductionPlanEditResult.TooManyPlans, datastore.Upsert(Plan(Guid.NewGuid(), "over", 1)));
        }

        [Test]
        public void モジュールの空の枠を含む工程は通る()
        {
            // 4 枠の機械で枠 0 だけにモジュールを入れた形（残りは Guid.Empty）。クライアントの受信も同じ検証を通る
            // A 4-slot machine with only slot 0 filled (the rest Guid.Empty); the client's receive path runs the same validation
            var datastore = new ProductionPlanDatastore();
            var plan = Plan(PlanA, "鉄", 30);
            var empty = Guid.Empty.ToString();
            plan.Processes.Add(new ProductionPlanProcessJsonObject(PlanMaterialKindJson.Item, ItemA, PlanMachineModeJson.Auto, null, new List<string> { ItemA.ToString(), empty, empty, empty }, PlanEndpointJson.Produce));
            Assert.AreEqual(ProductionPlanEditResult.Success, datastore.Upsert(plan));
            Assert.IsTrue(ProductionPlanValidator.TryValidate(plan, out var reason), reason);
        }

        [Test]
        public void ロードは形の悪い計画だけを捨ててログに出す()
        {
            var datastore = new ProductionPlanDatastore();
            LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanDatastore"));
            datastore.LoadPlans(new List<ProductionPlanJsonObject> { Plan(PlanA, "鉄", 30), Plan(Guid.NewGuid(), "", 30) });
            Assert.AreEqual(1, datastore.Plans.Count);
        }

        public static ProductionPlanJsonObject Plan(Guid planGuid, string name, double perMinute)
        {
            return new ProductionPlanJsonObject(planGuid, name,
                new List<ProductionPlanTargetJsonObject> { new(ItemA, perMinute) },
                ProductionPlanBeltJsonObject.Auto(),
                new List<ProductionPlanProcessJsonObject>(),
                new List<ProductionPlanNodePositionJsonObject>());
        }
    }
}
```

`SaveMigrationStepV12ToV13Test.cs`:

```csharp
using System.Text.RegularExpressions;
using Game.SaveLoad.Migration.Steps.V12ToV13;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.UnitTest.Game.SaveLoad.Migration.V12ToV13
{
    public class SaveMigrationStepV12ToV13Test
    {
        [Test]
        public void 節が無ければ空の配列で足すTest()
        {
            var result = new SaveMigrationStepV12ToV13().Migrate(JObject.Parse("{\"worldVersion\":12,\"world\":[]}"));
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.AreEqual(0, ((JArray)result.Save["productionPlans"]).Count);
        }

        [Test]
        public void 明示nullも空の配列で足すTest()
        {
            var result = new SaveMigrationStepV12ToV13().Migrate(JObject.Parse("{\"worldVersion\":12,\"productionPlans\":null}"));
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.AreEqual(0, ((JArray)result.Save["productionPlans"]).Count);
        }

        [Test]
        public void 配列があれば素通しするTest()
        {
            var result = new SaveMigrationStepV12ToV13().Migrate(JObject.Parse("{\"worldVersion\":12,\"productionPlans\":[{\"name\":\"x\"}]}"));
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.AreEqual("x", result.Save["productionPlans"][0]["name"].Value<string>());
        }

        [Test]
        public void 配列でない節は変換を拒むTest()
        {
            var save = JObject.Parse("{\"worldVersion\":12,\"productionPlans\":5}");
            var original = save.DeepClone();
            LogAssert.Expect(LogType.Warning, new Regex("版12から版13へ変換できません"));
            var result = new SaveMigrationStepV12ToV13().Migrate(save);
            Assert.IsFalse(result.IsConverted);
            StringAssert.Contains("productionPlans", result.FailureReason);
            Assert.IsTrue(JToken.DeepEquals(original, save));
        }

        [Test]
        public void FromVersionは12Test()
        {
            Assert.AreEqual(12, new SaveMigrationStepV12ToV13().FromVersion);
        }
    }
}
```

拒否時の警告文「セーブを版12から版13へ変換できません: …」は `Steps/Shared/MigrationSaveJson.cs` が出す（V7ToV8 のテストと同じ形）。

`ProductionPlanProtocolTest.cs`（2 人に届くこと・応答の結果・一覧取得）:

```csharp
using System;
using System.Linq;
using Game.ProductionPlan;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive.ProductionPlan;
using Server.Protocol.PacketResponse;
using Tests.CombinedTest.Server.PacketTest.Event;
using Tests.Module.TestMod;
using Tests.UnitTest.Game.ProductionPlan;

namespace Tests.CombinedTest.Server.PacketTest
{
    public class ProductionPlanProtocolTest
    {
        private const int Editor = 1;
        private const int Viewer = 2;
        private static readonly Guid PlanA = Guid.Parse("10000000-0000-4000-8000-000000000001");

        [Test]
        public void 追加すると応答は成功で全員へ一覧の放送が届く()
        {
            var (packet, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var editorSink = EventTestUtil.RegisterCaptureSink(serviceProvider, Editor);
            var viewerSink = EventTestUtil.RegisterCaptureSink(serviceProvider, Viewer);

            var request = ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack.CreateUpsert(ProductionPlanMessagePack.FromJson(ProductionPlanDatastoreTest.Plan(PlanA, "鉄", 30)));
            var response = Send<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack>(packet, request, Editor);
            Assert.AreEqual(ProductionPlanEditResult.Success, response.Result);

            foreach (var sink in new[] { editorSink, viewerSink })
            {
                var events = sink.TakeAll().Where(e => e.Tag == ProductionPlanEventPacket.EventTag).ToList();
                Assert.AreEqual(1, events.Count);
                var list = MessagePackSerializer.Deserialize<ProductionPlanListMessagePack>(events[0].Payload);
                Assert.AreEqual("鉄", list.Plans.Single().Name);
            }
        }

        [Test]
        public void 拒否された編集は応答で理由の種類を返し放送しない()
        {
            var (packet, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var viewerSink = EventTestUtil.RegisterCaptureSink(serviceProvider, Viewer);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("ProductionPlanDatastore"));

            var response = Send<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack>(packet, ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack.CreateDelete(PlanA), Editor);
            Assert.AreEqual(ProductionPlanEditResult.NotFound, response.Result);
            Assert.IsFalse(viewerSink.TakeAll().Any(e => e.Tag == ProductionPlanEventPacket.EventTag));
        }

        [Test]
        public void 一覧取得は保持している計画を全部返す()
        {
            var (packet, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            serviceProvider.GetService<IProductionPlanMutation>().Upsert(ProductionPlanDatastoreTest.Plan(PlanA, "鉄", 30));

            var response = Send<ProductionPlanListProtocol.ProductionPlanListResponseMessagePack>(packet, new ProductionPlanListProtocol.ProductionPlanListRequestMessagePack(), Viewer);
            Assert.AreEqual(PlanA, response.Plans.Single().ToJson().PlanGuid);
        }

        private static T Send<T>(global::Server.Protocol.PacketResponseCreator packet, object request, int playerId)
        {
            var payload = MessagePackSerializer.Serialize(request);
            var responses = packet.GetPacketResponse(payload, Tests.Util.PlayerIdentity.BoundPacketContext.Bind(playerId));
            return MessagePackSerializer.Deserialize<T>(responses.Single());
        }
    }
}
```

`Send` の `request` は具象型で直列化される必要があるので、呼び出し側で `MessagePackSerializer.Serialize(request)` が `object` のまま動かなければ `Send` をジェネリック `Send<TRequest, TResponse>(…, TRequest request, …)` にする（`HotbarProtocolTest.SendHotbar` は具象型で渡している）。プレイヤー 2 人の登録が `RegisterCaptureSink` の前に要るなら `PlayerIdentityTestHelper.Register` を先に呼ぶ（`HotbarSaveLoadTest` の形）。

`ProductionPlanSaveLoadTest.cs`（セーブ→ロードの往復。前例 `HotbarSaveLoadTest`）:

```csharp
using System;
using Game.ProductionPlan;
using Game.SaveLoad.Interface;
using Game.SaveLoad.Json;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.UnitTest.Game.ProductionPlan;

namespace Tests.CombinedTest.Game
{
    public class ProductionPlanSaveLoadTest
    {
        [Test]
        public void セーブとロードで計画が戻る()
        {
            var planGuid = Guid.Parse("10000000-0000-4000-8000-000000000001");
            var (_, serviceProvider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var plan = ProductionPlanDatastoreTest.Plan(planGuid, "鉄", 30);
            plan.Processes.Add(new ProductionPlanProcessJsonObject(PlanMaterialKindJson.Item, planGuid, PlanMachineModeJson.Auto, null, new System.Collections.Generic.List<string>(), PlanEndpointJson.Supply));
            plan.NodePositions.Add(new ProductionPlanNodePositionJsonObject(PlanMaterialKindJson.Item, planGuid, 12.5f, -3f));
            serviceProvider.GetService<IProductionPlanMutation>().Upsert(plan);
            var saveJson = serviceProvider.GetService<AssembleSaveJsonText>().AssembleSaveJson();
            StringAssert.Contains("\"productionPlans\"", saveJson);

            var (_, loaded) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            (loaded.GetService<IWorldSaveDataLoader>() as WorldLoaderFromJson).Load(saveJson);

            var restored = loaded.GetService<IProductionPlanLookup>().Plans;
            Assert.AreEqual(1, restored.Count);
            Assert.AreEqual("鉄", restored[0].Name);
            Assert.AreEqual(PlanEndpointJson.Supply, restored[0].Processes[0].Endpoint);
            Assert.AreEqual(12.5f, restored[0].NodePositions[0].X);
        }
    }
}
```

- [x] **Step 2: テストが失敗することを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `Game.ProductionPlan` が無いコンパイルエラー

- [x] **Step 3: 保存形と列挙を書く**

`ProductionPlanEnums.cs`:

```csharp
namespace Game.ProductionPlan
{
    // セーブと通信で数値として持つ。並びを変えない（数値がセーブに残る）
    // Stored as numbers in saves and packets; never reorder (the numbers persist in saves)
    public enum PlanMaterialKindJson { Item = 0, Fluid = 1 }

    public enum PlanMachineModeJson { Auto = 0, Recipe = 1, Source = 2 }

    public enum PlanBeltModeJson { Auto = 0, Fixed = 1 }

    public enum PlanEndpointJson { Produce = 0, Supply = 1 }
}
```

`ProductionPlanJsonObject.cs`:

```csharp
using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Game.ProductionPlan
{
    /// <summary>
    /// セーブに書く計画1件。計算結果は持たず、目標と工程ごとの手動設定・箱の位置・ベルトだけを持つ
    /// One plan as saved; holds only targets, per-process manual settings, box positions and the belt, never results
    /// </summary>
    public class ProductionPlanJsonObject
    {
        [JsonProperty("planGuid", Required = Required.Always)] public string PlanGuidStr;
        [JsonProperty("name", Required = Required.Always)] public string Name;
        [JsonProperty("targets", Required = Required.Always)] public List<ProductionPlanTargetJsonObject> Targets;
        [JsonProperty("belt", Required = Required.Always)] public ProductionPlanBeltJsonObject Belt;
        [JsonProperty("processes", Required = Required.Always)] public List<ProductionPlanProcessJsonObject> Processes;
        [JsonProperty("nodePositions", Required = Required.Always)] public List<ProductionPlanNodePositionJsonObject> NodePositions;

        // 検証済みの計画でだけ読む（検証は Guid の形を確かめる）
        // Read only on validated plans (validation checks the Guid shape)
        [JsonIgnore] public Guid PlanGuid => Guid.Parse(PlanGuidStr);

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanJsonObject()
        {
        }

        public ProductionPlanJsonObject(Guid planGuid, string name, List<ProductionPlanTargetJsonObject> targets, ProductionPlanBeltJsonObject belt, List<ProductionPlanProcessJsonObject> processes, List<ProductionPlanNodePositionJsonObject> nodePositions)
        {
            PlanGuidStr = planGuid.ToString();
            Name = name;
            Targets = targets;
            Belt = belt;
            Processes = processes;
            NodePositions = nodePositions;
        }
    }
}
```

`ProductionPlanPartsJsonObject.cs`:

```csharp
using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Game.ProductionPlan
{
    public class ProductionPlanTargetJsonObject
    {
        [JsonProperty("itemGuid", Required = Required.Always)] public string ItemGuidStr;
        [JsonProperty("perMinute", Required = Required.Always)] public double PerMinute;

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanTargetJsonObject()
        {
        }

        public ProductionPlanTargetJsonObject(Guid itemGuid, double perMinute)
        {
            ItemGuidStr = itemGuid.ToString();
            PerMinute = perMinute;
        }
    }

    public class ProductionPlanBeltJsonObject
    {
        [JsonProperty("mode", Required = Required.Always)] public PlanBeltModeJson Mode;
        // 自動のときは null
        // Null when the mode is auto
        [JsonProperty("blockGuid")] public string BlockGuidStr;

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanBeltJsonObject()
        {
        }

        private ProductionPlanBeltJsonObject(PlanBeltModeJson mode, string blockGuidStr)
        {
            Mode = mode;
            BlockGuidStr = blockGuidStr;
        }

        public static ProductionPlanBeltJsonObject Auto() => new(PlanBeltModeJson.Auto, null);
        public static ProductionPlanBeltJsonObject Fixed(Guid blockGuid) => new(PlanBeltModeJson.Fixed, blockGuid.ToString());
    }

    public class ProductionPlanProcessJsonObject
    {
        [JsonProperty("materialKind", Required = Required.Always)] public PlanMaterialKindJson MaterialKind;
        [JsonProperty("materialGuid", Required = Required.Always)] public string MaterialGuidStr;
        [JsonProperty("machineMode", Required = Required.Always)] public PlanMachineModeJson MachineMode;
        // 自動のときは null、レシピ選択はレシピ Guid、取り方選択はブロック Guid
        // Null for auto, the recipe Guid for a recipe pick, the block Guid for a source pick
        [JsonProperty("choiceGuid")] public string ChoiceGuidStr;
        [JsonProperty("moduleItemGuids", Required = Required.Always)] public List<string> ModuleItemGuidStrs;
        [JsonProperty("endpoint", Required = Required.Always)] public PlanEndpointJson Endpoint;

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanProcessJsonObject()
        {
        }

        public ProductionPlanProcessJsonObject(PlanMaterialKindJson materialKind, Guid materialGuid, PlanMachineModeJson machineMode, string choiceGuidStr, List<string> moduleItemGuidStrs, PlanEndpointJson endpoint)
        {
            MaterialKind = materialKind;
            MaterialGuidStr = materialGuid.ToString();
            MachineMode = machineMode;
            ChoiceGuidStr = choiceGuidStr;
            ModuleItemGuidStrs = moduleItemGuidStrs;
            Endpoint = endpoint;
        }
    }

    public class ProductionPlanNodePositionJsonObject
    {
        [JsonProperty("materialKind", Required = Required.Always)] public PlanMaterialKindJson MaterialKind;
        [JsonProperty("materialGuid", Required = Required.Always)] public string MaterialGuidStr;
        [JsonProperty("x", Required = Required.Always)] public float X;
        [JsonProperty("y", Required = Required.Always)] public float Y;

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanNodePositionJsonObject()
        {
        }

        public ProductionPlanNodePositionJsonObject(PlanMaterialKindJson materialKind, Guid materialGuid, float x, float y)
        {
            MaterialKind = materialKind;
            MaterialGuidStr = materialGuid.ToString();
            X = x;
            Y = y;
        }
    }
}
```

`[Obsolete]` 付き ctor を `new()` で呼ぶテストは無い（テストは引数付き ctor だけを使う）。Newtonsoft が引数なし ctor を使えることは `BlueprintJsonObject` と同じ。

`IProductionPlanLookup.cs`:

```csharp
using System;
using System.Collections.Generic;
using UniRx;

namespace Game.ProductionPlan
{
    /// <summary>
    /// ワールドの計画一覧の読み口
    /// Read side of the world's production plan list
    /// </summary>
    public interface IProductionPlanLookup
    {
        IReadOnlyList<ProductionPlanJsonObject> Plans { get; }
        IObservable<Unit> OnPlansChanged { get; }
    }
}
```

`IProductionPlanMutation.cs`:

```csharp
using System;

namespace Game.ProductionPlan
{
    public enum ProductionPlanEditResult
    {
        Success = 0,
        Invalid = 1,
        NotFound = 2,
        TooManyPlans = 3,
    }

    /// <summary>
    /// ワールドの計画一覧の書き口。計画は丸ごと置き換える（後から届いた編集が勝つ）
    /// Write side of the world's plan list; a plan is replaced as a whole (the later edit wins)
    /// </summary>
    public interface IProductionPlanMutation
    {
        ProductionPlanEditResult Upsert(ProductionPlanJsonObject plan);
        ProductionPlanEditResult Delete(Guid planGuid);
    }
}
```

`ProductionPlanValidator.cs`（マスタの存在は見ない。マスタから消えた Guid はクライアントが「解決できない素材」として見せる。判断記録 D9）:

```csharp
using System;
using System.Collections.Generic;

namespace Game.ProductionPlan
{
    /// <summary>
    /// 計画の形の検証（Guid の形・数の範囲・件数の上限・重複）
    /// Shape validation of a plan (Guid shape, numeric ranges, size limits, duplicates)
    /// </summary>
    public static class ProductionPlanValidator
    {
        public const int MaxPlans = 64;
        public const int MaxNameLength = 40;
        public const int MaxTargets = 32;
        public const int MaxProcesses = 512;
        public const int MaxModulesPerProcess = 16;
        public const double MaxPerMinute = 1_000_000d;

        public static bool TryValidate(ProductionPlanJsonObject plan, out string reason)
        {
            reason = Check();
            return reason == null;

            #region Internal

            string Check()
            {
                if (plan == null) return "plan is null";
                if (!IsGuid(plan.PlanGuidStr)) return $"planGuid '{plan.PlanGuidStr}' is not a Guid";
                if (string.IsNullOrWhiteSpace(plan.Name) || MaxNameLength < plan.Name.Length) return $"name must be 1..{MaxNameLength} characters";
                if (plan.Targets == null || MaxTargets < plan.Targets.Count) return $"targets must be 0..{MaxTargets}";
                if (plan.Belt == null) return "belt is null";
                if (plan.Processes == null || MaxProcesses < plan.Processes.Count) return $"processes must be 0..{MaxProcesses}";
                if (plan.NodePositions == null || MaxProcesses < plan.NodePositions.Count) return $"nodePositions must be 0..{MaxProcesses}";
                return CheckTargets() ?? CheckBelt() ?? CheckProcesses() ?? CheckNodes();
            }

            string CheckTargets()
            {
                var seen = new HashSet<string>();
                foreach (var target in plan.Targets)
                {
                    if (target == null || !IsGuid(target.ItemGuidStr)) return "target itemGuid is not a Guid";
                    if (!seen.Add(target.ItemGuidStr)) return $"target {target.ItemGuidStr} is duplicated";
                    if (double.IsNaN(target.PerMinute) || target.PerMinute <= 0d || MaxPerMinute < target.PerMinute) return $"target perMinute {target.PerMinute} is out of range";
                }
                return null;
            }

            string CheckBelt()
            {
                if (!Enum.IsDefined(typeof(PlanBeltModeJson), plan.Belt.Mode)) return $"belt mode {plan.Belt.Mode} is unknown";
                if (plan.Belt.Mode == PlanBeltModeJson.Fixed && !IsGuid(plan.Belt.BlockGuidStr)) return "fixed belt has no block Guid";
                return null;
            }

            string CheckProcesses()
            {
                var seen = new HashSet<(PlanMaterialKindJson, string)>();
                foreach (var process in plan.Processes)
                {
                    if (process == null || !Enum.IsDefined(typeof(PlanMaterialKindJson), process.MaterialKind) || !IsGuid(process.MaterialGuidStr)) return "process material is malformed";
                    if (!seen.Add((process.MaterialKind, process.MaterialGuidStr))) return $"process {process.MaterialGuidStr} is duplicated";
                    if (!Enum.IsDefined(typeof(PlanMachineModeJson), process.MachineMode) || !Enum.IsDefined(typeof(PlanEndpointJson), process.Endpoint)) return "process mode is unknown";
                    if (process.MachineMode != PlanMachineModeJson.Auto && !IsGuid(process.ChoiceGuidStr)) return "manual process has no choice Guid";
                    if (process.ModuleItemGuidStrs == null || MaxModulesPerProcess < process.ModuleItemGuidStrs.Count) return $"modules must be 0..{MaxModulesPerProcess}";
                    // 空の枠は Guid.Empty で保存する（判断記録 D17）ので、モジュールだけは Empty も通す
                    // Empty slots are saved as Guid.Empty (decision D17), so modules alone accept Empty
                    foreach (var module in process.ModuleItemGuidStrs) if (!IsGuidOrEmptySlot(module)) return "module item Guid is malformed";
                }
                return null;
            }

            string CheckNodes()
            {
                foreach (var node in plan.NodePositions)
                {
                    if (node == null || !IsGuid(node.MaterialGuidStr) || !Enum.IsDefined(typeof(PlanMaterialKindJson), node.MaterialKind)) return "node position material is malformed";
                    if (!float.IsFinite(node.X) || !float.IsFinite(node.Y)) return "node position is not finite";
                }
                return null;
            }

            #endregion
        }

        private static bool IsGuid(string value) => Guid.TryParse(value, out var guid) && guid != Guid.Empty;

        private static bool IsGuidOrEmptySlot(string value) => Guid.TryParse(value, out _);
    }
}
```

`ProductionPlanDatastore.cs`:

```csharp
using System;
using System.Collections.Generic;
using UniRx;
using UnityEngine;

namespace Game.ProductionPlan
{
    /// <summary>
    /// ワールドで共有する生産計画の一覧。セーブの節 productionPlans の持ち主
    /// World-shared list of production plans; owner of the save section productionPlans
    /// </summary>
    public sealed class ProductionPlanDatastore : IProductionPlanLookup, IProductionPlanMutation
    {
        private readonly List<ProductionPlanJsonObject> _plans = new();
        private readonly Subject<Unit> _onPlansChanged = new();

        public IReadOnlyList<ProductionPlanJsonObject> Plans => _plans;
        public IObservable<Unit> OnPlansChanged => _onPlansChanged;

        public ProductionPlanEditResult Upsert(ProductionPlanJsonObject plan)
        {
            // 形の悪い計画と件数超過は拒否し、理由をログに残す
            // Reject malformed plans and overflow, logging the reason
            if (!ProductionPlanValidator.TryValidate(plan, out var reason)) return Reject(ProductionPlanEditResult.Invalid, reason);
            var index = _plans.FindIndex(p => p.PlanGuid == plan.PlanGuid);
            if (index < 0 && ProductionPlanValidator.MaxPlans <= _plans.Count) return Reject(ProductionPlanEditResult.TooManyPlans, $"the world already has {_plans.Count} plans");

            if (index < 0) _plans.Add(plan);
            else _plans[index] = plan;
            _onPlansChanged.OnNext(Unit.Default);
            return ProductionPlanEditResult.Success;
        }

        public ProductionPlanEditResult Delete(Guid planGuid)
        {
            var index = _plans.FindIndex(p => p.PlanGuid == planGuid);
            if (index < 0) return Reject(ProductionPlanEditResult.NotFound, $"plan {planGuid} does not exist");
            _plans.RemoveAt(index);
            _onPlansChanged.OnNext(Unit.Default);
            return ProductionPlanEditResult.Success;
        }

        public List<ProductionPlanJsonObject> GetSaveJsonObject()
        {
            // 計画は編集のたびに丸ごと差し替わるので、リストの写しで保存像になる
            // Plans are replaced wholesale on edit, so a list copy is a stable save image
            return new List<ProductionPlanJsonObject>(_plans);
        }

        public void LoadPlans(List<ProductionPlanJsonObject> plans)
        {
            // 手編集で壊れた計画だけを捨て、残りは読む
            // Drop only plans broken by hand edits and keep the rest
            _plans.Clear();
            foreach (var plan in plans)
            {
                if (!ProductionPlanValidator.TryValidate(plan, out var reason))
                {
                    Debug.LogWarning($"[ProductionPlanDatastore] saved plan skipped: {reason}");
                    continue;
                }
                if (_plans.Exists(p => p.PlanGuid == plan.PlanGuid))
                {
                    Debug.LogWarning($"[ProductionPlanDatastore] saved plan skipped: duplicated planGuid {plan.PlanGuidStr}");
                    continue;
                }
                _plans.Add(plan);
            }
        }

        private static ProductionPlanEditResult Reject(ProductionPlanEditResult result, string reason)
        {
            Debug.LogWarning($"[ProductionPlanDatastore] edit rejected ({result}): {reason}");
            return result;
        }
    }
}
```

- [x] **Step 4: 転送 DTO と放送イベントを書く**

`ProductionPlanMessagePack.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Game.ProductionPlan;
using MessagePack;

namespace Server.Event.EventReceive.ProductionPlan
{
    /// <summary>
    /// 計画1件の転送形。セーブ形（ProductionPlanJsonObject）と1対1
    /// Wire form of one plan; maps 1:1 to the saved form (ProductionPlanJsonObject)
    /// </summary>
    [MessagePackObject]
    public class ProductionPlanMessagePack
    {
        [Key(0)] public string PlanGuidStr { get; set; }
        [Key(1)] public string Name { get; set; }
        [Key(2)] public List<ProductionPlanTargetMessagePack> Targets { get; set; }
        [Key(3)] public ProductionPlanBeltMessagePack Belt { get; set; }
        [Key(4)] public List<ProductionPlanProcessMessagePack> Processes { get; set; }
        [Key(5)] public List<ProductionPlanNodePositionMessagePack> NodePositions { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanMessagePack()
        {
        }

        public static ProductionPlanMessagePack FromJson(ProductionPlanJsonObject plan)
        {
#pragma warning disable CS0618
            return new ProductionPlanMessagePack
            {
                PlanGuidStr = plan.PlanGuidStr,
                Name = plan.Name,
                Targets = plan.Targets.Select(ProductionPlanTargetMessagePack.FromJson).ToList(),
                Belt = ProductionPlanBeltMessagePack.FromJson(plan.Belt),
                Processes = plan.Processes.Select(ProductionPlanProcessMessagePack.FromJson).ToList(),
                NodePositions = plan.NodePositions.Select(ProductionPlanNodePositionMessagePack.FromJson).ToList(),
            };
#pragma warning restore CS0618
        }

        // 受信側の検証は ProductionPlanDatastore が行う。ここは形を写すだけ
        // ProductionPlanDatastore validates on receipt; this only copies the shape
        public ProductionPlanJsonObject ToJson()
        {
            return new ProductionPlanJsonObject(Guid.TryParse(PlanGuidStr, out var guid) ? guid : Guid.Empty, Name,
                (Targets ?? new List<ProductionPlanTargetMessagePack>()).Select(t => t.ToJson()).ToList(),
                Belt?.ToJson(),
                (Processes ?? new List<ProductionPlanProcessMessagePack>()).Select(p => p.ToJson()).ToList(),
                (NodePositions ?? new List<ProductionPlanNodePositionMessagePack>()).Select(n => n.ToJson()).ToList());
        }
    }

    [MessagePackObject]
    public class ProductionPlanListMessagePack
    {
        [Key(0)] public List<ProductionPlanMessagePack> Plans { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanListMessagePack()
        {
        }

        public ProductionPlanListMessagePack(IReadOnlyList<ProductionPlanJsonObject> plans)
        {
            Plans = plans.Select(ProductionPlanMessagePack.FromJson).ToList();
        }
    }
}
```

`ToJson` の `?? new List` と `Guid.Empty` は外部入力（通信）の境界で、空の Guid は `ProductionPlanValidator` が拒否してログに出す（気づく経路はサーバーの警告ログと応答の `Invalid`）。

`ProductionPlanPartsMessagePack.cs`（4 部品。どれも `[Obsolete]` の引数なし ctor・`static FromJson`・`ToJson` を持つ）:

```csharp
using System;
using System.Collections.Generic;
using Game.ProductionPlan;
using MessagePack;

namespace Server.Event.EventReceive.ProductionPlan
{
#pragma warning disable CS0618
    [MessagePackObject]
    public class ProductionPlanTargetMessagePack
    {
        [Key(0)] public string ItemGuidStr { get; set; }
        [Key(1)] public double PerMinute { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanTargetMessagePack() { }

        public static ProductionPlanTargetMessagePack FromJson(ProductionPlanTargetJsonObject t) => new() { ItemGuidStr = t.ItemGuidStr, PerMinute = t.PerMinute };
        public ProductionPlanTargetJsonObject ToJson() => new() { ItemGuidStr = ItemGuidStr, PerMinute = PerMinute };
    }

    [MessagePackObject]
    public class ProductionPlanBeltMessagePack
    {
        [Key(0)] public int Mode { get; set; }
        [Key(1)] public string BlockGuidStr { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanBeltMessagePack() { }

        public static ProductionPlanBeltMessagePack FromJson(ProductionPlanBeltJsonObject b) => new() { Mode = (int)b.Mode, BlockGuidStr = b.BlockGuidStr };
        public ProductionPlanBeltJsonObject ToJson() => new() { Mode = (PlanBeltModeJson)Mode, BlockGuidStr = BlockGuidStr };
    }

    [MessagePackObject]
    public class ProductionPlanProcessMessagePack
    {
        [Key(0)] public int MaterialKind { get; set; }
        [Key(1)] public string MaterialGuidStr { get; set; }
        [Key(2)] public int MachineMode { get; set; }
        [Key(3)] public string ChoiceGuidStr { get; set; }
        [Key(4)] public List<string> ModuleItemGuidStrs { get; set; }
        [Key(5)] public int Endpoint { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanProcessMessagePack() { }

        public static ProductionPlanProcessMessagePack FromJson(ProductionPlanProcessJsonObject p) => new()
        {
            MaterialKind = (int)p.MaterialKind, MaterialGuidStr = p.MaterialGuidStr, MachineMode = (int)p.MachineMode,
            ChoiceGuidStr = p.ChoiceGuidStr, ModuleItemGuidStrs = new List<string>(p.ModuleItemGuidStrs), Endpoint = (int)p.Endpoint,
        };

        public ProductionPlanProcessJsonObject ToJson() => new()
        {
            MaterialKind = (PlanMaterialKindJson)MaterialKind, MaterialGuidStr = MaterialGuidStr, MachineMode = (PlanMachineModeJson)MachineMode,
            ChoiceGuidStr = ChoiceGuidStr, ModuleItemGuidStrs = ModuleItemGuidStrs, Endpoint = (PlanEndpointJson)Endpoint,
        };
    }

    [MessagePackObject]
    public class ProductionPlanNodePositionMessagePack
    {
        [Key(0)] public int MaterialKind { get; set; }
        [Key(1)] public string MaterialGuidStr { get; set; }
        [Key(2)] public float X { get; set; }
        [Key(3)] public float Y { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanNodePositionMessagePack() { }

        public static ProductionPlanNodePositionMessagePack FromJson(ProductionPlanNodePositionJsonObject n) => new() { MaterialKind = (int)n.MaterialKind, MaterialGuidStr = n.MaterialGuidStr, X = n.X, Y = n.Y };
        public ProductionPlanNodePositionJsonObject ToJson() => new() { MaterialKind = (PlanMaterialKindJson)MaterialKind, MaterialGuidStr = MaterialGuidStr, X = X, Y = Y };
    }
#pragma warning restore CS0618
}
```

未知の数値の列挙（`(PlanMachineModeJson)7` など）は `ProductionPlanValidator` の `Enum.IsDefined` が拒否する。

`ProductionPlanEventPacket.cs`（前例 `UnlockedEventPacket`。変化のたびに一覧を丸ごと全員へ）:

```csharp
using Game.Context;
using Game.ProductionPlan;
using MessagePack;
using UniRx;

namespace Server.Event.EventReceive.ProductionPlan
{
    /// <summary>
    /// 計画一覧が変わるたびに、一覧全体を全プレイヤーへ放送する
    /// Broadcasts the whole plan list to every player whenever it changes
    /// </summary>
    public class ProductionPlanEventPacket : IBootInitializable
    {
        public const string EventTag = "va:event:productionPlans";

        private readonly EventProtocolProvider _eventProtocolProvider;
        private readonly IProductionPlanLookup _lookup;

        public ProductionPlanEventPacket(EventProtocolProvider eventProtocolProvider, IProductionPlanLookup lookup)
        {
            _eventProtocolProvider = eventProtocolProvider;
            _lookup = lookup;
        }

        public void Load()
        {
            _lookup.OnPlansChanged.Subscribe(_ =>
            {
                var payload = MessagePackSerializer.Serialize(new ProductionPlanListMessagePack(_lookup.Plans));
                _eventProtocolProvider.AddBroadcastEvent(EventTag, payload);
            });
        }
    }
}
```

- [x] **Step 5: 編集と一覧のプロトコルを書く**

`ProductionPlanEditProtocol.cs`（前例 `HotbarProtocol`。結果の種類だけを応答で返し、一覧はイベントで届く）:

```csharp
using System;
using Game.ProductionPlan;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using Server.Event.EventReceive.ProductionPlan;
using UnityEngine;

namespace Server.Protocol.PacketResponse
{
    /// <summary>
    /// 計画の追加・上書き・削除。応答は結果の種類だけで、一覧は放送イベントで全員へ届く
    /// Adds, overwrites or deletes a plan; the response carries only the result kind, the list arrives to everyone by broadcast
    /// </summary>
    public class ProductionPlanEditProtocol : IPacketResponse
    {
        public const string ProtocolTag = "va:productionPlanEdit";

        private readonly IProductionPlanMutation _mutation;

        public ProductionPlanEditProtocol(ServiceProvider serviceProvider)
        {
            _mutation = serviceProvider.GetService<IProductionPlanMutation>();
        }

        public ProtocolMessagePackBase GetResponse(byte[] payload, int requesterPlayerId)
        {
            var request = MessagePackSerializer.Deserialize<ProductionPlanEditRequestMessagePack>(payload);
            // 計画の無い Upsert は壊れた要求として拒み、理由を残す
            // An Upsert without a plan is a malformed request; refuse it and log why
            if (request.Operation == ProductionPlanEditOperation.Upsert && request.Plan == null)
            {
                Debug.LogWarning($"[{ProtocolTag}] upsert without a plan from player {requesterPlayerId}; rejected");
                return new ProductionPlanEditResponseMessagePack(request.SequenceId, ProductionPlanEditResult.Invalid);
            }
            var result = request.Operation switch
            {
                ProductionPlanEditOperation.Upsert => _mutation.Upsert(request.Plan.ToJson()),
                ProductionPlanEditOperation.Delete => _mutation.Delete(Guid.TryParse(request.PlanGuidStr, out var guid) ? guid : Guid.Empty),
                _ => ProductionPlanEditResult.Invalid,
            };
            return new ProductionPlanEditResponseMessagePack(request.SequenceId, result);
        }

        public enum ProductionPlanEditOperation
        {
            Upsert = 0,
            Delete = 1,
        }

        #region MessagePack

        [MessagePackObject]
        public class ProductionPlanEditRequestMessagePack : ProtocolMessagePackBase
        {
            [Key(2)] public ProductionPlanEditOperation Operation { get; set; }
            [Key(3)] public ProductionPlanMessagePack Plan { get; set; }
            [Key(4)] public string PlanGuidStr { get; set; }

            [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
            public ProductionPlanEditRequestMessagePack() { Tag = ProtocolTag; }

            private ProductionPlanEditRequestMessagePack(ProductionPlanEditOperation operation, ProductionPlanMessagePack plan, string planGuidStr)
            {
                Tag = ProtocolTag;
                Operation = operation;
                Plan = plan;
                PlanGuidStr = planGuidStr;
            }

            public static ProductionPlanEditRequestMessagePack CreateUpsert(ProductionPlanMessagePack plan) => new(ProductionPlanEditOperation.Upsert, plan, plan.PlanGuidStr);
            public static ProductionPlanEditRequestMessagePack CreateDelete(Guid planGuid) => new(ProductionPlanEditOperation.Delete, null, planGuid.ToString());
        }

        [MessagePackObject]
        public class ProductionPlanEditResponseMessagePack : ProtocolMessagePackBase
        {
            [Key(2)] public ProductionPlanEditResult Result { get; set; }

            [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
            public ProductionPlanEditResponseMessagePack() { Tag = ProtocolTag; }

            public ProductionPlanEditResponseMessagePack(int sequenceId, ProductionPlanEditResult result)
            {
                Tag = ProtocolTag;
                SequenceId = sequenceId;
                Result = result;
            }
        }

        #endregion
    }
}
```

`ProtocolMessagePackBase` は `Tag`=Key(0)・`SequenceId`=Key(1) なので、派生の DTO は Key(2) から振る。応答が要求の `SequenceId` を写す形は `CleanRoom/GetCleanRoomYieldInfoProtocol.cs` と同じ。

`ProductionPlanListProtocol.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Game.ProductionPlan;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using Server.Event.EventReceive.ProductionPlan;

namespace Server.Protocol.PacketResponse
{
    /// <summary>
    /// ログイン時の初期データとして計画一覧を返す
    /// Returns the plan list as initial data at login
    /// </summary>
    public class ProductionPlanListProtocol : IPacketResponse
    {
        public const string ProtocolTag = "va:productionPlanList";

        private readonly IProductionPlanLookup _lookup;

        public ProductionPlanListProtocol(ServiceProvider serviceProvider)
        {
            _lookup = serviceProvider.GetService<IProductionPlanLookup>();
        }

        public ProtocolMessagePackBase GetResponse(byte[] payload, int requesterPlayerId)
        {
            var request = MessagePackSerializer.Deserialize<ProductionPlanListRequestMessagePack>(payload);
            return new ProductionPlanListResponseMessagePack(request.SequenceId, _lookup.Plans.Select(ProductionPlanMessagePack.FromJson).ToList());
        }

        #region MessagePack

        [MessagePackObject]
        public class ProductionPlanListRequestMessagePack : ProtocolMessagePackBase
        {
            public ProductionPlanListRequestMessagePack() { Tag = ProtocolTag; }
        }

        [MessagePackObject]
        public class ProductionPlanListResponseMessagePack : ProtocolMessagePackBase
        {
            [Key(2)] public List<ProductionPlanMessagePack> Plans { get; set; }

            [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
            public ProductionPlanListResponseMessagePack() { Tag = ProtocolTag; }

            public ProductionPlanListResponseMessagePack(int sequenceId, List<ProductionPlanMessagePack> plans)
            {
                Tag = ProtocolTag;
                SequenceId = sequenceId;
                Plans = plans;
            }
        }

        #endregion
    }
}
```

- [x] **Step 6: セーブへつなぎ、版を 13 に上げる**

`WorldSaveAllInfo.cs`: `public const int CurrentVersion = 13;`。ctor の最後の引数の後に `List<ProductionPlanJsonObject> productionPlans` を足し、本体に `ProductionPlans = productionPlans;`（`??` で補わない。欠損は `WorldSaveRequiredFieldGuard` が止める）、プロパティ `[JsonProperty("productionPlans")] public List<ProductionPlanJsonObject> ProductionPlans { get; }` を足す（`using Game.ProductionPlan;`）。

`AssembleSaveJsonText.cs`: ctor 引数 `IProductionPlanLookup productionPlanLookup` とフィールドを足し、`Capture` の `new WorldSaveAllInfo(` の最後の引数として `new List<ProductionPlanJsonObject>(_productionPlanLookup.Plans)` を渡す。

`WorldSaveDataRestorer.cs`: ctor 引数 `ProductionPlanDatastore productionPlanDatastore`（既存の `SpaceElevatorCablePool spaceElevatorCablePool` の後）・フィールド・代入を足し、`_blueprintDatastore.LoadBlueprints(load.Blueprints);` の直後に 1 行 `_productionPlanDatastore.LoadPlans(load.ProductionPlans);`（コメント無し。200 行に収めるため。`LoadPlans` 自身がコメントを持つ）。

`WorldSaveRequiredFieldGuard.cs`: `if (load.ProductionPlans == null) missing.Add("productionPlans");` を `spaceElevatorCablePool` の行の後に足す。

`MissingMasterPruner.cs` の `SectionsWithoutMasterPruning` の末尾に 2 行コメントと 1 行を足す:

```csharp
            // productionPlans: ロードは一覧を保持するだけ。マスタに無い素材・機械はクライアントが「解決できない」行として出す
            // productionPlans: load only keeps the list; the client shows materials and machines missing from the master as unresolved rows
            "productionPlans",
```

`ProductionPlansFiller.cs`（前例 `V7ToV8/SpaceElevatorCablePoolFiller.cs`）:

```csharp
using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V12ToV13
{
    /// <summary>
    /// 生産計画の節を空の配列で足す（冪等）。版12まで計画は存在せず、空が実値である
    /// Add the production plan section as an empty array (idempotent); no plans existed up to version 12, so empty is the real value
    /// </summary>
    public sealed class ProductionPlansFiller : ISaveMigrationPart
    {
        private const string PlansKey = "productionPlans";

        private JObject _fillTarget;

        public bool TryPrepare(JObject save, out string failureReason)
        {
            failureReason = null;
            var existing = save[PlansKey];

            // 欠損と明示nullは空の配列で補う
            // Fill both absence and an explicit null with an empty array
            if (MigrationSaveJson.IsAbsentOrNull(existing))
            {
                _fillTarget = save;
                return true;
            }

            // 配列なら中身はロード時の検証に任せて素通しする
            // An array passes through; its contents are checked at load
            if (existing is JArray) return true;
            failureReason = $"{PlansKey} が配列ではありません。 value={existing}";
            return false;
        }

        public string ApplyAndSummarize()
        {
            if (_fillTarget == null) return "生産計画=既存の節を保持";
            _fillTarget[PlansKey] = new JArray();
            return "生産計画=空の配列で追加";
        }
    }
}
```

`SaveMigrationStepV12ToV13.cs`:

```csharp
using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V12ToV13
{
    // V12→V13: 生産計画の節を空で足す
    // V12->V13: add the production plan section as empty
    public sealed class SaveMigrationStepV12ToV13 : ISaveMigrationStep
    {
        public int FromVersion => 12;

        public SaveMigrationStepResult Migrate(JObject save)
        {
            var parts = new ISaveMigrationPart[]
            {
                new ProductionPlansFiller(),
            };
            return MigrationSaveJson.RunParts(FromVersion, parts, save);
        }
    }
}
```

連鎖の配列 5 か所（Files の Modify 一覧）の末尾 `new SaveMigrationStepV11ToV12() }` を `new SaveMigrationStepV11ToV12(), new SaveMigrationStepV12ToV13() }` に変え、`using Game.SaveLoad.Migration.Steps.V12ToV13;` を足す。

- [x] **Step 7: DI とプロトコルを登録する**

`ProductionPlanServiceRegistration.cs`（前例 `OrbitServiceRegistration.cs`。`GameplayServiceRegistration.cs` は今 202 行なので足さない。具象を 1 つ作り 2 つの口へ流すのは Hotbar の登録と同じ）:

```csharp
using Game.ProductionPlan;
using Microsoft.Extensions.DependencyInjection;

namespace Server.Boot.Composition
{
    // 生産計画のデータストアをワールドに 1 つ置き、読む口と書く口へ流す
    // Registers one production-plan datastore per world and exposes its read and write ports
    internal static class ProductionPlanServiceRegistration
    {
        internal static void Register(ServiceCollection services)
        {
            services.AddSingleton<ProductionPlanDatastore>();
            services.AddSingleton<IProductionPlanLookup>(provider => provider.GetRequiredService<ProductionPlanDatastore>());
            services.AddSingleton<IProductionPlanMutation>(provider => provider.GetRequiredService<ProductionPlanDatastore>());
        }
    }
}
```

`MoorestechServerDIContainerGenerator.cs`: `OrbitServiceRegistration.Register(services);` の直後に `ProductionPlanServiceRegistration.Register(services);`（`SaveAndEventServiceRegistration.Register` より前なので、セーブ・イベントの登録から引ける）。

`SaveAndEventServiceRegistration.cs`（`services.AddSingleton<HotbarUpdateEventPacket>();` の直後）: `services.AddSingleton<ProductionPlanEventPacket>();`（`IBootInitializable` への転送登録は同ファイル 183 行付近の既存処理が拾う）。

`PacketResponseCreator.cs`（Hotbar の行の直後）:

```csharp
            _packetResponseDictionary.Add(ProductionPlanEditProtocol.ProtocolTag, new ProductionPlanEditProtocol(serviceProvider));
            _packetResponseDictionary.Add(ProductionPlanListProtocol.ProtocolTag, new ProductionPlanListProtocol(serviceProvider));
```

- [x] **Step 8: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^(?!.*\.Calculation\.V8).*(?:ProductionPlan|SaveMigration|SaveLoad|MissingMaster|WorldSaveRequiredField|Hotbar)"`
Expected: ErrorCount 0 / 全 PASS。`MissingMasterSectionCoverageTest` は新しい節の記帳漏れを落とすので、落ちたら `SectionsWithoutMasterPruning` を見直す。`Tier9` の黄金セーブ（版 7）と `SpaceElevatorUpstreamMigrationSaveLoadTest`（版 6/7 で書く）は連鎖が `productionPlans` を足すので変更不要の見込み。落ちたら版 13 の節を期待値に足す（期待値の数を緩めない）。

続けて `moorestech-save-migration` スキルの「実ロード検証（必須）」を行う。版 12 の実セーブ（`master` で作ったワールド。無ければこのブランチに入る前の `master` のビルドで 1 つ作る）を `ServerDirectory.GetDirectory()` の既定の `save_1.json` に置き、`.agents/skills/moorestech-save-migration/references/load_test.cs` をそのまま流す:

```bash
uloop execute-dynamic-code --project-path ./moorestech_client --code "$(cat .agents/skills/moorestech-save-migration/references/load_test.cs)"
```

Expected: `LOAD OK | blocks=N`（`LoadOrInitialize` → `SaveLoadPreparer.Prepare` が版 12→13 を通し、`productionPlans: []` が入ったワールドを読める）。`LOAD FAILED` なら例外の文が次の未対応を教えるので、そこを直してから進む。検証後は Editor にワールドが載ったままなので Unity を再起動し、置いたセーブは作業の終わりに `list-work-saves.sh` で探して消す。

- [x] **Step 9: コミットする**

```bash
git add moorestech_server/Assets/Scripts moorestech_client/Assets/Scripts/*/*.asmdef
git commit -m "生産計画をワールドに保存し全員へ配るサーバー側（データストア・版13への移行・編集と一覧のプロトコル・放送イベント）を足す"
```

### Task 4: クライアントの計画の受け取り・保持・送信（3 点セットのクライアント側）

Task 3 で確定した通信契約: 下の Upsert の見本は、`ProductionPlanEditRequestMessagePack.CreateNew(plan)` と `CreateUpdate(plan)` に読み替える。`IProductionPlanEditSender` は `Create(ProductionPlanSnapshot, CancellationToken)`・`Update(ProductionPlanSnapshot, CancellationToken)`・`Delete(Guid, CancellationToken)` を公開する。初期一覧取得は `FinalizeAsync` の `exitToken` を使う。

ログイン時に一覧を取り（初期データ）、放送イベントで差し替え（購読）、編集は要求を送って応答の結果だけを見る（楽観更新しない。一覧はエコーの放送で変わる）。前例 `ClientBlueprintLibrary.Refresh`・`HotbarNetworkEventHandler`・`MachineRecipeSelectCommand.SendSelection`。

**Files:**
- Create: `moorestech_client/Assets/Scripts/Client.Network/API/Requests/ProductionPlanRequestApi.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Network/API/VanillaApiWithResponse.cs`（プロパティ `ProductionPlan`）
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/ProductionPlanSnapshotConverter.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/ProductionPlanWireWriter.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/ClientProductionPlanStore.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/ProductionPlanNetworkEventHandler.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/IProductionPlanEditSender.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/VanillaProductionPlanEditSender.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Starter/Registration/MainGameModelRegistration.cs`（Hotbar の 2 行の直後）
- Modify: `moorestech_client/Assets/Scripts/Client.Starter/Initialization/MainGameInitializationFinalizer.cs`（BP の `Refresh` の直後・`InitializeDispatch` の前）
- Test: `moorestech_client/Assets/Scripts/Client.Tests/ProductionPlan/ProductionPlanSnapshotConverterTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/ProductionPlan/ClientProductionPlanStoreTest.cs`

**Interfaces:**
- Consumes: Task 3 の `ProductionPlanMessagePack` 系・`ProductionPlanEditProtocol`・`ProductionPlanListProtocol`・`ProductionPlanEventPacket.EventTag`・`ProductionPlanEditResult`、Task 1 の `ProductionPlanSnapshot` 系、`PacketExchangeManager.GetPacketResponse<T>(ProtocolMessagePackBase, CancellationToken)`、`IVanillaApiEvent.SubscribeEventResponse(string, Action<byte[]>)`
- Produces:
  - `ProductionPlanRequestApi`（`UniTask<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack> Edit(ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack request, CancellationToken ct)`・`UniTask<List<ProductionPlanMessagePack>> GetAll(CancellationToken ct)`。どちらも通信失敗は null）
  - `static class ProductionPlanSnapshotConverter`（`static IReadOnlyList<ProductionPlanSnapshot> FromWire(IReadOnlyList<ProductionPlanMessagePack> plans)`。形の悪い計画は捨てて LogWarning）
  - `static class ProductionPlanWireWriter`（`static ProductionPlanMessagePack ToWire(ProductionPlanSnapshot plan)`。既定のままの工程は書かない）
  - `sealed class ClientProductionPlanStore`（`IReadOnlyReactiveProperty<IReadOnlyList<ProductionPlanSnapshot>> Plans`・`void Apply(IReadOnlyList<ProductionPlanMessagePack> plans)`・`UniTask Refresh(CancellationToken ct)`・`bool TryGetPlan(Guid planGuid, out ProductionPlanSnapshot plan)`）
  - `enum ProductionPlanEditOutcome { Success, Invalid, NotFound, TooManyPlans, RequestFailed }`、`interface IProductionPlanEditSender { UniTask<ProductionPlanEditOutcome> Upsert(ProductionPlanSnapshot plan, CancellationToken ct); UniTask<ProductionPlanEditOutcome> Delete(Guid planGuid, CancellationToken ct); }`
  - `sealed class VanillaProductionPlanEditSender : IProductionPlanEditSender`

- [x] **Step 1: 失敗するテストを書く**

`ProductionPlanSnapshotConverterTest.cs`（往復で同じ値に戻ること、既定の工程は書かないこと、壊れた計画は捨てること）:

```csharp
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Client.Tests.ProductionPlan
{
    public class ProductionPlanSnapshotConverterTest
    {
        private static readonly Guid PlanGuid = Guid.Parse("10000000-0000-4000-8000-000000000001");
        private static readonly MaterialKey Ingot = MaterialKey.Item(Guid.Parse("00000000-0000-0000-0000-00000000a003"));
        private static readonly MaterialKey Water = MaterialKey.Fluid(Guid.Parse("00000000-0000-0000-0000-00000000a005"));
        private static readonly Guid Recipe = Guid.Parse("00000000-0000-0000-0000-00000000b002");
        private static readonly Guid Belt = Guid.Parse("00000000-0000-0000-0000-0000000c0001");
        private static readonly Guid Module = Guid.Parse("00000000-0000-0000-1234-000000000001");

        [Test]
        public void 書いて読むと同じ計画に戻る()
        {
            var plan = new ProductionPlanSnapshot(PlanGuid, "鉄", new[] { new PlanTarget(Ingot.Guid, 30) }, new FixedBeltChoice(Belt),
                new[]
                {
                    new PlanProcessSetting(Ingot, new ManualRecipeChoice(Recipe), new[] { Module }, ProcessEndpoint.Produce),
                    new PlanProcessSetting(Water, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Supply),
                },
                new[] { new PlanNodePosition(Ingot, new Vector2(12.5f, -3f)) });

            var restored = ProductionPlanSnapshotConverter.FromWire(new[] { ProductionPlanWireWriter.ToWire(plan) })[0];

            Assert.AreEqual(PlanGuid, restored.PlanGuid);
            Assert.AreEqual("鉄", restored.Name);
            Assert.AreEqual(30d, restored.Targets[0].PerMinute);
            Assert.AreEqual(Belt, ((FixedBeltChoice)restored.Belt).BlockGuid);
            Assert.AreEqual(Recipe, ((ManualRecipeChoice)restored.GetProcessSetting(Ingot).Machine).RecipeGuid);
            Assert.AreEqual(Module, restored.GetProcessSetting(Ingot).ModuleItemGuids[0]);
            Assert.AreEqual(ProcessEndpoint.Supply, restored.GetProcessSetting(Water).Endpoint);
            Assert.IsTrue(restored.TryGetNodePosition(Ingot, out var position));
            Assert.AreEqual(new Vector2(12.5f, -3f), position);
        }

        [Test]
        public void 既定のままの工程は書かない()
        {
            var plan = new ProductionPlanSnapshot(PlanGuid, "鉄", Array.Empty<PlanTarget>(), AutoBeltChoice.Instance, new[] { PlanProcessSetting.Default(Ingot) }, Array.Empty<PlanNodePosition>());
            Assert.AreEqual(0, ProductionPlanWireWriter.ToWire(plan).Processes.Count);
        }

        [Test]
        public void 形の悪い計画は捨ててログに出す()
        {
            var broken = ProductionPlanWireWriter.ToWire(new ProductionPlanSnapshot(PlanGuid, "鉄", Array.Empty<PlanTarget>(), AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanNodePosition>()));
            broken.PlanGuidStr = "not-a-guid";
            LogAssert.Expect(LogType.Warning, new Regex("ProductionPlanSnapshotConverter"));
            Assert.AreEqual(0, ProductionPlanSnapshotConverter.FromWire(new List<Server.Event.EventReceive.ProductionPlan.ProductionPlanMessagePack> { broken }).Count);
        }
    }
}
```

`ClientProductionPlanStoreTest.cs`:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using NUnit.Framework;
using Server.Event.EventReceive.ProductionPlan;
using UniRx;

namespace Client.Tests.ProductionPlan
{
    public class ClientProductionPlanStoreTest
    {
        [Test]
        public void 届いた一覧で丸ごと差し替え通知する()
        {
            var store = new ClientProductionPlanStore();
            var received = new List<int>();
            store.Plans.Subscribe(plans => received.Add(plans.Count));
            var planGuid = Guid.Parse("10000000-0000-4000-8000-000000000001");
            var plan = new ProductionPlanSnapshot(planGuid, "鉄", Array.Empty<PlanTarget>(), AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanNodePosition>());

            store.Apply(new List<ProductionPlanMessagePack> { ProductionPlanWireWriter.ToWire(plan) });
            store.Apply(new List<ProductionPlanMessagePack>());

            CollectionAssert.AreEqual(new[] { 0, 1, 0 }, received);
            Assert.IsFalse(store.TryGetPlan(planGuid, out _));
        }
    }
}
```

- [x] **Step 2: テストが失敗することを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `ProductionPlanSnapshotConverter` などが無いコンパイルエラー

- [x] **Step 3: 通信の口を書く**

`ProductionPlanRequestApi.cs`:

```csharp
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Server.Event.EventReceive.ProductionPlan;
using Server.Protocol.PacketResponse;

namespace Client.Network.API.Requests
{
    /// <summary>
    /// 生産計画の編集要求と一覧の取得。通信に失敗すると null が返る
    /// Production plan edit requests and list fetch; a failed exchange returns null
    /// </summary>
    public sealed class ProductionPlanRequestApi
    {
        private readonly PacketExchangeManager _packetExchangeManager;

        public ProductionPlanRequestApi(PacketExchangeManager packetExchangeManager)
        {
            _packetExchangeManager = packetExchangeManager;
        }

        public UniTask<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack> Edit(ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack request, CancellationToken ct)
        {
            return _packetExchangeManager.GetPacketResponse<ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack>(request, ct);
        }

        public async UniTask<List<ProductionPlanMessagePack>> GetAll(CancellationToken ct)
        {
            var response = await _packetExchangeManager.GetPacketResponse<ProductionPlanListProtocol.ProductionPlanListResponseMessagePack>(new ProductionPlanListProtocol.ProductionPlanListRequestMessagePack(), ct);
            return response?.Plans;
        }
    }
}
```

`VanillaApiWithResponse.cs`: `public ProductionPlanRequestApi ProductionPlan { get; }` を足し、ctor で `ProductionPlan = new ProductionPlanRequestApi(packetExchangeManager);`。

- [x] **Step 4: 転送形と計画モデルの変換を書く**

`ProductionPlanSnapshotConverter.cs`:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Game.ProductionPlan;
using Server.Event.EventReceive.ProductionPlan;
using UnityEngine;

namespace Client.Game.InGame.ProductionPlan
{
    /// <summary>
    /// サーバーから届いた計画を計画モデルへ直す。形の悪い計画は捨てて知らせる
    /// Converts plans from the server into plan models; malformed plans are dropped and reported
    /// </summary>
    public static class ProductionPlanSnapshotConverter
    {
        public static IReadOnlyList<ProductionPlanSnapshot> FromWire(IReadOnlyList<ProductionPlanMessagePack> plans)
        {
            var result = new List<ProductionPlanSnapshot>();
            foreach (var wire in plans)
            {
                if (TryConvert(wire, out var snapshot, out var reason))
                {
                    result.Add(snapshot);
                    continue;
                }
                Debug.LogWarning($"[ProductionPlanSnapshotConverter] plan '{wire?.PlanGuidStr}' skipped: {reason}");
            }
            return result;
        }

        private static bool TryConvert(ProductionPlanMessagePack wire, out ProductionPlanSnapshot snapshot, out string reason)
        {
            // サーバーが検証済みでも、通信の境界なので形だけは確かめる
            // The server validated it, but this is the wire boundary, so check the shape
            snapshot = null;
            var json = wire?.ToJson();
            if (json == null || !ProductionPlanValidator.TryValidate(json, out reason))
            {
                reason = json == null ? "null plan" : reason;
                return false;
            }

            var targets = new List<PlanTarget>();
            foreach (var target in json.Targets) targets.Add(new PlanTarget(Guid.Parse(target.ItemGuidStr), target.PerMinute));
            var processes = new List<PlanProcessSetting>();
            foreach (var process in json.Processes) processes.Add(ToProcess(process));
            var nodes = new List<PlanNodePosition>();
            foreach (var node in json.NodePositions) nodes.Add(new PlanNodePosition(ToMaterial(node.MaterialKind, node.MaterialGuidStr), new Vector2(node.X, node.Y)));
            PlanBeltChoice belt = json.Belt.Mode == PlanBeltModeJson.Fixed ? new FixedBeltChoice(Guid.Parse(json.Belt.BlockGuidStr)) : AutoBeltChoice.Instance;

            snapshot = new ProductionPlanSnapshot(json.PlanGuid, json.Name, targets, belt, processes, nodes);
            return true;
        }

        private static PlanProcessSetting ToProcess(ProductionPlanProcessJsonObject process)
        {
            PlanMachineChoice machine = process.MachineMode switch
            {
                PlanMachineModeJson.Recipe => new ManualRecipeChoice(Guid.Parse(process.ChoiceGuidStr)),
                PlanMachineModeJson.Source => new ManualSourceChoice(Guid.Parse(process.ChoiceGuidStr)),
                _ => AutoMachineChoice.Instance,
            };
            var modules = new List<Guid>();
            foreach (var module in process.ModuleItemGuidStrs) modules.Add(Guid.Parse(module));
            var endpoint = process.Endpoint == PlanEndpointJson.Supply ? ProcessEndpoint.Supply : ProcessEndpoint.Produce;
            return new PlanProcessSetting(ToMaterial(process.MaterialKind, process.MaterialGuidStr), machine, modules, endpoint);
        }

        private static MaterialKey ToMaterial(PlanMaterialKindJson kind, string guid)
        {
            return kind == PlanMaterialKindJson.Fluid ? MaterialKey.Fluid(Guid.Parse(guid)) : MaterialKey.Item(Guid.Parse(guid));
        }
    }
}
```

`Client.Game.asmdef` が `Game.ProductionPlan` を参照する（Task 3 で足し済み）。

`ProductionPlanWireWriter.cs`:

```csharp
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Game.ProductionPlan;
using Server.Event.EventReceive.ProductionPlan;

namespace Client.Game.InGame.ProductionPlan
{
    /// <summary>
    /// 計画モデルをサーバーへ送る形へ直す。既定のままの工程は送らない（自動は保存しない）
    /// Converts a plan model to the wire form; default processes are omitted (auto is never pinned)
    /// </summary>
    public static class ProductionPlanWireWriter
    {
        public static ProductionPlanMessagePack ToWire(ProductionPlanSnapshot plan)
        {
            var targets = plan.Targets.Select(t => new ProductionPlanTargetJsonObject(t.ItemGuid, t.PerMinute)).ToList();
            var belt = plan.Belt is FixedBeltChoice fixedBelt ? ProductionPlanBeltJsonObject.Fixed(fixedBelt.BlockGuid) : ProductionPlanBeltJsonObject.Auto();
            var processes = plan.Processes.Where(p => !p.IsDefault).Select(ToJson).ToList();
            var nodes = plan.NodePositions.Select(n => new ProductionPlanNodePositionJsonObject(Kind(n.Material), n.Material.Guid, n.Position.x, n.Position.y)).ToList();
            return ProductionPlanMessagePack.FromJson(new ProductionPlanJsonObject(plan.PlanGuid, plan.Name, targets, belt, processes, nodes));
        }

        private static ProductionPlanProcessJsonObject ToJson(PlanProcessSetting process)
        {
            var (mode, choice) = process.Machine switch
            {
                ManualRecipeChoice recipe => (PlanMachineModeJson.Recipe, recipe.RecipeGuid.ToString()),
                ManualSourceChoice source => (PlanMachineModeJson.Source, source.BlockGuid.ToString()),
                _ => (PlanMachineModeJson.Auto, (string)null),
            };
            var endpoint = process.Endpoint == ProcessEndpoint.Supply ? PlanEndpointJson.Supply : PlanEndpointJson.Produce;
            return new ProductionPlanProcessJsonObject(Kind(process.Material), process.Material.Guid, mode, choice, process.ModuleItemGuids.Select(g => g.ToString()).ToList(), endpoint);
        }

        private static PlanMaterialKindJson Kind(MaterialKey material) => material.Kind == MaterialKind.Fluid ? PlanMaterialKindJson.Fluid : PlanMaterialKindJson.Item;
    }
}
```

- [x] **Step 5: 保持・購読・送信を書く**

`ClientProductionPlanStore.cs`（共有モデル。書き手はサーバーの応答とエコーだけ）:

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using Client.Game.InGame.Context;
using Client.Game.InGame.ProductionPlan.Model;
using Cysharp.Threading.Tasks;
using Server.Event.EventReceive.ProductionPlan;
using UniRx;
using UnityEngine;

namespace Client.Game.InGame.ProductionPlan
{
    /// <summary>
    /// ワールドの計画一覧のクライアント側の写し。サーバーの一覧取得と放送だけが書き換える
    /// Client-side copy of the world's plan list; only the server's list fetch and broadcasts rewrite it
    /// </summary>
    public sealed class ClientProductionPlanStore
    {
        private readonly ReactiveProperty<IReadOnlyList<ProductionPlanSnapshot>> _plans = new(Array.Empty<ProductionPlanSnapshot>());

        public IReadOnlyReactiveProperty<IReadOnlyList<ProductionPlanSnapshot>> Plans => _plans;

        public void Apply(IReadOnlyList<ProductionPlanMessagePack> plans)
        {
            _plans.Value = ProductionPlanSnapshotConverter.FromWire(plans);
        }

        public async UniTask Refresh(CancellationToken ct)
        {
            // 取れなければ空のまま始め、次の放送で揃う。取れなかった事実はログに残す
            // If the fetch fails, start empty and catch up on the next broadcast; the failure is logged
            var plans = await ClientContext.VanillaApi.Response.ProductionPlan.GetAll(ct);
            if (plans == null)
            {
                Debug.LogError("[ClientProductionPlanStore] failed to fetch production plans at login; the planner shows none until the next change");
                return;
            }
            Apply(plans);
        }

        public bool TryGetPlan(Guid planGuid, out ProductionPlanSnapshot plan)
        {
            foreach (var candidate in _plans.Value)
            {
                if (candidate.PlanGuid != planGuid) continue;
                plan = candidate;
                return true;
            }
            plan = null;
            return false;
        }
    }
}
```

`ProductionPlanNetworkEventHandler.cs`:

```csharp
using Client.Network.API;
using MessagePack;
using Server.Event.EventReceive.ProductionPlan;
using VContainer.Unity;

namespace Client.Game.InGame.ProductionPlan
{
    /// <summary>
    /// 計画一覧の放送を購読して ClientProductionPlanStore へ適用する（前例 HotbarNetworkEventHandler）
    /// Subscribes to plan list broadcasts and applies them to ClientProductionPlanStore (precedent HotbarNetworkEventHandler)
    /// </summary>
    public sealed class ProductionPlanNetworkEventHandler : IInitializable
    {
        private readonly IVanillaApiEvent _vanillaApiEvent;
        private readonly ClientProductionPlanStore _store;

        public ProductionPlanNetworkEventHandler(IVanillaApiEvent vanillaApiEvent, ClientProductionPlanStore store)
        {
            _vanillaApiEvent = vanillaApiEvent;
            _store = store;
        }

        public void Initialize()
        {
            _vanillaApiEvent.SubscribeEventResponse(ProductionPlanEventPacket.EventTag, payload =>
            {
                var packet = MessagePackSerializer.Deserialize<ProductionPlanListMessagePack>(payload);
                _store.Apply(packet.Plans);
            });
        }
    }
}
```

`IProductionPlanEditSender.cs`:

```csharp
using System;
using System.Threading;
using Client.Game.InGame.ProductionPlan.Model;
using Cysharp.Threading.Tasks;

namespace Client.Game.InGame.ProductionPlan
{
    public enum ProductionPlanEditOutcome
    {
        Success,
        Invalid,
        NotFound,
        TooManyPlans,
        RequestFailed,
    }

    /// <summary>
    /// 計画の編集をサーバーへ送る口（画面のコマンドが使い、テストでは偽に替える）
    /// Port that sends plan edits to the server (used by screen commands, faked in tests)
    /// </summary>
    public interface IProductionPlanEditSender
    {
        UniTask<ProductionPlanEditOutcome> Upsert(ProductionPlanSnapshot plan, CancellationToken ct);
        UniTask<ProductionPlanEditOutcome> Delete(Guid planGuid, CancellationToken ct);
    }
}
```

`VanillaProductionPlanEditSender.cs`:

```csharp
using System;
using System.Threading;
using Client.Game.InGame.Context;
using Client.Game.InGame.ProductionPlan.Model;
using Cysharp.Threading.Tasks;
using Game.ProductionPlan;
using Server.Protocol.PacketResponse;

namespace Client.Game.InGame.ProductionPlan
{
    /// <summary>
    /// 計画の編集を va:productionPlanEdit で送り、応答の結果を返す
    /// Sends plan edits over va:productionPlanEdit and returns the response result
    /// </summary>
    public sealed class VanillaProductionPlanEditSender : IProductionPlanEditSender
    {
        public async UniTask<ProductionPlanEditOutcome> Upsert(ProductionPlanSnapshot plan, CancellationToken ct)
        {
            var request = ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack.CreateUpsert(ProductionPlanWireWriter.ToWire(plan));
            return ToOutcome(await ClientContext.VanillaApi.Response.ProductionPlan.Edit(request, ct));
        }

        public async UniTask<ProductionPlanEditOutcome> Delete(Guid planGuid, CancellationToken ct)
        {
            var request = ProductionPlanEditProtocol.ProductionPlanEditRequestMessagePack.CreateDelete(planGuid);
            return ToOutcome(await ClientContext.VanillaApi.Response.ProductionPlan.Edit(request, ct));
        }

        private static ProductionPlanEditOutcome ToOutcome(ProductionPlanEditProtocol.ProductionPlanEditResponseMessagePack response)
        {
            // 応答が無いのは通信の失敗。理由のログは呼び出し側のコマンドが出す
            // No response means the exchange failed; the calling command logs the reason
            if (response == null) return ProductionPlanEditOutcome.RequestFailed;
            return response.Result switch
            {
                ProductionPlanEditResult.Success => ProductionPlanEditOutcome.Success,
                ProductionPlanEditResult.NotFound => ProductionPlanEditOutcome.NotFound,
                ProductionPlanEditResult.TooManyPlans => ProductionPlanEditOutcome.TooManyPlans,
                _ => ProductionPlanEditOutcome.Invalid,
            };
        }
    }
}
```

- [x] **Step 6: 登録と初期データの取得をつなぐ**

`MainGameModelRegistration.cs`（`builder.RegisterEntryPoint<HotbarNetworkEventHandler>();` の直後）:

```csharp
            builder.Register<ClientProductionPlanStore>(Lifetime.Singleton);
            builder.RegisterEntryPoint<ProductionPlanNetworkEventHandler>();
            builder.Register<VanillaProductionPlanEditSender>(Lifetime.Singleton).As<IProductionPlanEditSender>();
```

`MainGameInitializationFinalizer.cs`（`await resolver.Resolve<ClientBlueprintLibrary>().Refresh(default);` の直後）:

```csharp
            // 生産計画の一覧も放送の購読開始より前に初期データとして取る（取得と最初の放送の間の取りこぼしを無くす）
            // Fetch the production plan list as initial data before event dispatch starts (no gap between fetch and the first broadcast)
            await resolver.Resolve<ClientProductionPlanStore>().Refresh(default);
```

- [x] **Step 7: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^Client\.Tests\.ProductionPlan\."`
Expected: ErrorCount 0 / 全 PASS

- [x] **Step 8: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Network moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan moorestech_client/Assets/Scripts/Client.Starter moorestech_client/Assets/Scripts/Client.Tests/ProductionPlan
git commit -m "生産計画の一覧をログイン時に取り、放送で差し替え、編集を送るクライアント側を足す"
```

### Task 5: 画面の骨組み（UI 状態・経路・セッション・モデル・計画の新規/名前変更/削除・タブ・レシピビューアの入口）

Task 3〜4 の確定契約: 下の送信例の Upsert は、新規作成とレシピビューアからの初回作成では `Create`、名前変更や既存計画の内容編集では `Update` に読み替える。L3 の `LoadMainGame()` は実 v8 ではなく EditModeInPlayingTestMod を使う。テストでは解放済みキャンプファイアのレシピの出力品目をサーバーティック経由で解放し、クライアントのカタログに反映するのを待って入口を検証する。

画面を開いて閉じられ、計画を選び・作り・消せ、タブを切り替えられるところまで。タブの中身（Task 6・7）と右の列の設定（Task 8）はこの骨組みの容器へ後から入れる。前例は研究画面（`ResearchTreeState`・`ResearchTreePresenter`・`ResearchTreeView`・`ResearchScreenVisibility`・`ResearchTreeModel`）。

実装時の確認: 計画選択はモックどおり、現在名のボタンから縦スクロールできる一覧を開く。名前40字の計画64件を並べ、ホイールで64件目を表示し選べることを確認した。レシピビューア入口は通信完了まで次の押下をまとめ、完了・拒否・通信失敗後に再操作できる。

**Files:**
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/UI/UIState/UIStateEnum.cs`（末尾に `ProductionPlanner`）
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/UI/UIState/State/ProductionPlanner/ProductionPlannerState.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/UI/UIState/UIStateDictionary.cs`（`ProductionPlannerState` の登録は `MainGameInteractionRegistration.cs` が 215 行で 200 行を超えているので足さず、Step 10 の `ProductionPlannerGameUiRegistration` に置く）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/Routing/UiScreen.cs`・`UiScreenRouting.cs`・`UiScreenTraits.cs`・`UiStateTransitionRules.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ProductionPlannerTab.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ProductionPlannerSession.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ProductionPlannerScreenVisibility.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ProductionPlannerModel.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ProductionPlannerSelection.cs`（「選んでいる計画」の導出の 1 か所）
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionPlannerViewModel.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionPlannerViewModelFactory.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/MaterialRef.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionNumberText.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlanEditing.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlanEditReporter.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/IProductionPlannerCommands.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlannerCommands.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlannerPlanListCommands.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/IProductionPlannerEntryCommands.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlannerEntryCommands.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlanEditGuard.cs`（目標の追加・名前・計画の数の上限を送る前に弾く 1 か所）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/Commands/UiCommandRejectReason.cs`・`UiCommandRejectReasonTable.cs`（拒否理由 8 つ）
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/ProductionPlannerPresenter.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/ProductionPlannerView.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/ProductionPlannerTopBar.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/ProductionMaterialPresenter.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/ProductionPlanner.uss`
- Modify: `moorestech_client/Assets/UI Toolkit/GameUi/GameUiTheme.tss`（研究の行の直後に `@import url("project://database/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/ProductionPlanner.uss");`）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/Recipe/RecipeViewerView.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/Recipe/Parts/CraftRecipeEntryView.cs`（`RecipeEntryPartsContext` に入口のコマンド）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/Recipe/RecipeScreenPresenter.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/Recipe/RecipeViewer.uss`（`recipe-viewer__add-to-plan` の規則。今 115 行）
- Modify: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Recipe/RecipeScreenFixtures.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Recipe/RecipeScreenSubscriptionTest.cs`・`moorestech_client/Assets/Scripts/Client.Tests/Ui/Crosscut/PresenterMountTest.cs`（`new RecipeScreenPresenter(` の残り 2 か所。`grep -rn "new RecipeScreenPresenter(" moorestech_client/Assets/Scripts` の全ヒット）
- Create: `moorestech_client/Assets/Scripts/Client.Starter/Registration/GameUi/Screens/ProductionPlanner/ProductionPlannerGameUiRegistration.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Starter/Registration/MainGameUiRegistration.cs`（`ChallengeGameUiRegistration.Register(builder);` の直後に 1 行）
- Modify: `Localization/localization.csv`・`moorestech_client/Assets/Scripts/Client.Localization/_CompileRequester.cs`
- Modify: `.agents/skills/ref-uitk-design/references/visual-vocabulary.md`（§1 の全画面の例外に 1 行）
- Modify（新しい状態・画面の宣言漏れを落とすテスト。ResearchTree の行を写して ProductionPlanner の行を足す）:
  - `moorestech_client/Assets/Scripts/Client.Tests/UIState/Control/UIStateMovementLockDeclarationTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/UIState/Sprint/UIStateSprintToggleDeclarationTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/Routing/UiStateTransitionRulesTest.cs`（`AllowedPairs` に `(PlayerInventory, ProductionPlanner)` と `(ProductionPlanner, PlayerInventory)`）
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/Routing/UiScreenRoutingTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/Routing/UiActiveLayerTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Shell/ScreenBackdropViewTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/Train/TrainRidingHudViewModelTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/Hotbar/HotbarViewModelFactoryTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/Routing/UiScreenTraitsStageLeftPaddingTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Inventory/InventoryScreenVisibilityTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/UIState/Control/UIStateKeyHintCatalogTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/Inventory/Equipment/EquipmentWheelGateTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/Inventory/Grab/GrabOverlayViewModelFactoryTest.cs`
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/Tutorial/KeyControlHintModelTest.cs`（`UIStateDictionary` の引数）
  - `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Inventory/Support/UiRoutingStateTestFactory.cs`（同上）
  - `moorestech_client/Assets/Scripts/Client.Tests/UIState/NestedPause/UIStateNestedPauseMovementLockTest.cs`（同上）
  - `moorestech_client/Assets/Scripts/Client.Tests/UIState/Control/UIStateControlTest.cs`（同上）
  - `moorestech_client/Assets/Scripts/Client.Tests/PlaceSystem/Common/PlacementHeightOffsetSingleSourceTest.cs`（同上）
  - `moorestech_client/Assets/Scripts/Client.Tests/Player/Sprint/SprintUiPolicyConnectionTest.cs`（同上）
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlanEditingTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlannerEntryCommandsTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/FakeProductionPlanEditSender.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlanEditGuardTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ProductionPlannerSelectionTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/ProductionNumberTextTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/ProductionPlannerScreenTestKit.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/RecordingProductionPlannerCommands.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/ProductionPlannerViewLayoutTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/EditModeInPlayingTest/Ui/ProductionPlanner/ProductionPlannerScreenOpenCloseTest.cs`

**Interfaces:**
- Consumes: Task 1〜4 の全部、`IUiStateTransitionRequester.RequestTransition(UIStateEnum)`、`IUiCommandResultToaster.Report(string, UiCommandResult)`、`UiCommandAccepted.Instance`・`UiCommandRejected.Of(UiCommandRejectReason)`、`ModalRequestService.RequestInputModal(title, message, buttonText, ct)`／`RequestModal(title, message, buttonText, ModalVariant.Confirm, ct)` と `ModalRequestHandle.Response`（`(ModalResult, string)`）・`ModalLogic.HasConfirmableText`、`UiRoutingState.Current`（`UiRoutingSnapshot.Screen`）、`GameUiRoot.GetLayer(UiLayer.OverlayPanel, UiFamily.Stage)`、`GamePanel`・`ModeSwitch<T>`・`IconButton`・`FormButton`・`LocalizedLabel`・`GameIcon`、`GameContentPresentation.Item/Block/Fluid/ItemName`、`UiText.FromContent(ContentLocalizationKeys.BlockName(guid)/FluidName(guid))`
- Produces（`Client.Ui.State.ProductionPlanner`）:
  - `enum ProductionPlannerTab { Graph, MergedList, Tree, RawTable }`
  - `sealed class ProductionPlannerSession`（`void SelectPlan(Guid)`・`bool TryGetSelectedPlanGuid(out Guid)`・`void SelectTab(ProductionPlannerTab)`・`ProductionPlannerTab Tab`・`void SelectProcess(MaterialKey)`・`void ClearProcessSelection()`・`bool TryGetSelectedProcess(out MaterialKey)`・`void SetShowPower(bool)`・`bool ShowPower`・`IObservable<Unit> OnChanged`）
  - `static class ProductionPlannerScreenVisibility { static bool IsShown(UiRoutingSnapshot) }`
  - `static class ProductionPlannerSelection { static bool TryResolve(IReadOnlyList<ProductionPlanSnapshot> plans, ProductionPlannerSession session, out ProductionPlanSnapshot plan) }`（選択が無い・消えたら先頭を選んだことにする。表示〈VM〉と編集先〈全コマンド〉がここだけを通る）
  - `sealed class ProductionPlannerModel : IInitializable`（`IReadOnlyReactiveProperty<ProductionPlannerViewModel> Current`）
  - ViewModel: `sealed class ProductionPlannerViewModel(IReadOnlyList<PlanListEntry> plans, PlannerPlanState plan, ProductionPlannerTab tab)`（`static Empty`）、`sealed class PlanListEntry(Guid planGuid, string name, bool isSelected)`、`abstract class PlannerPlanState`・`sealed class NoPlanState`（`Instance`）・`sealed class PlanReadyState(PlanContext context)`、`sealed class PlanContext(ProductionPlanSnapshot plan, ProductionPlanResult result, ProductionCatalog catalog, bool hasSelectedProcess, MaterialKey selectedProcess, bool showPower)`（`bool TryGetSelectedProcess(out MaterialKey)`）
  - `abstract class MaterialRef`・`ItemMaterialRef(ItemId)`・`FluidMaterialRef(FluidId)`・`UnresolvedMaterialRef(MaterialKey)`、`static class MaterialRefResolver { static MaterialRef Resolve(MaterialKey) }`
  - `static class ProductionNumberText`（`static UiText PerMinute(double)`・`static UiText MachineCount(double exact, int ceiling)`・`static string Decimal(double)`）
  - Commands: `static class ProductionPlanEditing`（純関数: `AddTarget`・`SetTargetPerMinute`・`RemoveTarget`・`SetProcessSetting`・`SetBelt`・`SetNodePosition`・`Rename`・`CreateEmpty`）、`static class ProductionPlanEditGuard`（`TryAcceptTarget(ProductionCatalog, ProductionPlanSnapshot, Guid itemGuid, out UiCommandRejectReason)`・`TryAcceptName(string, out UiCommandRejectReason)`・`TryAcceptNewPlan(int planCount, out UiCommandRejectReason)`。上限は `ProductionPlanValidator` の定数を参照し、数を写さない）、`interface IProductionPlannerCommands`（下の Step 6）、`interface IProductionPlannerEntryCommands { void AddTargetAndOpen(ItemId itemId); }`
  - `UiCommandRejectReason` に `ProductionPlanInvalid`・`ProductionPlanNotFound`・`ProductionPlanTooMany`・`ProductionPlanRequestFailed`・`ProductionPlanTargetLocked`・`ProductionPlanTargetNotProducible`・`ProductionPlanTargetsFull`・`ProductionPlanNameTooLong`
- Produces（`Client.Ui.Screens.ProductionPlanner`）: `ProductionPlannerPresenter : IInitializable`、`ProductionPlannerView : VisualElement`（`Render(ProductionPlannerViewModel)`・`SetShown(bool)`・`VisualElement TabContent(ProductionPlannerTab)`・`VisualElement SideColumn`・`VisualElement GraphFooter`）、`ProductionMaterialPresenter`（`bool TryIcon(MaterialRef, out UiIcon)`・`UiText Name(MaterialRef)`・`UiIcon MachineIcon(ProductionMachine)`・`UiText MachineName(ProductionMachine)`・`UiText BlockName(Guid)`・`UiIcon ItemIcon(ItemId)`）

- [x] **Step 1: 失敗するテストを書く**

`ProductionPlanEditingTest.cs`:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Commands;
using NUnit.Framework;
using UnityEngine;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    public class ProductionPlanEditingTest
    {
        private static readonly Guid ItemA = Guid.Parse("00000000-0000-0000-0000-00000000a001");
        private static readonly Guid ItemB = Guid.Parse("00000000-0000-0000-0000-00000000a002");

        [Test]
        public void 目標の追加は同じアイテムなら足さず毎分量の変更と削除ができる()
        {
            var plan = ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), "p");
            plan = ProductionPlanEditing.AddTarget(plan, ItemA, 10);
            plan = ProductionPlanEditing.AddTarget(plan, ItemA, 10);
            plan = ProductionPlanEditing.AddTarget(plan, ItemB, 10);
            Assert.AreEqual(2, plan.Targets.Count);

            plan = ProductionPlanEditing.SetTargetPerMinute(plan, ItemB, 45);
            Assert.AreEqual(45d, plan.Targets.Single(t => t.ItemGuid == ItemB).PerMinute);

            plan = ProductionPlanEditing.RemoveTarget(plan, ItemA);
            Assert.AreEqual(ItemB, plan.Targets.Single().ItemGuid);
        }

        [Test]
        public void 工程の設定は既定へ戻すと一覧から消える()
        {
            var material = MaterialKey.Item(ItemA);
            var plan = ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), "p");
            plan = ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Supply));
            Assert.AreEqual(1, plan.Processes.Count);
            plan = ProductionPlanEditing.SetProcessSetting(plan, PlanProcessSetting.Default(material));
            Assert.AreEqual(0, plan.Processes.Count);
        }

        [Test]
        public void 箱の位置は同じ素材なら上書きする()
        {
            var material = MaterialKey.Item(ItemA);
            var plan = ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), "p");
            plan = ProductionPlanEditing.SetNodePosition(plan, material, new Vector2(1, 2));
            plan = ProductionPlanEditing.SetNodePosition(plan, material, new Vector2(3, 4));
            Assert.IsTrue(plan.TryGetNodePosition(material, out var position));
            Assert.AreEqual(new Vector2(3, 4), position);
            Assert.AreEqual(1, plan.NodePositions.Count);
        }
    }
}
```

`FakeProductionPlanEditSender.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Cysharp.Threading.Tasks;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 送った計画を記録し、決めた結果を返す偽
    /// Fake that records sent plans and returns a preset outcome
    /// </summary>
    public sealed class FakeProductionPlanEditSender : IProductionPlanEditSender
    {
        public List<ProductionPlanSnapshot> Upserts { get; } = new();
        public List<Guid> Deletes { get; } = new();
        public ProductionPlanEditOutcome NextOutcome { get; private set; } = ProductionPlanEditOutcome.Success;

        public void SetNextOutcome(ProductionPlanEditOutcome outcome)
        {
            NextOutcome = outcome;
        }

        public UniTask<ProductionPlanEditOutcome> Upsert(ProductionPlanSnapshot plan, CancellationToken ct)
        {
            Upserts.Add(plan);
            return UniTask.FromResult(NextOutcome);
        }

        public UniTask<ProductionPlanEditOutcome> Delete(Guid planGuid, CancellationToken ct)
        {
            Deletes.Add(planGuid);
            return UniTask.FromResult(NextOutcome);
        }
    }
}
```

`ProductionPlannerEntryCommandsTest.cs`（解放済みなら選択中の計画へ毎分 10 で足して開く・計画が無ければ作る・未解放と送信失敗はトーストで止まる）:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.UI.UIState;
using Client.Tests.Ui.Screens;
using Client.Tests.Ui.State.Recipe.Source;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.Routing;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    public class ProductionPlannerEntryCommandsTest : ScreenTestHost
    {
        private static readonly Guid MinedItem = Guid.Parse("00000000-0000-0000-1234-000000000001");
        private FakeProductionPlanEditSender _sender;
        private FakeGameUnlockStateData _unlock;
        private RecordingTransitionRequester _requester;
        private ProductionPlannerSession _session;
        private ProductionPlannerEntryCommands _commands;
        private ItemId _item;

        [SetUp]
        public void SetUp()
        {
            // 品目は forUnitTest の TestElectricMiner が掘る item1（機械で作れる品目）。ブロックと採掘機は解放しておく
            // The item is item1, mined by forUnitTest's TestElectricMiner (machine-makeable); blocks and the miner are unlocked
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _item = MasterHolder.ItemMaster.GetItemId(MinedItem);
            _sender = new FakeProductionPlanEditSender();
            _unlock = new FakeGameUnlockStateData();
            foreach (var block in MasterHolder.BlockMaster.Blocks.Data) _unlock.SetBlock(block.BlockGuid, true);
            _requester = new RecordingTransitionRequester();
            _session = new ProductionPlannerSession();
            _commands = new ProductionPlannerEntryCommands(new ClientProductionPlanStore(), _session, _sender, new CatalogFromUnlock(_unlock), _requester, Toaster);
        }

        [Test]
        public void 計画が無ければ作って目標を足し画面を開く()
        {
            _unlock.SetItem(_item, true);
            _commands.AddTargetAndOpen(_item);

            var sent = _sender.Upserts.Single();
            Assert.AreEqual(MasterHolder.ItemMaster.GetItemGuid(_item), sent.Targets.Single().ItemGuid);
            Assert.AreEqual(ProductionPlannerEntryCommands.DefaultPerMinute, sent.Targets.Single().PerMinute);
            Assert.IsTrue(_session.TryGetSelectedPlanGuid(out var selected));
            Assert.AreEqual(sent.PlanGuid, selected);
            CollectionAssert.AreEqual(new[] { UIStateEnum.ProductionPlanner }, _requester.Requested);
        }

        [Test]
        public void 未解放のアイテムは足さずトーストを出す()
        {
            _unlock.SetItem(_item, false);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner"));
            _commands.AddTargetAndOpen(_item);
            Assert.AreEqual(0, _sender.Upserts.Count);
            Assert.AreEqual(1, ShownToasts.Count);
            Assert.AreEqual(0, _requester.Requested.Count);
        }

        [Test]
        public void 送信に失敗したら画面を開かずトーストを出す()
        {
            _unlock.SetItem(_item, true);
            _sender.SetNextOutcome(ProductionPlanEditOutcome.RequestFailed);
            UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner"));
            _commands.AddTargetAndOpen(_item);
            Assert.AreEqual(1, ShownToasts.Count);
            Assert.AreEqual(0, _requester.Requested.Count);
        }

        // 呼ばれた時点の解放状態からカタログを組む偽（本番の ProductionCatalogSource と同じ組み立て）
        // Fake that builds the catalog from the unlock state at call time (the same build as the real ProductionCatalogSource)
        private sealed class CatalogFromUnlock : Client.Ui.State.ProductionPlanner.Catalog.IProductionCatalogLookup
        {
            private readonly FakeGameUnlockStateData _unlock;

            public CatalogFromUnlock(FakeGameUnlockStateData unlock)
            {
                _unlock = unlock;
            }

            public Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog GetCurrent() => Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalogFromMaster.Build(_unlock, 1);
        }

        private sealed class RecordingTransitionRequester : IUiStateTransitionRequester
        {
            public List<UIStateEnum> Requested { get; } = new();

            public bool RequestTransition(UIStateEnum requested)
            {
                Requested.Add(requested);
                return true;
            }
        }
    }
}
```

`FakeProductionPlanEditSender` は同期に完了する `UniTask` を返すので、`AddTargetAndOpen` の中の `await` はその場で進み、テストは待たずに結果を見られる。

`ProductionNumberTextTest.cs`（英語に固定して文字列を見る。`ScreenTestHost` が `english` に固定する）:

```csharp
using Client.Localization;
using Client.Tests.Ui.Screens;
using Client.Ui.State.ProductionPlanner.ViewModel;
using NUnit.Framework;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class ProductionNumberTextTest : ScreenTestHost
    {
        [TestCase(2.4d, 3, "3 machines (2.4)")]
        [TestCase(2d, 2, "2 machines (2.0)")]
        [TestCase(0.125d, 1, "1 machines (0.1)")]
        public void 台数は切り上げと小数1桁を併記する(double exact, int ceiling, string expected)
        {
            Assert.AreEqual(expected, ProductionNumberText.MachineCount(exact, ceiling).Resolve());
        }

        [TestCase(30d, "30/min")]
        [TestCase(7.5d, "7.5/min")]
        [TestCase(0.333333d, "0.33/min")]
        public void 毎分量は整数なら整数で小数は2桁まで(double value, string expected)
        {
            Assert.AreEqual(expected, ProductionNumberText.PerMinute(value).Resolve());
        }
    }
}
```

`UiText.Resolve()`（`Client.Ui.State/Text/UiText.cs`）で今の言語の文字列にして比べる。

`ProductionPlannerScreenTestKit.cs`（L1 の部品。マスタを読み、テスト mod の実在のアイテムとブロックで鉱石チェーンを組む。名前と画像の引き当てで落ちないように）:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.Screens.Research;
using Client.Ui.Content;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Core.Master;
using UnityEngine;
using Fixture = Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 生産計画画面の L1 用の VM と表示素材
    /// View models and display material for planner L1 tests
    /// </summary>
    public static class ProductionPlannerScreenTestKit
    {
        public static readonly Guid PlanGuid = Guid.Parse("10000000-0000-4000-8000-000000000001");

        public static GameContentPresentation LoadMasterAndContent(Texture2D texture) => ResearchScreenTestKit.LoadMasterAndContent(texture);

        // 鉱石チェーン（インゴット 30/分: 炉 2 台・粉砕機 0.5 台・採掘機 0.125 台・電力 150）
        // Ore chain (ingot 30/min: 2 furnaces, 0.5 crusher, 0.125 miner, 150 power)
        public static ProductionPlannerViewModel OreChainPlan(ProductionPlannerTab tab, bool showPower) => Build(tab, showPower, false);

        // 同じ計画で目標の工程（インゴット）を押した状態
        // The same plan with the target process (ingot) selected
        public static ProductionPlannerViewModel OreChainPlanWithSelectedTarget() => Build(ProductionPlannerTab.Graph, false, true);

        private static ProductionPlannerViewModel Build(ProductionPlannerTab tab, bool showPower, bool selectTarget)
        {
            // テスト mod の先頭のアイテム 3 つとブロック 3 つを鉱石・粉・インゴットと採掘機・粉砕機・炉に当てる
            // Map the test mod's first three items and blocks onto ore, dust, ingot and miner, crusher, furnace
            var items = MasterHolder.ItemMaster.GetItemAllIds().Take(3).Select(MasterHolder.ItemMaster.GetItemGuid).ToArray();
            var blocks = MasterHolder.BlockMaster.Blocks.Data.Take(3).Select(b => b.BlockGuid).ToArray();
            var ore = MaterialKey.Item(items[0]);
            var dust = MaterialKey.Item(items[1]);
            var ingot = MaterialKey.Item(items[2]);
            var miner = Machine(blocks[0], 50, 0);
            var crusher = Machine(blocks[1], 40, 0);
            var furnace = Machine(blocks[2], 30, 2);
            // 3 品目を解放済みにする（右の列の品目一覧に粉・鉱石が並ぶ。目標のインゴットは外れる）
            // Unlock the three items (the side-column item list shows dust and ore; the target ingot is excluded)
            var recipes = new[]
            {
                Fixture.Recipe(Fixture.CrushRecipe, crusher, 4, new[] { Fixture.Amount(ore, 1) }, new[] { Fixture.Amount(dust, 2) }),
                Fixture.Recipe(Fixture.SmeltRecipe, furnace, 8, new[] { Fixture.Amount(dust, 1) }, new[] { Fixture.Amount(ingot, 2) }),
            };
            var catalog = new ProductionCatalog(recipes, new[] { new ProductionSource(miner, ore, 60) }, new[] { Fixture.Belt(1, 0, 120) }, Array.Empty<ProductionModule>(), 1, new System.Collections.Generic.HashSet<Guid> { ore.Guid, dust.Guid, ingot.Guid });
            var plan = new ProductionPlanSnapshot(PlanGuid, "Iron", new[] { new PlanTarget(ingot.Guid, 30) }, AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanNodePosition>());
            var context = new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, selectTarget, ingot, showPower);
            return new ProductionPlannerViewModel(new[] { new PlanListEntry(PlanGuid, "Iron", true) }, new PlanReadyState(context), tab);
        }

        private static ProductionMachine Machine(Guid blockGuid, double watts, int slots)
        {
            return new ProductionMachine(blockGuid, MasterHolder.BlockMaster.GetBlockId(blockGuid), 0, new ElectricPowerSpec(watts), slots, false);
        }
    }
}
```

`RecordingProductionPlannerCommands.cs`（前例 `RecordingResearchTreeCommands`。`MaterialKey` は `ToNodeKey()` の形で記録する）:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.TestDoubles;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Commands;
using UnityEngine;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 生産計画画面の操作を記録する偽
    /// Fake recording production planner operations
    /// </summary>
    internal sealed class RecordingProductionPlannerCommands : CommandRecorder<string>, IProductionPlannerCommands
    {
        public void SelectPlan(Guid planGuid) => Record($"selectPlan:{planGuid}");
        public void CreatePlan() => Record("createPlan");
        public void RenameSelectedPlan() => Record("renamePlan");
        public void DeleteSelectedPlan() => Record("deletePlan");
        public void SelectTab(ProductionPlannerTab tab) => Record($"selectTab:{tab}");
        public void SetShowPower(bool showPower) => Record($"setShowPower:{showPower}");
        public void SelectProcess(MaterialKey material) => Record($"selectProcess:{material.ToNodeKey()}");
        public void ClearProcessSelection() => Record("clearProcess");
        public void SetTargetPerMinute(Guid itemGuid, double perMinute) => Record($"setTarget:{itemGuid}:{perMinute}");
        public void RemoveTarget(Guid itemGuid) => Record($"removeTarget:{itemGuid}");
        public void AddTarget(Guid itemGuid) => Record($"addTarget:{itemGuid}");
        public void ChooseCandidate(MaterialKey material, ResolvedProcess candidate, IReadOnlyList<Guid> fittedModules) => Record($"choose:{material.ToNodeKey()}:{candidate.GetType().Name}");
        public void ChooseAuto(MaterialKey material, IReadOnlyList<Guid> fittedModules) => Record($"chooseAuto:{material.ToNodeKey()}");
        public void SetEndpoint(MaterialKey material, ProcessEndpoint endpoint) => Record($"endpoint:{material.ToNodeKey()}:{endpoint}");
        public void SetModules(MaterialKey material, Guid[] moduleItemGuids) => Record($"modules:{material.ToNodeKey()}:{string.Join(",", moduleItemGuids)}");
        public void SetBelt(PlanBeltChoice belt) => Record($"belt:{belt.GetType().Name}");
        public void MoveNode(MaterialKey material, Vector2 treePosition) => Record($"move:{material.ToNodeKey()}:{treePosition}");
    }
}
```

`ProductionPlannerViewLayoutTest.cs`（舞台いっぱい・上の帯・4 つのタブ・右の列・持ち物が出ないこと）:

```csharp
using System.Linq;
using Client.Tests.Ui.TestDoubles;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Ui.Content;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.State.ProductionPlanner;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Kit = Client.Tests.Ui.Screens.ProductionPlanner.ProductionPlannerScreenTestKit;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    public class ProductionPlannerViewLayoutTest : ScreenTestHost
    {
        private Texture2D _texture;
        private ProductionPlannerView _view;
        private RecordingProductionPlannerCommands _commands;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            var content = Kit.LoadMasterAndContent(_texture);
            _commands = new RecordingProductionPlannerCommands();
            _view = new ProductionPlannerView(_commands, new ProductionMaterialPresenter(content), new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f)));
            _view.Render(Kit.OreChainPlan(ProductionPlannerTab.Graph, false));
            _view.SetShown(true);
            UiLayerStack.Build(rootVisualElement).GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(_view);
            simulate.FrameUpdate();
            simulate.FrameUpdate();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_texture);
        }

        [Test]
        public void 舞台いっぱいに上の帯とタブと右の列が出る()
        {
            var panel = _view.Q("production-planner-panel");
            var stage = panel.parent.parent.worldBound;
            Assert.AreEqual(stage.width, panel.worldBound.width, 1f, "左右いっぱい");
            Assert.IsNotNull(_view.Q("production-planner-tab-graph"));
            Assert.IsNotNull(_view.Q("production-planner-tab-merged"));
            Assert.IsNotNull(_view.Q("production-planner-tab-tree"));
            Assert.IsNotNull(_view.Q("production-planner-tab-raw"));
            Assert.Greater(_view.TabContent(ProductionPlannerTab.Graph).worldBound.width, _view.SideColumn.worldBound.width * 2f, "左の大部分がタブの中身");
        }

        [Test]
        public void タブを押すとコマンドへ渡る()
        {
            ClickTab("production-planner-tab-tree");
            CollectionAssert.Contains(_commands.Issued.ToList(), "selectTab:Tree");
        }

        // 押し方は ModeSwitchTest と同じ（選択肢の Button の中心をクリック）
        // Pressed the same way as ModeSwitchTest (click the option Button's center)
        private void ClickTab(string testid)
        {
            simulate.Click(_view.Q<Button>(testid).worldBound.center);
            simulate.FrameUpdate();
        }
    }
}
```

`RecordingProductionPlannerCommands` は `CommandRecorder<string>` を継ぎ、記録は `Issued` で読む（`Client.Tests/Ui/TestDoubles/CommandRecorder.cs`）。

`ProductionPlannerScreenOpenCloseTest.cs`（L3。前例 `Stage4ScreenSetGameUiTest` の前段と同じ）:

```csharp
using System.Collections;
using System.Linq;
using Client.Game.InGame.Context;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.UI.UIState;
using Client.Playtest.Operations;
using Client.Playtest.Operations.Ui;
using Client.Ui.Foundation.Root;
using Client.Ui.State.ProductionPlanner.Commands;
using Core.Master;
using Cysharp.Threading.Tasks;
using Game.UnlockState;
using NUnit.Framework;
using UnityEditor;
using UnityEngine.TestTools;
using VContainer;
using static Client.Tests.EditModeInPlayingTest.Util.EditModeInPlayingTestUtil;
using static Client.Tests.EditModeInPlayingTest.Ui.UiStateTransitionWait;
using UnityEngine.UIElements;

namespace Client.Tests.EditModeInPlayingTest.Ui.ProductionPlanner
{
    [Category("CiShardClientPlay1")]
    public class ProductionPlannerScreenOpenCloseTest
    {
        [UnityTest]
        public IEnumerator レシピビューアの入口で計画ができて画面が開きインベントリへ戻れる()
        {
            EnterPlayModeUtil();

            // yield return new EnterPlayMode は必ず[UnityTest]関数の直下で呼び出すこと
            // Always call yield return new EnterPlayMode directly under the [UnityTest] function
            yield return new EnterPlayMode(expectDomainReload: true);
            LogAssert.ignoreFailingMessages = true;
            yield return TestBody().ToCoroutine();
            yield return new ExitPlayMode();
            SessionState.SetBool("DebugObjectsBootstrap_Disabled", false);

            #region Internal

            async UniTask TestBody()
            {
                await LoadMainGame();
                await UniTask.DelayFrame(5);
                var resolver = ClientDIContext.DIContainer.DIContainerResolver;
                var uiStateControl = resolver.Resolve<UIStateControl>();
                var root = GameUiRoot.Instance.GetRootElement();
                await PlaytestSetup.CreateFlatGroundAndWarp();
                await PlaytestSkitOps.SkipOpeningSkitIfPlaying(5f);

                // 目標にできる品目（解放済みで機械か採掘で作れる）を1つ選び、インベントリから入口のコマンドで開く。v8 では開始時に解放済みの風力掘削機が掘る石・原木が当たる
                // Pick one target-able item (unlocked, machine- or miner-made) and open via the entry command; in v8 the initially unlocked wind miner's stone and logs qualify
                var catalog = resolver.Resolve<Client.Ui.State.ProductionPlanner.Catalog.IProductionCatalogLookup>().GetCurrent();
                var unlocked = resolver.Resolve<IGameUnlockStateData>().ItemUnlockStateInfos.First(pair => pair.Value.IsUnlocked && catalog.CanBeTarget(MasterHolder.ItemMaster.GetItemGuid(pair.Key))).Key;
                await TransitionTo(uiStateControl, UIStateEnum.PlayerInventory);
                resolver.Resolve<IProductionPlannerEntryCommands>().AddTargetAndOpen(unlocked);
                await UniTask.WaitUntil(() => uiStateControl.CurrentState == UIStateEnum.ProductionPlanner).Timeout(System.TimeSpan.FromSeconds(10));
                await UniTask.WaitUntil(() => IsShown("production-planner-panel")).Timeout(System.TimeSpan.FromSeconds(5));

                // 計画がサーバーから戻り、画面に出ている
                // The plan came back from the server and the screen shows it
                var store = resolver.Resolve<ClientProductionPlanStore>();
                await UniTask.WaitUntil(() => store.Plans.Value.Count == 1).Timeout(System.TimeSpan.FromSeconds(10));
                Assert.AreEqual(MasterHolder.ItemMaster.GetItemGuid(unlocked), store.Plans.Value[0].Targets.Single().ItemGuid);
                Assert.IsFalse(IsShown("inventory-panel"), "持ち物は出ない");

                // インベントリへ戻る
                // Return to the inventory
                await TransitionTo(uiStateControl, UIStateEnum.PlayerInventory);
                await UniTask.WaitUntil(() => !IsShown("production-planner-panel") && IsShown("inventory-panel")).Timeout(System.TimeSpan.FromSeconds(5));

                #region Internal

                // 祖先まで display が Flex で、幅がある
                // Display is Flex up the ancestors and the element has width
                bool IsShown(string testid)
                {
                    var element = root.Q(testid);
                    if (element == null || element.worldBound.width <= 0f) return false;
                    for (var current = element; current != null; current = current.parent)
                    {
                        if (current.resolvedStyle.display == UnityEngine.UIElements.DisplayStyle.None) return false;
                    }
                    return true;
                }

                #endregion
            }

            #endregion
        }
    }
}
```

`TransitionTo` は `UiStateTransitionWait`（`Client.Tests/EditModeInPlayingTest/Ui/UiStateTransitionWait.cs`）。持ち物パネルの testid は `inventory-panel`（`Client.Ui/Screens/Inventory/Panel/InventoryView.cs`）。

- [x] **Step 2: テストが失敗することを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `UIStateEnum.ProductionPlanner` などが無いコンパイルエラー

- [x] **Step 3: UI 状態と経路を足す**

`UIStateEnum.cs` の末尾に `ProductionPlanner,`。

`ProductionPlannerState.cs`（前例 `ResearchTreeState`。閉じ先はインベントリ。右短押しは画面全体が UI なので「UI の外」の判定をせず受ける）:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.Control;
using Client.Game.InGame.UI.UIState.State.CancelInput;
using Client.Input;
using Mooresmaster.Localization.Generated;

namespace Client.Game.InGame.UI.UIState.State
{
    /// <summary>
    /// 生産計画画面のステート。Esc と右短押しでインベントリへ戻る
    /// UI state of the production planner; Esc and a right short press return to the inventory
    /// </summary>
    public class ProductionPlannerState : IUIState
    {
        private readonly RightShortPressInputService _rightShortPressInputService;

        public ProductionPlannerState(RightShortPressInputService rightShortPressInputService)
        {
            _rightShortPressInputService = rightShortPressInputService;
        }

        public void OnEnter(UITransitContext context)
        {
            // 他ステート滞在中の古い押下を捨て、カーソルを出す
            // Drop stale presses from other states and show the cursor
            _rightShortPressInputService.ResetPressState();
            InputManager.MouseCursorVisible(true);
        }

        public UITransitContext GetNextUpdate()
        {
            // 画面は舞台いっぱいで「UI の外」が無いので、右短押しは UI の上でも閉じる
            // The screen covers the stage with no "outside the UI", so a right short press closes even over the UI
            var isRightShortPressed = _rightShortPressInputService.TryConsumeShortPressOutsideUi(false);
            if (InputManager.UI.CloseUI.GetKeyDown || isRightShortPressed) return new UITransitContext(UIStateEnum.PlayerInventory);
            return null;
        }

        public void OnExit()
        {
            InputManager.MouseCursorVisible(false);
        }

        public bool AllowsSprintToggle() => false;

        public bool LocksPlayerMovement() => false;

        public IReadOnlyList<KeyHint> GetKeyHints() => ProductionPlannerStateHints.Hints;
    }

    internal static class ProductionPlannerStateHints
    {
        // 閉じる案内は上の帯に集約し、下の動力表示を空ける
        // Keep close controls in the top bar and the power totals unobstructed
        public static readonly IReadOnlyList<KeyHint> Hints = System.Array.Empty<KeyHint>();
    }
}
```

閉じる案内は上の帯に Esc と右短押しを表示し、生産計画ステートの左下のキー表示は空にする。右ボタンのドラッグでグラフをパンしないこと（`UiPressGesture` は左ボタンだけを受ける）は Task 9 の録画テストで確かめる。

`UIStateDictionary.cs`: ctor の引数の最後（`BuildMenuState buildMenuState` の後）に `ProductionPlannerState productionPlannerState` を足し、`_stateDictionary.Add(UIStateEnum.BuildMenu, buildMenuState);` の直後に足す:

```csharp
            _stateDictionary.Add(UIStateEnum.ProductionPlanner, productionPlannerState);
```

ctor を null で呼ぶテスト 6 か所の引数を 12 個から 13 個にする（`new UIStateDictionary(null, null, null, null, null, null, null, null, null, null, null, null, null)`）: `Client.Tests/Ui/State/Tutorial/KeyControlHintModelTest.cs:59`・`Client.Tests/Ui/Screens/Inventory/Support/UiRoutingStateTestFactory.cs:41`・`Client.Tests/UIState/NestedPause/UIStateNestedPauseMovementLockTest.cs:74`・`Client.Tests/UIState/Control/UIStateControlTest.cs:130`・`Client.Tests/PlaceSystem/Common/PlacementHeightOffsetSingleSourceTest.cs:117`・`Client.Tests/Player/Sprint/SprintUiPolicyConnectionTest.cs:49`（`grep -rn "new UIStateDictionary(" moorestech_client/Assets/Scripts` の全ヒット。Files に足してある）。

`UiScreen.cs`: 末尾に `ProductionPlanner,`。`UiScreenRouting.cs`: `case UIStateEnum.ProductionPlanner: return UiScreen.ProductionPlanner;`（ResearchTree の行の直後）。`UiScreenTraits.cs` の表（ResearchTree の行の直後。研究と同じく全面を覆い、常時 HUD を出さない）:

```csharp
                { UiScreen.ProductionPlanner, new UiScreenTraits(false, false, true, true, false, false, true, true) },
```

（`grab` は false。この画面は持ち物を出さず、掴んだアイテムの表示が要らない。）

`UiStateTransitionRules.cs`:

```csharp
                UIStateEnum.PlayerInventory => requested == UIStateEnum.GameScreen || requested == UIStateEnum.ProductionPlanner,
                UIStateEnum.ProductionPlanner => requested == UIStateEnum.PlayerInventory,
```

宣言漏れを落とすテストに足す行（どれも ResearchTree の行の直後。値は上の traits〈grab=false・backdrop=true・alwaysOnHud=false・trainHud=false・collapsesStageLeftPadding=true・coversGameLayer=true〉から決まる）:

| ファイル（`moorestech_client/Assets/Scripts/Client.Tests/` から） | 足す行 |
|---|---|
| `UIState/Control/UIStateMovementLockDeclarationTest.cs` | `{ typeof(ProductionPlannerState), false },` |
| `UIState/Sprint/UIStateSprintToggleDeclarationTest.cs` | `{ typeof(ProductionPlannerState), false },` |
| `UIState/Control/UIStateKeyHintCatalogTest.cs` | `EveryScreenHintCountMatchesAdr` に `Assert.AreEqual(0, ProductionPlannerStateHints.Hints.Count);`、`EachStateReturnsItsOwnHintTable` に `Assert.AreSame(ProductionPlannerStateHints.Hints, new ProductionPlannerState(null).GetKeyHints());` |
| `Ui/State/Routing/UiStateTransitionRulesTest.cs` | `AllowedPairs` に `(UIStateEnum.PlayerInventory, UIStateEnum.ProductionPlanner),` と `(UIStateEnum.ProductionPlanner, UIStateEnum.PlayerInventory),`。直前のコメント `// 同じ状態どうし以外で許す 7 組。…` の「7 組」を「9 組」に、英語の `The seven allowed pairs` を `The nine allowed pairs` に。`遷移の許可表は全組でテストに書いた表と一致する` の中のコメント「12 値の全組を回し、同じ状態どうしと 7 組だけが真」も「13 値…9 組」（英語 `12 values`→`13 values`・`seven pairs`→`nine pairs`）に |
| `Ui/Routing/UiScreenRoutingTest.cs` | 状態の表に `{ UIStateEnum.ProductionPlanner, UiScreen.ProductionPlanner },`、`ExpectedTraits` に `{ UiScreen.ProductionPlanner, new[] { false, false, true, true, false, false } },`、145 行目の条件を `screen != UiScreen.ResearchTree && screen != UiScreen.ProductionPlanner` に |
| `Ui/Routing/UiScreenTraitsStageLeftPaddingTest.cs` | `[TestCase(UiScreen.ProductionPlanner, true)]` |
| `Ui/State/Routing/UiActiveLayerTest.cs` | `[TestCase(UiScreen.ProductionPlanner)]`（ゲームの層を覆う画面） |
| `Ui/Screens/Shell/ScreenBackdropViewTest.cs` | `{ UiScreen.ProductionPlanner, true },` |
| `Ui/State/Hotbar/HotbarViewModelFactoryTest.cs` | `Assert.IsFalse(Create(UiScreen.ProductionPlanner, false).Visible);` |
| `Ui/Screens/Inventory/InventoryScreenVisibilityTest.cs` | 持ち物パネルに `[TestCase(UIStateEnum.ProductionPlanner, false)]`、装備 HUD に `[TestCase(UIStateEnum.ProductionPlanner, false)]` |
| `Ui/State/Inventory/Equipment/EquipmentWheelGateTest.cs` | `[TestCase(UiScreen.ProductionPlanner)]`（前面の層がゲームでない画面） |
| `Ui/State/Inventory/Grab/GrabOverlayViewModelFactoryTest.cs` | `[TestCase(UiScreen.ProductionPlanner, false)]` |

`TrainRidingHudViewModelTest` は全画面を列挙して traits と比べるので変えない。

- [x] **Step 4: セッションと見え方の判定を書く**

`ProductionPlannerTab.cs`:

```csharp
namespace Client.Ui.State.ProductionPlanner
{
    public enum ProductionPlannerTab
    {
        Graph,
        MergedList,
        Tree,
        RawTable,
    }
}
```

`ProductionPlannerScreenVisibility.cs`:

```csharp
using Client.Ui.State.Routing;

namespace Client.Ui.State.ProductionPlanner
{
    /// <summary>
    /// 生産計画画面を出すかの判定の 1 か所
    /// The single planner screen visibility predicate
    /// </summary>
    public static class ProductionPlannerScreenVisibility
    {
        public static bool IsShown(UiRoutingSnapshot snapshot) => snapshot.Screen == UiScreen.ProductionPlanner;
    }
}
```

`ProductionPlannerSession.cs`（保存しない画面の選択。選択中の計画・タブ・押した工程・電力の表示）:

```csharp
using System;
using Client.Game.InGame.ProductionPlan.Model;
using UniRx;

namespace Client.Ui.State.ProductionPlanner
{
    /// <summary>
    /// セッション中だけ保つ生産計画画面の選択（セーブもサーバーも持たない）
    /// Planner selections kept only for the session (neither the save nor the server holds them)
    /// </summary>
    public sealed class ProductionPlannerSession
    {
        private readonly Subject<Unit> _onChanged = new();
        private bool _hasPlan;
        private Guid _planGuid;
        private bool _hasProcess;
        private MaterialKey _process;

        public ProductionPlannerTab Tab { get; private set; } = ProductionPlannerTab.Graph;
        public bool ShowPower { get; private set; }
        public IObservable<Unit> OnChanged => _onChanged;

        public void SelectPlan(Guid planGuid)
        {
            // 計画を替えたら押していた工程は外す
            // Switching plans clears the selected process
            _hasPlan = true;
            _planGuid = planGuid;
            _hasProcess = false;
            _onChanged.OnNext(Unit.Default);
        }

        public bool TryGetSelectedPlanGuid(out Guid planGuid)
        {
            planGuid = _planGuid;
            return _hasPlan;
        }

        public void SelectTab(ProductionPlannerTab tab)
        {
            Tab = tab;
            _onChanged.OnNext(Unit.Default);
        }

        public void SelectProcess(MaterialKey material)
        {
            _hasProcess = true;
            _process = material;
            _onChanged.OnNext(Unit.Default);
        }

        public void ClearProcessSelection()
        {
            _hasProcess = false;
            _onChanged.OnNext(Unit.Default);
        }

        public bool TryGetSelectedProcess(out MaterialKey material)
        {
            material = _process;
            return _hasProcess;
        }

        public void SetShowPower(bool showPower)
        {
            ShowPower = showPower;
            _onChanged.OnNext(Unit.Default);
        }
    }
}
```

- [x] **Step 5: VM・素材の参照・数の文言を書く**

`MaterialRef.cs`（マスタから消えた Guid を「解決できない素材」として見せるため、引けない場合を型で分ける）:

```csharp
using Client.Game.InGame.ProductionPlan.Model;
using Core.Master;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 表示用の素材の参照（アイテム・液体・マスタで引けない Guid）
    /// Display reference to a material (item, fluid, or a Guid the master cannot resolve)
    /// </summary>
    public abstract class MaterialRef
    {
    }

    public sealed class ItemMaterialRef : MaterialRef
    {
        public ItemId ItemId { get; }
        public ItemMaterialRef(ItemId itemId) { ItemId = itemId; }
    }

    public sealed class FluidMaterialRef : MaterialRef
    {
        public FluidId FluidId { get; }
        public FluidMaterialRef(FluidId fluidId) { FluidId = fluidId; }
    }

    public sealed class UnresolvedMaterialRef : MaterialRef
    {
        public MaterialKey Material { get; }
        public UnresolvedMaterialRef(MaterialKey material) { Material = material; }
    }

    public static class MaterialRefResolver
    {
        public static MaterialRef Resolve(MaterialKey material)
        {
            // マスタから消えた素材は計画に残したまま「解決できない」と出し、開発者向けにも残す
            // A material removed from the master stays in the plan, shown as unresolved and logged for developers
            if (material.Kind == MaterialKind.Item && MasterHolder.ItemMaster.GetItemIdOrNull(material.Guid) is { } itemId) return new ItemMaterialRef(itemId);
            if (material.Kind == MaterialKind.Fluid && MasterHolder.FluidMaster.GetFluidIdOrNull(material.Guid) is { } fluidId) return new FluidMaterialRef(fluidId);
            UnityEngine.Debug.LogWarning($"[ProductionPlanner] material {material} is not in the master; shown as unresolved");
            return new UnresolvedMaterialRef(material);
        }
    }
}
```

`ProductionNumberText.cs`:

```csharp
using System;
using System.Globalization;
using Client.Localization;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 生産計画の数の文言（毎分量・台数）
    /// Planner number texts (per-minute amounts and machine counts)
    /// </summary>
    public static class ProductionNumberText
    {
        public static UiText PerMinute(double perMinute)
        {
            return new UiText(LocalizationKeys.Ui.ProductionPlanner.PerMinute, new[] { new LocalizationTextParam("value", Decimal(perMinute)) });
        }

        public static UiText MachineCount(double exact, int ceiling)
        {
            // 「3台（2.4）」: 切り上げと小数1桁を併記する
            // "3 machines (2.4)": the rounded-up count with one decimal
            var parameters = new[] { new LocalizationTextParam("count", ceiling.ToString(CultureInfo.InvariantCulture)), new LocalizationTextParam("exact", exact.ToString("0.0", CultureInfo.InvariantCulture)) };
            return new UiText(LocalizationKeys.Ui.ProductionPlanner.MachineCount, parameters);
        }

        // 整数は整数で、それ以外は小数2桁まで
        // Integers as integers, otherwise up to two decimals
        public static string Decimal(double value)
        {
            return Math.Abs(value - Math.Round(value)) < 1e-9 ? Math.Round(value).ToString(CultureInfo.InvariantCulture) : value.ToString("0.##", CultureInfo.InvariantCulture);
        }
    }
}
```

`ProductionPlannerViewModel.cs`:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 生産計画画面の VM（計画の一覧・選んだ計画の計算済みの文脈・タブ）
    /// Planner screen VM (plan list, the selected plan's calculated context, tab)
    /// </summary>
    public sealed class ProductionPlannerViewModel
    {
        public static readonly ProductionPlannerViewModel Empty = new(Array.Empty<PlanListEntry>(), NoPlanState.Instance, ProductionPlannerTab.Graph);

        public IReadOnlyList<PlanListEntry> Plans { get; }
        public PlannerPlanState Plan { get; }
        public ProductionPlannerTab Tab { get; }

        public ProductionPlannerViewModel(IReadOnlyList<PlanListEntry> plans, PlannerPlanState plan, ProductionPlannerTab tab)
        {
            Plans = plans;
            Plan = plan;
            Tab = tab;
        }
    }

    public sealed class PlanListEntry
    {
        public Guid PlanGuid { get; }
        public string Name { get; }
        public bool IsSelected { get; }

        public PlanListEntry(Guid planGuid, string name, bool isSelected)
        {
            PlanGuid = planGuid;
            Name = name;
            IsSelected = isSelected;
        }
    }

    public abstract class PlannerPlanState
    {
    }

    public sealed class NoPlanState : PlannerPlanState
    {
        public static readonly NoPlanState Instance = new();
        private NoPlanState() { }
    }

    public sealed class PlanReadyState : PlannerPlanState
    {
        public PlanContext Context { get; }
        public PlanReadyState(PlanContext context) { Context = context; }
    }

    /// <summary>
    /// 選んだ計画1件の計算済みの文脈。各タブと右の列はここから自分の行を組む
    /// Calculated context of the selected plan; each tab and the side column build their rows from it
    /// </summary>
    public sealed class PlanContext
    {
        private readonly bool _hasSelectedProcess;
        private readonly MaterialKey _selectedProcess;

        public ProductionPlanSnapshot Plan { get; }
        public ProductionPlanResult Result { get; }
        public ProductionCatalog Catalog { get; }
        public bool ShowPower { get; }

        public PlanContext(ProductionPlanSnapshot plan, ProductionPlanResult result, ProductionCatalog catalog, bool hasSelectedProcess, MaterialKey selectedProcess, bool showPower)
        {
            Plan = plan;
            Result = result;
            Catalog = catalog;
            _hasSelectedProcess = hasSelectedProcess;
            _selectedProcess = selectedProcess;
            ShowPower = showPower;
        }

        public bool TryGetSelectedProcess(out MaterialKey material)
        {
            material = _selectedProcess;
            return _hasSelectedProcess;
        }
    }
}
```

`ProductionPlannerSelection.cs`（裁定「先頭を選ぶ形に直す」。選んでいる計画の導出をここ 1 か所にし、表示と編集先を一致させる）:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner
{
    /// <summary>
    /// 選んでいる計画の導出の 1 か所。選択が無い・消えた（他者の削除）なら先頭を選んだことにする
    /// The single derivation of the selected plan; with no selection or a vanished one (deleted by someone else) the first plan counts as selected
    /// </summary>
    public static class ProductionPlannerSelection
    {
        public static bool TryResolve(IReadOnlyList<ProductionPlanSnapshot> plans, ProductionPlannerSession session, out ProductionPlanSnapshot plan)
        {
            // 画面の VM も全コマンドもここを通るので、見えている計画と編集される計画は必ず同じ
            // The screen VM and every command go through here, so the plan shown is always the plan edited
            plan = null;
            if (plans.Count == 0) return false;
            if (session.TryGetSelectedPlanGuid(out var guid))
            {
                foreach (var candidate in plans)
                {
                    if (candidate.PlanGuid != guid) continue;
                    plan = candidate;
                    return true;
                }
            }
            plan = plans[0];
            return true;
        }
    }
}
```

`ProductionPlannerSelectionTest.cs`（Step 1 のテストに足す）:

```csharp
using System;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using NUnit.Framework;

namespace Client.Tests.Ui.State.ProductionPlanner
{
    public class ProductionPlannerSelectionTest
    {
        private static readonly ProductionPlanSnapshot First = ProductionPlanEditing.CreateEmpty(Guid.Parse("20000000-0000-4000-8000-000000000001"), "a");
        private static readonly ProductionPlanSnapshot Second = ProductionPlanEditing.CreateEmpty(Guid.Parse("20000000-0000-4000-8000-000000000002"), "b");

        [Test]
        public void 選んだ計画があればそれを返す()
        {
            var session = new ProductionPlannerSession();
            session.SelectPlan(Second.PlanGuid);
            Assert.IsTrue(ProductionPlannerSelection.TryResolve(new[] { First, Second }, session, out var plan));
            Assert.AreSame(Second, plan);
        }

        [Test]
        public void 選んだ計画が消えたら先頭を選んだことにする()
        {
            var session = new ProductionPlannerSession();
            session.SelectPlan(Guid.Parse("20000000-0000-4000-8000-000000000009"));
            Assert.IsTrue(ProductionPlannerSelection.TryResolve(new[] { First, Second }, session, out var plan));
            Assert.AreSame(First, plan);
        }

        [Test]
        public void 計画が無ければ選べない()
        {
            Assert.IsFalse(ProductionPlannerSelection.TryResolve(Array.Empty<ProductionPlanSnapshot>(), new ProductionPlannerSession(), out _));
        }
    }
}
```

`ProductionPlannerViewModelFactory.cs`（選んでいる計画は `ProductionPlannerSelection` で引く。一覧が空なら計画なし）:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 計画一覧・カタログ・セッションから画面の VM を組む純関数
    /// Pure builder of the screen VM from the plan list, catalog and session
    /// </summary>
    public static class ProductionPlannerViewModelFactory
    {
        public static ProductionPlannerViewModel Build(IReadOnlyList<ProductionPlanSnapshot> plans, ProductionCatalog catalog, ProductionPlannerSession session)
        {
            // 選んでいる計画はコマンドと同じ導出で引く（消えていたら先頭。表示と編集先が食い違わない）
            // Pick the selected plan with the same derivation the commands use (first when gone), so view and edit target agree
            var hasSelected = ProductionPlannerSelection.TryResolve(plans, session, out var selected);
            var entries = new List<PlanListEntry>();
            foreach (var plan in plans) entries.Add(new PlanListEntry(plan.PlanGuid, plan.Name, plan == selected));
            if (!hasSelected) return new ProductionPlannerViewModel(entries, NoPlanState.Instance, session.Tab);

            var hasProcess = session.TryGetSelectedProcess(out var process);
            var context = new PlanContext(selected, ProductionPlanCalculator.Calculate(catalog, selected), catalog, hasProcess, process, session.ShowPower);
            return new ProductionPlannerViewModel(entries, new PlanReadyState(context), session.Tab);
        }
    }
}
```

`ProductionPlannerModel.cs`（前例 `ResearchTreeModel`。表示中だけ組み直す）:

```csharp
using System;
using Client.Game.InGame.ProductionPlan;
using Client.Localization;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Routing;
using UniRx;
using VContainer.Unity;

namespace Client.Ui.State.ProductionPlanner
{
    /// <summary>
    /// 計画一覧・カタログ・セッション・言語の変化で画面の VM を組み直す（表示中だけ）
    /// Rebuilds the screen VM on plan, catalog, session and language changes (only while shown)
    /// </summary>
    public sealed class ProductionPlannerModel : IInitializable
    {
        private readonly ClientProductionPlanStore _store;
        private readonly ProductionCatalogSource _catalog;
        private readonly ProductionPlannerSession _session;
        private readonly UiRoutingState _routing;
        private readonly ReactiveProperty<ProductionPlannerViewModel> _current = new(ProductionPlannerViewModel.Empty);
        private bool _shown;

        public IReadOnlyReactiveProperty<ProductionPlannerViewModel> Current => _current;

        public ProductionPlannerModel(ClientProductionPlanStore store, ProductionCatalogSource catalog, ProductionPlannerSession session, UiRoutingState routing)
        {
            _store = store;
            _catalog = catalog;
            _session = session;
            _routing = routing;
        }

        public void Initialize()
        {
            // 開くたびに組み直すので、自動選定の工程は開くたびに最新の解放へ付け替わる（ADR）
            // Rebuilt on every open, so auto-picked processes follow the latest unlocks each time (ADR)
            _store.Plans.Subscribe(_ => RebuildWhileShown());
            _catalog.Current.Subscribe(_ => RebuildWhileShown());
            _session.OnChanged.Subscribe(_ => RebuildWhileShown());
            Localize.OnLanguageChanged.Subscribe(_ => RebuildWhileShown());
            _routing.Current.Select(ProductionPlannerScreenVisibility.IsShown).DistinctUntilChanged().Subscribe(shown =>
            {
                _shown = shown;
                RebuildWhileShown();
            });

            #region Internal

            void RebuildWhileShown()
            {
                // silent-ok: 隠れている間は組まない / 開いた瞬間に上の購読が組み直す
                if (!_shown) return;
                _current.Value = ProductionPlannerViewModelFactory.Build(_store.Plans.Value, _catalog.Current.Value, _session);
            }

            #endregion
        }
    }
}
```

- [x] **Step 6: コマンドを書く**

`ProductionPlanEditing.cs`（計画モデルを新しい値で作り直す純関数。サーバーへ送る前の形をここで作る）:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 計画を編集した新しい値を作る純関数（元の計画は変えない）
    /// Pure functions that return an edited copy of a plan (the original is untouched)
    /// </summary>
    public static class ProductionPlanEditing
    {
        public static ProductionPlanSnapshot CreateEmpty(Guid planGuid, string name)
        {
            return new ProductionPlanSnapshot(planGuid, name, Array.Empty<PlanTarget>(), AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanNodePosition>());
        }

        public static ProductionPlanSnapshot AddTarget(ProductionPlanSnapshot plan, Guid itemGuid, double perMinute)
        {
            // 既にある目標は足さない（毎分量も変えない）
            // An existing target is not added again (its amount stays)
            if (plan.Targets.Any(t => t.ItemGuid == itemGuid)) return plan;
            return With(plan, plan.Targets.Append(new PlanTarget(itemGuid, perMinute)).ToList());
        }

        public static ProductionPlanSnapshot SetTargetPerMinute(ProductionPlanSnapshot plan, Guid itemGuid, double perMinute)
        {
            return With(plan, plan.Targets.Select(t => t.ItemGuid == itemGuid ? new PlanTarget(itemGuid, perMinute) : t).ToList());
        }

        public static ProductionPlanSnapshot RemoveTarget(ProductionPlanSnapshot plan, Guid itemGuid)
        {
            return With(plan, plan.Targets.Where(t => t.ItemGuid != itemGuid).ToList());
        }

        public static ProductionPlanSnapshot SetProcessSetting(ProductionPlanSnapshot plan, PlanProcessSetting setting)
        {
            // 既定に戻した工程は持たない（自動は保存しない）
            // A process returned to default is dropped (auto is never pinned)
            var processes = plan.Processes.Where(p => !p.Material.Equals(setting.Material)).ToList();
            if (!setting.IsDefault) processes.Add(setting);
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, plan.Belt, processes, plan.NodePositions);
        }

        public static ProductionPlanSnapshot SetBelt(ProductionPlanSnapshot plan, PlanBeltChoice belt)
        {
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, belt, plan.Processes, plan.NodePositions);
        }

        public static ProductionPlanSnapshot SetNodePosition(ProductionPlanSnapshot plan, MaterialKey material, Vector2 position)
        {
            var nodes = plan.NodePositions.Where(n => !n.Material.Equals(material)).Append(new PlanNodePosition(material, position)).ToList();
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, plan.Belt, plan.Processes, nodes);
        }

        public static ProductionPlanSnapshot Rename(ProductionPlanSnapshot plan, string name)
        {
            return new ProductionPlanSnapshot(plan.PlanGuid, name, plan.Targets, plan.Belt, plan.Processes, plan.NodePositions);
        }

        private static ProductionPlanSnapshot With(ProductionPlanSnapshot plan, IReadOnlyList<PlanTarget> targets)
        {
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, targets, plan.Belt, plan.Processes, plan.NodePositions);
        }
    }
}
```

`ProductionPlanEditGuard.cs`（裁定「小さな不具合 5 件とも直す」の②。上限と目標の可否を生成側で弾く 1 か所。数は `ProductionPlanValidator` の定数を読み、写さない）:

```csharp
using System;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Catalog;
using Game.ProductionPlan;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 送る前に弾く規則（目標にできるか・名前の長さ・計画の数）。上限はサーバーの ProductionPlanValidator と同じ定数
    /// Rules checked before sending (target eligibility, name length, plan count); limits are the server ProductionPlanValidator constants
    /// </summary>
    public static class ProductionPlanEditGuard
    {
        public static bool TryAcceptTarget(ProductionCatalog catalog, ProductionPlanSnapshot plan, Guid itemGuid, out UiCommandRejectReason reason)
        {
            // 未解放 → 機械で作れない（手作りだけ） → 目標の数、の順で理由を決める。既にある目標は数に入れない（足しても増えない）
            // Decide the reason in order: locked, not machine-made (hand-craft only), then target count; an existing target never grows the count
            reason = UiCommandRejectReason.ProductionPlanTargetLocked;
            if (!catalog.IsItemUnlocked(itemGuid)) return false;
            reason = UiCommandRejectReason.ProductionPlanTargetNotProducible;
            if (!catalog.CanBeTarget(itemGuid)) return false;
            reason = UiCommandRejectReason.ProductionPlanTargetsFull;
            foreach (var target in plan.Targets) if (target.ItemGuid == itemGuid) return true;
            return plan.Targets.Count < ProductionPlanValidator.MaxTargets;
        }

        public static bool TryAcceptName(string name, out UiCommandRejectReason reason)
        {
            reason = UiCommandRejectReason.ProductionPlanNameTooLong;
            return name.Length <= ProductionPlanValidator.MaxNameLength;
        }

        public static bool TryAcceptNewPlan(int planCount, out UiCommandRejectReason reason)
        {
            reason = UiCommandRejectReason.ProductionPlanTooMany;
            return planCount < ProductionPlanValidator.MaxPlans;
        }
    }
}
```

戻り値が true のときの `reason` は読まない（呼び手は false のときだけトーストへ渡す）。

`ProductionPlanEditGuardTest.cs`（Step 1 のテストに足す）:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using Game.ProductionPlan;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    public class ProductionPlanEditGuardTest
    {
        [Test]
        public void 未解放と機械で作れない品目と目標の上限を理由つきで弾く()
        {
            // インゴットは解放済みで作れる、鉱滓は解放済みだが作り方が無い、粉は未解放
            // Ingot is unlocked and makeable, slag is unlocked with no way to make it, dust is locked
            var source = OreChain();
            var catalog = new ProductionCatalog(source.RecipesProducing(Dust).Concat(source.RecipesProducing(Ingot)).ToList(), source.SourcesFor(Ore), source.Belts, source.Modules, 1, new HashSet<Guid> { Ingot.Guid, Slag.Guid, Ore.Guid });
            var plan = ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), "p");
            Assert.IsTrue(ProductionPlanEditGuard.TryAcceptTarget(catalog, plan, Ingot.Guid, out _));
            Assert.IsFalse(ProductionPlanEditGuard.TryAcceptTarget(catalog, plan, Dust.Guid, out var locked));
            Assert.AreEqual(UiCommandRejectReason.ProductionPlanTargetLocked, locked);
            Assert.IsFalse(ProductionPlanEditGuard.TryAcceptTarget(catalog, plan, Slag.Guid, out var notProducible));
            Assert.AreEqual(UiCommandRejectReason.ProductionPlanTargetNotProducible, notProducible);

            for (var i = 0; i < ProductionPlanValidator.MaxTargets; i++) plan = ProductionPlanEditing.AddTarget(plan, Guid.NewGuid(), 1);
            Assert.IsFalse(ProductionPlanEditGuard.TryAcceptTarget(catalog, plan, Ingot.Guid, out var full));
            Assert.AreEqual(UiCommandRejectReason.ProductionPlanTargetsFull, full);
        }

        [Test]
        public void 名前の長さと計画の数はサーバーの上限で弾く()
        {
            Assert.IsTrue(ProductionPlanEditGuard.TryAcceptName(new string('a', ProductionPlanValidator.MaxNameLength), out _));
            Assert.IsFalse(ProductionPlanEditGuard.TryAcceptName(new string('a', ProductionPlanValidator.MaxNameLength + 1), out var name));
            Assert.AreEqual(UiCommandRejectReason.ProductionPlanNameTooLong, name);
            Assert.IsFalse(ProductionPlanEditGuard.TryAcceptNewPlan(ProductionPlanValidator.MaxPlans, out var count));
            Assert.AreEqual(UiCommandRejectReason.ProductionPlanTooMany, count);
        }
    }
}
```

`ProductionPlanEditReporter.cs`（送った結果をトーストへ。失敗の理由はログにも出す）:

```csharp
using Client.Game.InGame.ProductionPlan;
using Client.Ui.State.Commands;
using Client.Ui.State.Toast;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 計画の編集結果を UiCommandResult にしてトーストへ出す
    /// Turns plan edit outcomes into UiCommandResult and reports them as toasts
    /// </summary>
    public static class ProductionPlanEditReporter
    {
        public static bool Report(IUiCommandResultToaster toaster, string commandName, ProductionPlanEditOutcome outcome)
        {
            if (outcome == ProductionPlanEditOutcome.Success)
            {
                toaster.Report(commandName, UiCommandAccepted.Instance);
                return true;
            }
            var reason = outcome switch
            {
                ProductionPlanEditOutcome.NotFound => UiCommandRejectReason.ProductionPlanNotFound,
                ProductionPlanEditOutcome.TooManyPlans => UiCommandRejectReason.ProductionPlanTooMany,
                ProductionPlanEditOutcome.RequestFailed => UiCommandRejectReason.ProductionPlanRequestFailed,
                _ => UiCommandRejectReason.ProductionPlanInvalid,
            };
            Debug.LogWarning($"[{commandName}] rejected: {outcome}");
            toaster.Report(commandName, UiCommandRejected.Of(reason));
            return false;
        }
    }
}
```

拒否理由 8 つを `UiCommandRejectReason.cs` の末尾へ足し、`UiCommandRejectReasonTable.cs` に行を足す（どれも良性でない＝トーストに出す）:

```csharp
                { UiCommandRejectReason.ProductionPlanInvalid, new UiCommandRejectReasonRow(false, "production_plan_invalid", LocalizationKeys.Ui.CommandRejected.ProductionPlanInvalid) },
                { UiCommandRejectReason.ProductionPlanNotFound, new UiCommandRejectReasonRow(false, "production_plan_not_found", LocalizationKeys.Ui.CommandRejected.ProductionPlanNotFound) },
                { UiCommandRejectReason.ProductionPlanTooMany, new UiCommandRejectReasonRow(false, "production_plan_too_many", LocalizationKeys.Ui.CommandRejected.ProductionPlanTooMany) },
                { UiCommandRejectReason.ProductionPlanRequestFailed, new UiCommandRejectReasonRow(false, "production_plan_request_failed", LocalizationKeys.Ui.CommandRejected.ProductionPlanRequestFailed) },
                { UiCommandRejectReason.ProductionPlanTargetLocked, new UiCommandRejectReasonRow(false, "production_plan_target_locked", LocalizationKeys.Ui.CommandRejected.ProductionPlanTargetLocked) },
                { UiCommandRejectReason.ProductionPlanTargetNotProducible, new UiCommandRejectReasonRow(false, "production_plan_target_not_producible", LocalizationKeys.Ui.CommandRejected.ProductionPlanTargetNotProducible) },
                { UiCommandRejectReason.ProductionPlanTargetsFull, new UiCommandRejectReasonRow(false, "production_plan_targets_full", LocalizationKeys.Ui.CommandRejected.ProductionPlanTargetsFull) },
                { UiCommandRejectReason.ProductionPlanNameTooLong, new UiCommandRejectReasonRow(false, "production_plan_name_too_long", LocalizationKeys.Ui.CommandRejected.ProductionPlanNameTooLong) },
```

`UiCommandRejectReasonTable.cs` は今 101 行（足して 109 行）。200 行を超えない。

`IProductionPlannerCommands.cs`（画面の全操作。Task 6〜8 の操作もここで先に宣言し、実装は同じクラスへ足す）:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 生産計画画面の操作
    /// Production planner screen operations
    /// </summary>
    public interface IProductionPlannerCommands
    {
        // 計画の選択・新規・名前変更・削除
        // Plan selection, creation, rename and deletion
        void SelectPlan(Guid planGuid);
        void CreatePlan();
        void RenameSelectedPlan();
        void DeleteSelectedPlan();

        // 表示の切り替え（保存しない）
        // View switches (not saved)
        void SelectTab(ProductionPlannerTab tab);
        void SetShowPower(bool showPower);
        void SelectProcess(MaterialKey material);
        void ClearProcessSelection();

        // 目標
        // Targets
        void SetTargetPerMinute(Guid itemGuid, double perMinute);
        void RemoveTarget(Guid itemGuid);
        void AddTarget(Guid itemGuid);

        // 工程・ベルト・箱の位置。機械を替える操作は、その機械の枠に収めたモジュールの列（FitModules の結果）を受ける
        // Process, belt and box positions; machine switches take the module list fitted to that machine (FitModules)
        void ChooseCandidate(MaterialKey material, ResolvedProcess candidate, IReadOnlyList<Guid> fittedModules);
        void ChooseAuto(MaterialKey material, IReadOnlyList<Guid> fittedModules);
        void SetEndpoint(MaterialKey material, ProcessEndpoint endpoint);
        void SetModules(MaterialKey material, Guid[] moduleItemGuids);
        void SetBelt(PlanBeltChoice belt);
        void MoveNode(MaterialKey material, Vector2 treePosition);
    }
}
```

`ProductionPlannerPlanListCommands.cs`（新規・名前変更・削除。入力と確認はモーダル。前例 `BlueprintNameInputModalBridge`）:

```csharp
using System;
using System.Threading;
using Client.Game.InGame.ProductionPlan;
using Client.Localization;
using Client.Ui.State.Commands;
using Client.Ui.State.Modal;
using Client.Ui.State.Modal.Logic;
using Client.Ui.State.Toast;
using Cysharp.Threading.Tasks;
using Mooresmaster.Localization.Generated;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 計画の新規・名前変更・削除（名前の入力と削除の確認はモーダル）
    /// Plan create, rename and delete (name input and delete confirmation use modals)
    /// </summary>
    public sealed class ProductionPlannerPlanListCommands
    {
        public const string CreateCommandName = "productionPlanner.createPlan";
        public const string RenameCommandName = "productionPlanner.renamePlan";
        public const string DeleteCommandName = "productionPlanner.deletePlan";

        private readonly ClientProductionPlanStore _store;
        private readonly ProductionPlannerSession _session;
        private readonly IProductionPlanEditSender _sender;
        private readonly ModalRequestService _modal;
        private readonly IUiCommandResultToaster _toaster;

        public ProductionPlannerPlanListCommands(ClientProductionPlanStore store, ProductionPlannerSession session, IProductionPlanEditSender sender, ModalRequestService modal, IUiCommandResultToaster toaster)
        {
            _store = store;
            _session = session;
            _sender = sender;
            _modal = modal;
            _toaster = toaster;
        }

        public async UniTaskVoid Create()
        {
            // 計画の数の上限は名前を聞く前に弾く。名前を聞いて空の計画を作り、作った計画を選ぶ
            // Refuse the plan-count limit before asking; then ask for a name, create an empty plan and select it
            if (!ProductionPlanEditGuard.TryAcceptNewPlan(_store.Plans.Value.Count, out var countReason))
            {
                Reject(CreateCommandName, countReason);
                return;
            }
            if (!TryReadName(CreateCommandName, await AskName(Localize.Get(LocalizationKeys.Ui.ProductionPlanner.NewPlanTitle), string.Empty), out var name)) return;
            var plan = ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), name);
            if (ProductionPlanEditReporter.Report(_toaster, CreateCommandName, await _sender.Upsert(plan, CancellationToken.None))) _session.SelectPlan(plan.PlanGuid);
        }

        public async UniTaskVoid Rename()
        {
            if (!TrySelected(out var plan)) return;
            if (!TryReadName(RenameCommandName, await AskName(Localize.Get(LocalizationKeys.Ui.ProductionPlanner.RenamePlanTitle), plan.Name), out var name)) return;
            ProductionPlanEditReporter.Report(_toaster, RenameCommandName, await _sender.Upsert(ProductionPlanEditing.Rename(plan, name), CancellationToken.None));
        }

        public async UniTaskVoid Delete()
        {
            if (!TrySelected(out var plan)) return;
            using var request = _modal.RequestModal(Localize.Get(LocalizationKeys.Ui.ProductionPlanner.DeletePlanTitle), plan.Name, Localize.Get(LocalizationKeys.Ui.ProductionPlanner.DeletePlanConfirm), ModalVariant.Confirm, CancellationToken.None);
            var (result, _) = await request.Response;
            // silent-ok: 確認で取り消した / 利用者自身の操作なので知らせる相手はいない
            if (result != ModalResult.Confirm) return;
            ProductionPlanEditReporter.Report(_toaster, DeleteCommandName, await _sender.Delete(plan.PlanGuid, CancellationToken.None));
        }

        private async UniTask<(ModalResult result, string text)> AskName(string title, string current)
        {
            using var request = _modal.RequestInputModal(title, current, Localize.Get(LocalizationKeys.Ui.ProductionPlanner.NameConfirm), CancellationToken.None);
            return await request.Response;
        }

        private bool TryReadName(string commandName, (ModalResult result, string text) response, out string name)
        {
            // 空白だけの名前はモーダルの確定ボタンが押せない形と同じ規則で弾く（取り消しと同じで知らせない）
            // Whitespace-only names are refused by the same rule the modal's confirm button uses (like a cancel, nothing to report)
            name = response.text?.Trim();
            // silent-ok: 取り消し・空の名前は利用者自身の操作 / モーダルが閉じたのが見えている
            if (response.result != ModalResult.Confirm || !ModalLogic.HasConfirmableText(response.text)) return false;

            // 長すぎる名前はサーバーへ送る前に理由つきで弾く（サーバーの検証と同じ上限）
            // Refuse over-long names with a reason before sending (the same limit as the server validation)
            if (ProductionPlanEditGuard.TryAcceptName(name, out var reason)) return true;
            Reject(commandName, reason);
            return false;
        }

        private void Reject(string commandName, UiCommandRejectReason reason)
        {
            UnityEngine.Debug.LogWarning($"[{commandName}] refused before sending: {reason}");
            _toaster.Report(commandName, UiCommandRejected.Of(reason));
        }

        private bool TrySelected(out Game.InGame.ProductionPlan.Model.ProductionPlanSnapshot plan)
        {
            // 選んでいる計画は表示と同じ導出（ProductionPlannerSelection）で引く
            // Resolve the selected plan with the same derivation as the view (ProductionPlannerSelection)
            if (ProductionPlannerSelection.TryResolve(_store.Plans.Value, _session, out plan)) return true;
            // 計画が無い状態ではボタンが出ないので、ここへ来るのは描画とのずれ
            // Buttons are hidden without a plan, so reaching here means drift from the rendering
            UnityEngine.Debug.LogWarning("[productionPlanner] no plan for the plan-list command; ignored");
            return false;
        }
    }
}
```

`RequestInputModal(title, message, buttonText, ct)` は入力欄の初期値を受けないので、名前の変更では message に今の名前を見せ、入力は空から始める。`ModalRequestHandle` は `IDisposable` なので `using var` で持つ。名前の長さ・計画の数の上限は `ProductionPlanEditGuard` が `ProductionPlanValidator` の定数で送る前に弾き、理由つきのトースト（「名前が長すぎます（40 字まで）」「計画が多すぎます」）を出す（サーバーの検証は最後の砦として残る）。`ProductionPlannerPlanListCommands.cs` は 125 行前後。

`ProductionPlannerCommands.cs`（`IProductionPlannerCommands` の実装。計画を変える操作は「今の計画→編集した計画→送る」の 1 本道）:

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.Toast;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 生産計画画面の操作。計画の変更は送ってサーバーのエコーで反映する（楽観更新しない）
    /// Planner screen operations; plan changes are sent and reflected by the server echo (no optimistic update)
    /// </summary>
    public sealed class ProductionPlannerCommands : IProductionPlannerCommands
    {
        public const string EditCommandName = "productionPlanner.edit";

        private readonly ClientProductionPlanStore _store;
        private readonly ProductionPlannerSession _session;
        private readonly IProductionPlanEditSender _sender;
        private readonly ProductionPlannerPlanListCommands _planList;
        private readonly IProductionCatalogLookup _catalog;
        private readonly IUiCommandResultToaster _toaster;

        public ProductionPlannerCommands(ClientProductionPlanStore store, ProductionPlannerSession session, IProductionPlanEditSender sender, ProductionPlannerPlanListCommands planList, IProductionCatalogLookup catalog, IUiCommandResultToaster toaster)
        {
            _store = store;
            _session = session;
            _sender = sender;
            _planList = planList;
            _catalog = catalog;
            _toaster = toaster;
        }

        public void SelectPlan(Guid planGuid) => _session.SelectPlan(planGuid);
        public void CreatePlan() => _planList.Create().Forget();
        public void RenameSelectedPlan() => _planList.Rename().Forget();
        public void DeleteSelectedPlan() => _planList.Delete().Forget();
        public void SelectTab(ProductionPlannerTab tab) => _session.SelectTab(tab);
        public void SetShowPower(bool showPower) => _session.SetShowPower(showPower);
        public void SelectProcess(MaterialKey material) => _session.SelectProcess(material);
        public void ClearProcessSelection() => _session.ClearProcessSelection();

        public void SetTargetPerMinute(Guid itemGuid, double perMinute)
        {
            // 0 以下・非数は送らない（入力途中の値）。理由はログへ
            // Do not send non-positive or NaN values (mid-typing); the reason is logged
            if (double.IsNaN(perMinute) || perMinute <= 0d)
            {
                Debug.LogWarning($"[{EditCommandName}] perMinute {perMinute} for {itemGuid} is not positive; not sent");
                return;
            }
            if (TryGetSelected(out var plan)) Send(ProductionPlanEditing.SetTargetPerMinute(plan, itemGuid, perMinute)).Forget();
        }

        public void RemoveTarget(Guid itemGuid)
        {
            if (TryGetSelected(out var plan)) Send(ProductionPlanEditing.RemoveTarget(plan, itemGuid)).Forget();
        }

        // 画面の中の品目一覧から目標を足す（裁定「画面の中で品目を選ぶ」）。目標にできない品目・上限は理由つきで弾く
        // Add a target from the in-screen item list (ruling "pick items inside the screen"); ineligible items and the limit are refused with a reason
        public void AddTarget(Guid itemGuid)
        {
            if (!TryGetSelected(out var plan)) return;
            if (!ProductionPlanEditGuard.TryAcceptTarget(_catalog.GetCurrent(), plan, itemGuid, out var reason))
            {
                Debug.LogWarning($"[{EditCommandName}] target {itemGuid} refused before sending: {reason}");
                _toaster.Report(EditCommandName, UiCommandRejected.Of(reason));
                return;
            }
            Send(ProductionPlanEditing.AddTarget(plan, itemGuid, ProductionPlannerEntryCommands.DefaultPerMinute)).Forget();
        }

        public void ChooseCandidate(MaterialKey material, ResolvedProcess candidate, IReadOnlyList<Guid> fittedModules)
        {
            // 候補を選ぶと手動で固定し、終点は作る側へ戻す
            // Picking a candidate pins it manually and switches the endpoint back to producing
            PlanMachineChoice machine = candidate switch
            {
                RecipeProcess recipe => new ManualRecipeChoice(recipe.Recipe.RecipeGuid),
                SourceProcess source => new ManualSourceChoice(source.Source.Machine.BlockGuid),
                _ => AutoMachineChoice.Instance,
            };
            // モジュールは替えた先の機械の枠に収めた列（枠の少ない機械へ替えたら切り詰める。裁定「5件とも直す」の③）
            // Modules are the list fitted to the new machine (trimmed when switching to fewer slots; ruling item 3)
            if (TryGetSelected(out var plan)) Send(ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, machine, fittedModules, ProcessEndpoint.Produce))).Forget();
        }

        public void ChooseAuto(MaterialKey material, IReadOnlyList<Guid> fittedModules)
        {
            if (TryGetSelected(out var plan)) Send(ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, AutoMachineChoice.Instance, fittedModules, ProcessEndpoint.Produce))).Forget();
        }

        public void SetEndpoint(MaterialKey material, ProcessEndpoint endpoint)
        {
            if (!TryGetSelected(out var plan)) return;
            var current = plan.GetProcessSetting(material);
            Send(ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, current.Machine, current.ModuleItemGuids, endpoint))).Forget();
        }

        public void SetModules(MaterialKey material, Guid[] moduleItemGuids)
        {
            if (!TryGetSelected(out var plan)) return;
            var current = plan.GetProcessSetting(material);
            Send(ProductionPlanEditing.SetProcessSetting(plan, new PlanProcessSetting(material, current.Machine, moduleItemGuids, current.Endpoint))).Forget();
        }

        public void SetBelt(PlanBeltChoice belt)
        {
            if (TryGetSelected(out var plan)) Send(ProductionPlanEditing.SetBelt(plan, belt)).Forget();
        }

        public void MoveNode(MaterialKey material, Vector2 treePosition)
        {
            if (TryGetSelected(out var plan)) Send(ProductionPlanEditing.SetNodePosition(plan, material, treePosition)).Forget();
        }

        private bool TryGetSelected(out ProductionPlanSnapshot plan)
        {
            // 表示と同じ導出で引く（選択が消えていたら先頭。見えている計画を編集する）
            // Same derivation as the view (first plan when the selection is gone), so the visible plan is the one edited
            if (ProductionPlannerSelection.TryResolve(_store.Plans.Value, _session, out plan)) return true;
            // 計画が無いと編集の部品は出ないので、ここへ来るのは描画とのずれ
            // Editing parts are hidden without a plan, so reaching here means drift from the rendering
            Debug.LogWarning($"[{EditCommandName}] no plan to edit; edit ignored");
            return false;
        }

        private async UniTaskVoid Send(ProductionPlanSnapshot edited)
        {
            // 成功のトーストは出さない（反映はエコーで見える）。失敗だけ出す
            // No toast on success (the echo shows the change); only failures toast
            var outcome = await _sender.Upsert(edited, CancellationToken.None);
            if (outcome != ProductionPlanEditOutcome.Success) ProductionPlanEditReporter.Report(_toaster, EditCommandName, outcome);
        }
    }
}
```

編集は各メソッドが「選択中の計画を取る→`ProductionPlanEditing` で編集した計画を作る→`Send`」を直に書く（編集関数を委譲で渡さない。判断記録 D11）。`ProductionPlannerCommands.cs` は 160 行前後。`IUiStateTransitionRequester` は「＋目標を追加」がインベントリへ戻る形をやめたので受けない。

`SelectPlan` は選んだ計画を出すため、`ProductionPlannerModel` が `session.OnChanged` で組み直す。`SetShowPower`・`SelectTab` も同じ。

`IProductionPlannerEntryCommands.cs`:

```csharp
using Core.Master;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// レシピビューアから生産計画へ入る操作
    /// Entry from the recipe viewer into the production planner
    /// </summary>
    public interface IProductionPlannerEntryCommands
    {
        void AddTargetAndOpen(ItemId itemId);
    }
}
```

`ProductionPlannerEntryCommands.cs`:

```csharp
using System;
using System.Threading;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.UI.UIState;
using Client.Localization;
using Client.Ui.State.Commands;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.Routing;
using Client.Ui.State.Toast;
using Core.Master;
using Cysharp.Threading.Tasks;
using Mooresmaster.Localization.Generated;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 選んだ計画（無ければ新しい計画）の目標にアイテムを毎分10で足し、生産計画画面を開く
    /// Adds the item at 10/min to the selected plan (or a new one) and opens the planner
    /// </summary>
    public sealed class ProductionPlannerEntryCommands : IProductionPlannerEntryCommands
    {
        public const string CommandName = "productionPlanner.addTarget";
        public const double DefaultPerMinute = 10d;

        private readonly ClientProductionPlanStore _store;
        private readonly ProductionPlannerSession _session;
        private readonly IProductionPlanEditSender _sender;
        private readonly IProductionCatalogLookup _catalog;
        private readonly IUiStateTransitionRequester _requester;
        private readonly IUiCommandResultToaster _toaster;

        public ProductionPlannerEntryCommands(ClientProductionPlanStore store, ProductionPlannerSession session, IProductionPlanEditSender sender, IProductionCatalogLookup catalog, IUiStateTransitionRequester requester, IUiCommandResultToaster toaster)
        {
            _store = store;
            _session = session;
            _sender = sender;
            _catalog = catalog;
            _requester = requester;
            _toaster = toaster;
        }

        public void AddTargetAndOpen(ItemId itemId)
        {
            Run().Forget();

            #region Internal

            async UniTaskVoid Run()
            {
                // 選択中の計画へ足す。無ければ「計画 N」を作る。未解放・機械で作れない・目標の上限は画面内の一覧と同じ規則で弾く
                // Add to the selected plan, or create "Plan N"; locked, not machine-made and the target limit use the same rule as the in-screen list
                var plan = SelectedOrNew();
                var itemGuid = MasterHolder.ItemMaster.GetItemGuid(itemId);
                if (!ProductionPlanEditGuard.TryAcceptTarget(_catalog.GetCurrent(), plan, itemGuid, out var reason))
                {
                    Debug.LogWarning($"[{CommandName}] item {itemId} refused: {reason}; not added");
                    _toaster.Report(CommandName, UiCommandRejected.Of(reason));
                    return;
                }
                var edited = ProductionPlanEditing.AddTarget(plan, itemGuid, DefaultPerMinute);
                var outcome = await _sender.Upsert(edited, CancellationToken.None);
                if (outcome != ProductionPlanEditOutcome.Success)
                {
                    ProductionPlanEditReporter.Report(_toaster, CommandName, outcome);
                    return;
                }
                _session.SelectPlan(edited.PlanGuid);
                _requester.RequestTransition(UIStateEnum.ProductionPlanner);
            }

            Game.InGame.ProductionPlan.Model.ProductionPlanSnapshot SelectedOrNew()
            {
                // 選んでいる計画は画面と同じ導出（消えていたら先頭）。1 件も無いときだけ新しく作る
                // The selected plan uses the screen's derivation (first when gone); only with no plans is a new one made
                if (ProductionPlannerSelection.TryResolve(_store.Plans.Value, _session, out var selected)) return selected;
                var name = Localize.GetFormatted(LocalizationKeys.Ui.ProductionPlanner.DefaultPlanName, new[] { new LocalizationTextParam("number", "1") });
                return ProductionPlanEditing.CreateEmpty(Guid.NewGuid(), name);
            }

            #endregion
        }
    }
}
```

`ProductionPlannerEntryCommandsTest` の `LogAssert.Expect(... "productionPlanner")` はこの `[productionPlanner.addTarget]` の警告に当たる。

- [x] **Step 7: 画面を描く**

`ProductionMaterialPresenter.cs`（素材と機械の画像・名前の引き当てを 1 か所に。解決できない素材は Guid の頭 8 文字と「解決できない素材」）:

```csharp
using System;
using Client.Localization;
using Client.Ui.Content;
using Client.Ui.Foundation.Icons;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Core.Master;
using Mooresmaster.Localization.Generated;

namespace Client.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 生産計画の素材と機械の画像・名前を表示素材へ引く
    /// Resolves planner materials and machines into icons and names
    /// </summary>
    public sealed class ProductionMaterialPresenter
    {
        private readonly GameContentPresentation _content;

        public ProductionMaterialPresenter(GameContentPresentation content)
        {
            _content = content;
        }

        public bool TryIcon(MaterialRef material, out UiIcon icon)
        {
            icon = material switch
            {
                ItemMaterialRef item => _content.Item(item.ItemId),
                FluidMaterialRef fluid => _content.Fluid(fluid.FluidId),
                _ => null,
            };
            return icon != null;
        }

        public UiText Name(MaterialRef material)
        {
            return material switch
            {
                ItemMaterialRef item => _content.ItemName(item.ItemId),
                FluidMaterialRef fluid => UiText.FromContent(ContentLocalizationKeys.FluidName(MasterHolder.FluidMaster.GetFluidGuid(fluid.FluidId))),
                UnresolvedMaterialRef unresolved => new UiText(LocalizationKeys.Ui.ProductionPlanner.UnresolvedMaterial, new[] { new LocalizationTextParam("id", unresolved.Material.Guid.ToString().Substring(0, 8)) }),
                _ => UiText.Empty,
            };
        }

        public UiIcon MachineIcon(ProductionMachine machine) => _content.Block(machine.BlockId);

        public UiText MachineName(ProductionMachine machine) => BlockName(machine.BlockGuid);

        public UiText BlockName(Guid blockGuid) => UiText.FromContent(ContentLocalizationKeys.BlockName(blockGuid));

        public UiIcon ItemIcon(ItemId itemId) => _content.Item(itemId);
    }
}
```

`ContentLocalizationKeys` は生成コード（`Mooresmaster.Localization.Generated`）、`UiIcon` は `Client.Ui.Foundation.Icons`。

`ProductionPlannerTopBar.cs`（題・計画の選択と新規/名前変更/削除・タブ・閉じる案内）:

```csharp
using System.Collections.Generic;
using Client.Ui.Components.Controls;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UniRx;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 上の帯（計画の選択と操作・タブ・閉じる案内）
    /// Top bar (plan selection and actions, tabs, close hint)
    /// </summary>
    public sealed class ProductionPlannerTopBar : VisualElement
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly IUiOsCursor _osCursor;
        private readonly VisualElement _planHost;
        private readonly ModeSwitch<ProductionPlannerTab> _tabs;
        private readonly VisualElement _planActions;
        private readonly CompositeDisposable _planSubscriptions = new();

        public ProductionPlannerTopBar(IProductionPlannerCommands commands, IUiOsCursor osCursor)
        {
            _commands = commands;
            _osCursor = osCursor;
            AddToClassList("production-planner__top-bar");

            // 計画の切り替え（計画ごとのボタン）と新規・名前変更・削除
            // Plan switch (one button per plan) plus create, rename and delete
            _planHost = new VisualElement { name = "production-planner-plans" };
            _planHost.AddToClassList("production-planner__plans");
            Add(_planHost);
            _planActions = new VisualElement();
            _planActions.AddToClassList("production-planner__plan-actions");
            var rename = ActionButton("production-planner-plan-rename", LocalizationKeys.Ui.ProductionPlanner.Rename);
            rename.OnClicked.Subscribe(_ => commands.RenameSelectedPlan());
            var delete = ActionButton("production-planner-plan-delete", LocalizationKeys.Ui.ProductionPlanner.Delete);
            delete.OnClicked.Subscribe(_ => commands.DeleteSelectedPlan());
            var create = ActionButton("production-planner-plan-new", LocalizationKeys.Ui.ProductionPlanner.NewPlan);
            create.OnClicked.Subscribe(_ => commands.CreatePlan());
            _planActions.Add(rename);
            _planActions.Add(delete);
            Add(create);
            Add(_planActions);

            // タブ
            // Tabs
            _tabs = new ModeSwitch<ProductionPlannerTab>("production-planner-tabs", ModeSwitchOrientation.Horizontal, ModeSwitchRole.Tablist, new[]
            {
                new ModeSwitchOption<ProductionPlannerTab>("production-planner-tab-graph", ProductionPlannerTab.Graph, new UiText(LocalizationKeys.Ui.ProductionPlanner.TabGraph)),
                new ModeSwitchOption<ProductionPlannerTab>("production-planner-tab-merged", ProductionPlannerTab.MergedList, new UiText(LocalizationKeys.Ui.ProductionPlanner.TabMergedList)),
                new ModeSwitchOption<ProductionPlannerTab>("production-planner-tab-tree", ProductionPlannerTab.Tree, new UiText(LocalizationKeys.Ui.ProductionPlanner.TabTree)),
                new ModeSwitchOption<ProductionPlannerTab>("production-planner-tab-raw", ProductionPlannerTab.RawTable, new UiText(LocalizationKeys.Ui.ProductionPlanner.TabRawTable)),
            }, osCursor);
            _tabs.AddToClassList("production-planner__tabs");
            _tabs.OnOptionSelected.Subscribe(commands.SelectTab);
            Add(_tabs);

            var closeHint = new LocalizedLabel(new UiText(LocalizationKeys.Ui.ProductionPlanner.CloseHint));
            closeHint.AddToClassList(UiTypographyClass.TextSm);
            closeHint.AddToClassList(UiTypographyClass.TextDimmed);
            closeHint.AddToClassList("production-planner__close-hint");
            Add(closeHint);
        }

        public void Render(ProductionPlannerViewModel vm)
        {
            // 計画のボタンは一覧が変わるたびに作り直す（計画は数件）
            // Plan buttons are rebuilt whenever the list changes (a handful of plans)
            _planSubscriptions.Clear();
            _planHost.Clear();
            foreach (var plan in vm.Plans)
            {
                var button = new FormButton($"production-planner-plan-{plan.PlanGuid}", UiText.FromVerbatim(plan.Name), plan.IsSelected ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
                var planGuid = plan.PlanGuid;
                _planSubscriptions.Add(button.OnClicked.Subscribe(_ => _commands.SelectPlan(planGuid)));
                _planHost.Add(button);
            }
            UiDisplay.SetShown(_planActions, vm.Plan is PlanReadyState);
            _tabs.SetSelected(vm.Tab);
        }

        private PanelActionButton ActionButton(string testid, LocalizationKey label)
        {
            return new PanelActionButton(testid, new UiText(label), _osCursor);
        }
    }
}
```

`ProductionPlannerView.cs`（舞台いっぱいのパネル。上の帯・左のタブの中身 4 つ・右の列・グラフ下の帯の容器を持つ。中身は Task 6〜8 の View が入れる）:

```csharp
using System.Collections.Generic;
using Client.Ui.Components.Panels;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 生産計画画面（舞台いっぱい。上の帯・左のタブの中身・右の列）
    /// Production planner screen (full stage: top bar, tab content on the left, side column on the right)
    /// </summary>
    public sealed class ProductionPlannerView : VisualElement
    {
        private readonly ProductionPlannerTopBar _topBar;
        private readonly Dictionary<ProductionPlannerTab, VisualElement> _tabContents = new();
        private readonly LocalizedLabel _noPlan;
        private readonly VisualElement _body;
        private readonly List<IProductionPlannerSection> _sections = new();

        public VisualElement SideColumn { get; }
        public VisualElement GraphFooter { get; }

        public ProductionPlannerView(IProductionPlannerCommands commands, ProductionMaterialPresenter materials, IUiOsCursor osCursor)
        {
            name = "production-planner";
            AddToClassList("production-planner");
            pickingMode = PickingMode.Ignore;

            var panel = new GamePanel("production-planner-panel", GamePanelFrame.Default);
            panel.AddToClassList("production-planner__panel");
            panel.SetTitle(new UiText(LocalizationKeys.Ui.ProductionPlanner.Title));
            _topBar = new ProductionPlannerTopBar(commands, osCursor);
            panel.Add(_topBar);

            // 計画が無いときの案内
            // Guidance when there is no plan
            _noPlan = new LocalizedLabel(new UiText(LocalizationKeys.Ui.ProductionPlanner.NoPlan)) { name = "production-planner-no-plan" };
            _noPlan.AddToClassList(UiTypographyClass.TextDimmed);
            _noPlan.AddToClassList("production-planner__no-plan");
            panel.Add(_noPlan);

            // 左の大部分にタブの中身、右に列
            // Tab content takes most of the left; the column sits on the right
            _body = new VisualElement();
            _body.AddToClassList("production-planner__body");
            var main = new VisualElement();
            main.AddToClassList("production-planner__main");
            foreach (ProductionPlannerTab tab in System.Enum.GetValues(typeof(ProductionPlannerTab)))
            {
                var content = new VisualElement { name = $"production-planner-content-{tab}" };
                content.AddToClassList("production-planner__tab-content");
                _tabContents[tab] = content;
                main.Add(content);
            }
            GraphFooter = new VisualElement { name = "production-planner-graph-footer" };
            GraphFooter.AddToClassList("production-planner__graph-footer");
            _tabContents[ProductionPlannerTab.Graph].Add(GraphFooter);
            SideColumn = new VisualElement { name = "production-planner-side" };
            SideColumn.AddToClassList("production-planner__side");
            _body.Add(main);
            _body.Add(SideColumn);
            panel.Add(_body);
            Add(panel);
        }

        public VisualElement TabContent(ProductionPlannerTab tab) => _tabContents[tab];

        // タブの中身と右の列の部品は Task 6〜8 がここへ登録し、計画があるときだけ描かれる
        // Tab and side-column parts from Tasks 6-8 register here and are drawn only when a plan exists
        public void AddSection(IProductionPlannerSection section)
        {
            _sections.Add(section);
        }

        public void Render(ProductionPlannerViewModel vm)
        {
            _topBar.Render(vm);
            var ready = vm.Plan as PlanReadyState;
            UiDisplay.SetShown(_noPlan, ready == null);
            UiDisplay.SetShown(_body, ready != null);
            foreach (var (tab, content) in _tabContents) UiDisplay.SetShown(content, tab == vm.Tab);
            // silent-ok: 計画が無ければ中身は描かない / _noPlan の案内が見えている
            if (ready == null) return;
            foreach (var section in _sections) section.Render(ready.Context, vm.Tab);
        }

        public void SetShown(bool shown)
        {
            UiDisplay.SetShown(this, shown);
        }
    }

    /// <summary>
    /// 画面の一区画（タブの中身・右の列の部品）。選んだ計画の文脈で描く
    /// One screen section (tab content or side-column part); draws from the selected plan's context
    /// </summary>
    public interface IProductionPlannerSection
    {
        void Render(PlanContext context, ProductionPlannerTab tab);
    }
}
```

`ProductionPlannerPresenter.cs`（前例 `ResearchTreePresenter`。区画の組み立ては Task 6〜8 でここへ 1 行ずつ足す）:

```csharp
using Client.Ui.Content;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Foundation.Root;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.Routing;
using UniRx;
using VContainer.Unity;

namespace Client.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// 生産計画画面の登録・表示・描画
    /// Mounts, shows and draws the production planner
    /// </summary>
    public sealed class ProductionPlannerPresenter : IInitializable
    {
        private readonly GameUiRoot _gameUiRoot;
        private readonly ProductionPlannerModel _model;
        private readonly UiRoutingState _routing;
        private readonly IProductionPlannerCommands _commands;
        private readonly GameContentPresentation _content;
        private readonly IUiOsCursor _osCursor;
        private readonly SerialDisposable _modelSubscription = new();

        public ProductionPlannerPresenter(GameUiRoot gameUiRoot, ProductionPlannerModel model, UiRoutingState routing, IProductionPlannerCommands commands, GameContentPresentation content, IUiOsCursor osCursor)
        {
            _gameUiRoot = gameUiRoot;
            _model = model;
            _routing = routing;
            _commands = commands;
            _content = content;
            _osCursor = osCursor;
        }

        public void Initialize()
        {
            // 研究と同じ舞台の重ね層に載せ、表示中だけモデルを購読する
            // Mount on the same stage overlay layer as research and follow the model only while shown
            var materials = new ProductionMaterialPresenter(_content);
            var view = new ProductionPlannerView(_commands, materials, _osCursor);
            view.Render(_model.Current.Value);
            _gameUiRoot.GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(view);
            _routing.Current.Select(ProductionPlannerScreenVisibility.IsShown).DistinctUntilChanged().Subscribe(SetShown);

            #region Internal

            void SetShown(bool shown)
            {
                view.SetShown(shown);
                _modelSubscription.Disposable = shown ? _model.Current.Subscribe(view.Render) : Disposable.Empty;
            }

            #endregion
        }
    }
}
```

`ProductionPlanner.uss`（色はトークンだけ。舞台の端から端まで）:

```css
/* 生産計画画面: 舞台いっぱい（研究と違い持ち物を出さない。visual-vocabulary §1 の例外・ADR 0108） */
/* Production planner: covers the whole stage (unlike research, no inventory; visual-vocabulary §1 exception, ADR 0108) */
.production-planner {
    position: absolute;
    top: 0;
    right: 0;
    bottom: 0;
    left: 0;
    flex-direction: column;
}

.production-planner__panel {
    flex-grow: 1;
}

.production-planner__top-bar {
    flex-direction: row;
    align-items: center;
    flex-shrink: 0;
    margin-bottom: var(--mantine-spacing-sm);
}

.production-planner__plans {
    flex-direction: row;
    flex-shrink: 1;
    overflow: hidden;
}

.production-planner__plan-actions {
    flex-direction: row;
    margin-left: var(--mantine-spacing-xs);
}

.production-planner__tabs {
    margin-left: var(--mantine-spacing-lg);
}

.production-planner__close-hint {
    margin-left: auto;
}

.production-planner__no-plan {
    margin-top: var(--mantine-spacing-xl);
    -unity-text-align: middle-center;
}

.production-planner__body {
    flex-grow: 1;
    flex-direction: row;
    min-height: 0;
}

.production-planner__main {
    flex-grow: 1;
    min-width: 0;
}

.production-planner__tab-content {
    flex-grow: 1;
    min-height: 0;
}

.production-planner__graph-footer {
    flex-direction: row;
    flex-shrink: 0;
    padding-top: var(--mantine-spacing-xs);
    border-top-width: 1px;
    border-top-color: var(--mantine-color-default-border);
}

.production-planner__side {
    width: 300px;
    flex-shrink: 0;
    margin-left: var(--stage-column-gap);
    border-left-width: 1px;
    border-left-color: var(--mantine-color-default-border);
    padding-left: var(--mantine-spacing-sm);
}
```

`GameUiTheme.tss` に 1 行 `@import`（`UiThemeImportBundleTest` が漏れを落とす）。

`visual-vocabulary.md` §1（全画面の UI は研究だけ、の行）の直後に 1 行:

```markdown
- 例外: 生産計画（`Client.Ui/Screens/ProductionPlanner`）は持ち物を出さず舞台いっぱいに出す（ADR 0108・画面案第3版）。工程のグラフと右の列を同時に見るため。
```

- [x] **Step 8: レシピビューアに入口を足す**

`Parts/CraftRecipeEntryView.cs` の `RecipeEntryPartsContext`（137 行→145 行）に足す:

```csharp
        public IProductionPlannerEntryCommands EntryCommands { get; }

        public RecipeEntryPartsContext(GameContentPresentation content, IRecipeCommands commands, RecipeItemSelection selection, IProductionPlannerEntryCommands entryCommands)
        {
            Content = content;
            Commands = commands;
            Selection = selection;
            EntryCommands = entryCommands;
        }
```

（`using Client.Ui.State.ProductionPlanner.Commands;`。）`RecipeScreenPresenter.cs` は ctor の引数の最後に `IProductionPlannerEntryCommands entryCommands` を足し、30 行目を `new RecipeEntryPartsContext(content, commands, selection, entryCommands)` にする。`RecipeScreenFixtures.cs` は 28 行目を `new RecipeEntryPartsContext(content, commands, selection, new RecordingEntryCommands())` にし、ファイルの末尾（クラスの外、同じ namespace）に足す:

```csharp
    /// <summary>
    /// レシピビューアの L1 用に、生産計画の入口を押した品目を記録する偽
    /// Fake that records items sent to the production-planner entry, for recipe viewer L1 tests
    /// </summary>
    public sealed class RecordingEntryCommands : CommandRecorder<ItemId>, IProductionPlannerEntryCommands
    {
        public void AddTargetAndOpen(ItemId itemId) => Record(itemId);
    }
```

（`using Client.Tests.Ui.TestDoubles;`・`using Client.Ui.State.ProductionPlanner.Commands;`。`RecipeScreenFixtures.cs` は 65 行→75 行。）

`new RecipeScreenPresenter(` を直接呼ぶテスト 2 か所も引数の最後に `new RecordingEntryCommands()` を足す（`grep -rn "new RecipeScreenPresenter(" moorestech_client/Assets/Scripts` の全ヒット 2 件）: `Client.Tests/Ui/Screens/Recipe/RecipeScreenSubscriptionTest.cs:63`（`…, new RecordingRecipeCommands(), _selection, new RecordingEntryCommands()).Initialize();`）・`Client.Tests/Ui/Crosscut/PresenterMountTest.cs:153`（`…, new RecordingRecipeCommands(), selection, new RecordingEntryCommands()).Initialize();`。`RecordingEntryCommands` は `RecipeScreenFixtures.cs` に置いた public の偽なので、`PresenterMountTest.cs` には `using Client.Tests.Ui.Screens.Recipe;` を足す（既にあれば足さない）。

`RecipeViewerView.cs` の `RebuildContent` で `_content.Add(header);` の直後に足す（ボタンは見出しの下。アイテムを選んでいるときだけ組まれる）:

```csharp
                // 生産計画の目標に足して開く（未解放の判定と拒否のトーストはコマンドが持つ）
                // Add as a production-plan target and open it (the command owns the lock check and the refusal toast)
                var planButton = new FormButton("recipe-viewer-add-to-plan", new UiText(LocalizationKeys.Ui.ProductionPlanner.AddToPlan), FormButtonVariant.Subtle);
                planButton.AddToClassList("recipe-viewer__add-to-plan");
                var itemId = selected.ItemId;
                planButton.OnClicked.Subscribe(_ => _context.EntryCommands.AddTargetAndOpen(itemId));
                _content.Add(planButton);
```

（`using Client.Ui.Components.Controls;`・`using UniRx;` を足す。ボタンは `_content.Clear()` で外れるので購読も一緒に捨てられる。）

`RecipeViewer.uss` の `.recipe-viewer .recipe-viewer__no-recipes` の規則の直後に足す（クラスだけ付けて規則が無いと効かない）:

```css
/* 見出しの下の「生産計画に追加」。見出しとの間を空け、幅は中身に合わせて左へ寄せる */
/* "Add to production plan" under the header; spaced from it and left-aligned at its content width */
.recipe-viewer .recipe-viewer__add-to-plan {
    margin-top: var(--mantine-spacing-xs);
    align-self: flex-start;
}
```

R1 の「解放済みのとき出る」は、レシピビューアの品目一覧が解放済みのアイテムだけを並べるので、選べる品目は解放済みになる。未解放・機械で作れない（手作りだけの）品目・目標の上限は、画面の中の品目一覧と同じ `ProductionPlanEditGuard.TryAcceptTarget` でコマンドが理由つきのトーストで止める（判断記録 D12）。

- [x] **Step 9: 文言を足す**

`Localization/localization.csv` の末尾に足す（列 `key,Source,english,japanese,german,korean`）:

```csv
ui.productionPlanner.title,Production plan,Production plan,生産計画,Produktionsplan,생산 계획
ui.productionPlanner.tabGraph,Graph,Graph,グラフ,Graph,그래프
ui.productionPlanner.tabMergedList,Totals,Totals,合算一覧,Summe,합산 목록
ui.productionPlanner.tabTree,Tree,Tree,ツリー,Baum,트리
ui.productionPlanner.tabRawTable,Raw materials,Raw materials,原料表,Rohstoffe,원료표
ui.productionPlanner.closeHint,Esc or right-click to close,Esc or right-click to close,Esc または右短押しで閉じる,Esc oder Rechtsklick zum Schließen,Esc 또는 짧은 우클릭으로 닫기
ui.productionPlanner.newPlan,New plan,New plan,新しい計画,Neuer Plan,새 계획
ui.productionPlanner.rename,Rename,Rename,名前を変える,Umbenennen,이름 변경
ui.productionPlanner.delete,Delete,Delete,削除,Löschen,삭제
ui.productionPlanner.newPlanTitle,Name the new plan,Name the new plan,新しい計画の名前,Name des neuen Plans,새 계획 이름
ui.productionPlanner.renamePlanTitle,Rename the plan,Rename the plan,計画の名前を変える,Plan umbenennen,계획 이름 변경
ui.productionPlanner.nameConfirm,OK,OK,決定,OK,확인
ui.productionPlanner.deletePlanTitle,Delete this plan?,Delete this plan?,この計画を削除しますか？,Diesen Plan löschen?,이 계획을 삭제할까요?
ui.productionPlanner.deletePlanConfirm,Delete,Delete,削除する,Löschen,삭제
ui.productionPlanner.defaultPlanName,Plan {number},Plan {number},計画 {number},Plan {number},계획 {number}
ui.productionPlanner.noPlan,Press 'New plan' or 'Add to production plan' in the inventory's recipe viewer,Press 'New plan' or 'Add to production plan' in the inventory's recipe viewer,「新しい計画」を押すか、インベントリのレシピビューアで「生産計画に追加」を押すと計画ができます,Drücke „Neuer Plan“ oder „Zum Produktionsplan hinzufügen“ in der Rezeptansicht des Inventars,'새 계획'을 누르거나 인벤토리의 레시피 뷰어에서 '생산 계획에 추가'를 누르세요
ui.productionPlanner.addToPlan,Add to production plan,Add to production plan,生産計画に追加,Zum Produktionsplan hinzufügen,생산 계획에 추가
ui.productionPlanner.perMinute,{value}/min,{value}/min,{value}/分,{value}/min,{value}/분
ui.productionPlanner.machineCount,{count} machines ({exact}),{count} machines ({exact}),{count}台（{exact}）,{count} Maschinen ({exact}),{count}대 ({exact})
ui.productionPlanner.unresolvedMaterial,Unknown material {id},Unknown material {id},解決できない素材 {id},Unbekanntes Material {id},알 수 없는 재료 {id}
ui.commandRejected.productionPlanInvalid,The plan could not be saved,The plan could not be saved,計画を保存できませんでした,Der Plan konnte nicht gespeichert werden,계획을 저장할 수 없습니다
ui.commandRejected.productionPlanNotFound,The plan was already deleted,The plan was already deleted,計画はすでに削除されています,Der Plan wurde bereits gelöscht,계획이 이미 삭제되었습니다
ui.commandRejected.productionPlanTooMany,This world has too many plans,This world has too many plans,このワールドの計画が多すぎます,Diese Welt hat zu viele Pläne,이 월드에 계획이 너무 많습니다
ui.commandRejected.productionPlanRequestFailed,Could not reach the server to save the plan,Could not reach the server to save the plan,計画をサーバーへ送れませんでした,Der Plan konnte nicht an den Server gesendet werden,계획을 서버에 보낼 수 없습니다
ui.commandRejected.productionPlanTargetLocked,This item is not unlocked yet,This item is not unlocked yet,このアイテムはまだ解放されていません,Dieser Gegenstand ist noch nicht freigeschaltet,이 아이템은 아직 해금되지 않았습니다
ui.commandRejected.productionPlanTargetNotProducible,No unlocked machine can make this item,No unlocked machine can make this item,このアイテムを作れる解放済みの機械がありません,Kein freigeschalteter Apparat kann diesen Gegenstand herstellen,이 아이템을 만들 수 있는 해금된 기계가 없습니다
ui.commandRejected.productionPlanTargetsFull,This plan already has the most targets it can hold (32),This plan already has the most targets it can hold (32),この計画の目標は上限（32）に達しています,Dieser Plan hat bereits die maximale Anzahl an Zielen (32),이 계획의 목표가 상한(32)에 도달했습니다
ui.commandRejected.productionPlanNameTooLong,The plan name is too long (up to 40 characters),The plan name is too long (up to 40 characters),計画の名前が長すぎます（40 字まで）,Der Planname ist zu lang (höchstens 40 Zeichen),계획 이름이 너무 깁니다(40자까지)
```

CSV の値に `,` と半角の `"` を含むものは無い（`noPlan` の英語は半角の `'`、ドイツ語は `„“`）。上限の数（32・40）を文に書いた 2 行は `ProductionPlanValidator.MaxTargets`・`MaxNameLength` を変えたら一緒に直す。`_CompileRequester.cs` の `dummyText` を `PP-2026-12-02-5` に書き換える。

- [x] **Step 10: DI を登録する**

`ProductionPlannerGameUiRegistration.cs`（前例 `ChallengeGameUiRegistration`）:

```csharp
using Client.Game.InGame.UI.UIState.State;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using VContainer;
using VContainer.Unity;

namespace Client.Starter.Registration.GameUi.Screens.ProductionPlanner
{
    // 生産計画画面の GameUi 登録（計画の写しと送信は MainGameModelRegistration）
    // Registers the production planner GameUi (the plan copy and sender live in MainGameModelRegistration)
    internal static class ProductionPlannerGameUiRegistration
    {
        public static void Register(ContainerBuilder builder)
        {
            // UI 状態は MainGameInteractionRegistration（215 行で 200 行超）でなくここで登録する
            // The UI state is registered here rather than in MainGameInteractionRegistration (215 lines, over 200)
            builder.Register<ProductionPlannerState>(Lifetime.Singleton);
            builder.RegisterEntryPoint<ProductionCatalogSource>().AsSelf().As<IProductionCatalogLookup>();
            builder.Register<ProductionPlannerSession>(Lifetime.Singleton);
            builder.RegisterEntryPoint<ProductionPlannerModel>().AsSelf();
            builder.Register<ProductionPlannerPlanListCommands>(Lifetime.Singleton);
            builder.Register<ProductionPlannerCommands>(Lifetime.Singleton).As<IProductionPlannerCommands>();
            builder.Register<ProductionPlannerEntryCommands>(Lifetime.Singleton).As<IProductionPlannerEntryCommands>();
            builder.RegisterEntryPoint<ProductionPlannerPresenter>();
        }
    }
}
```

`MainGameUiRegistration.cs`: `ChallengeGameUiRegistration.Register(builder);` の直後に `ProductionPlannerGameUiRegistration.Register(builder);` と using。

- [x] **Step 11: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^(?!.*\.Calculation\.V8).*(?:ProductionPlanner|UIState|UiState|UiScreen|UiActiveLayer|ScreenBackdrop|TrainRidingHud|HotbarViewModelFactory|InventoryScreenVisibility|Recipe|UiThemeImportBundle|UiCommandRejectReason)"`
Expected: ErrorCount 0 / 全 PASS。続けて L3: `uloop run-tests --project-path ./moorestech_client --filter-type class --filter-value "Client.Tests.EditModeInPlayingTest.Ui.ProductionPlanner.ProductionPlannerScreenOpenCloseTest" --timeout-seconds 1200`（終わった後のドメインリロード中は 45 秒待って再試行）

- [x] **Step 12: コミットする**

```bash
git add moorestech_client "Localization/localization.csv" .agents/skills/ref-uitk-design/references/visual-vocabulary.md
git commit -m "生産計画画面の骨組み（UI状態・経路・計画の新規/名前変更/削除・タブ）とレシピビューアの入口を足す"
```

### Task 6: グラフタブ（NodeGraphView に箱のドラッグと矢印ラベルを足す・工程の箱・動力の帯）

共有部品 `NodeGraphView` に opt-in の口を 2 つ足す（研究・チャレンジは何も変わらない）: ①箱のドラッグ移動（`EnableNodeDrag()` を呼んだ View だけ。動かした先はツリー座標で `OnNodeMoved` に流れる）、②矢印の中点に置くラベル（`NodeGraphContent` の新しい ctor の引数）。そのうえで工程の箱・矢印のラベル・下の帯を描く。

**Files:**
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Components/NodeGraph/NodeGraphView/Graph/NodeGraphEdgeLabel.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Components/NodeGraph/NodeGraphView/Graph/NodeGraphContent.cs`（ラベル付きの ctor を足し、既存の ctor はラベル無しでそこへ渡す）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Components/NodeGraph/NodeGraphView/Graph/NodeGraphScene.cs`（ラベルの配置・`MoveNode`・`TreePositionOf`）
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Components/NodeGraph/NodeGraphView/Drag/NodeGraphNodeMove.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Components/NodeGraph/NodeGraphView/Drag/NodeGraphNodeDragger.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Components/NodeGraph/NodeGraphView/NodeGraphView.cs`・`Pan/NodeGraphPanController.cs`・`NodeGraphView.uss`
- Modify: `.agents/skills/ref-uitk-design/references/component-catalog.md`（ノードグラフの行に `EnableNodeDrag()`・`OnNodeMoved`・ラベル付き `NodeGraphContent` を足し、使う画面に production-planner）
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Graph/PlanGraphViewModel.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Graph/PlanGraphBuilder.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Graph/PlanGraphAutoLayout.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Graph/PlanGraphTabView.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Graph/PlanNodeCard.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Graph/PlanPowerFooter.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Graph/PlanGraph.uss`
- Modify: `moorestech_client/Assets/UI Toolkit/GameUi/GameUiTheme.tss`（`PlanGraph.uss` の `@import` を 1 行）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/ProductionPlannerPresenter.cs`（区画を 2 つ登録）
- Modify: `Localization/localization.csv`・`_CompileRequester.cs`（`PP-2026-12-02-6`）
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Components/NodeGraph/NodeGraphView/NodeGraphViewNodeDragTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Components/NodeGraph/NodeGraphView/NodeGraphViewEdgeLabelTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/PlanGraphBuilderTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/PlanGraphTabViewTest.cs`

**Interfaces:**
- Consumes: Task 2 の `ProductionPlanResult`・`ProcessResult`・`PlanEdge`・`EdgeBeltLoad` 系・`PowerTotals`、Task 5 の `PlanContext`・`IProductionPlannerSection`・`ProductionMaterialPresenter`・`ProductionNumberText`・`MaterialRefResolver`・`IProductionPlannerCommands.SelectProcess/MoveNode`
- Produces（共有部品）: `sealed class NodeGraphEdgeLabel(string fromKey, string toKey, VisualElement label)`、`NodeGraphContent(IReadOnlyList<NodeGraphNode> nodes, IReadOnlyList<NodeGraphEdgeLabel> edgeLabels, NodeGraphFocus initialFocus)`（`IReadOnlyList<NodeGraphEdgeLabel> EdgeLabels`）、`readonly struct NodeGraphNodeMove(string key, Vector2 treePosition)`、`NodeGraphView.EnableNodeDrag()`・`IObservable<NodeGraphNodeMove> NodeGraphView.OnNodeMoved`
- Produces（State）: `sealed class PlanGraphNodeViewModel(MaterialKey material, ProcessResult result, Vector2 treePosition, IReadOnlyList<string> previousKeys, bool isSelected, double receivedByproductPerMinute)`（`string Key`。受取量は Task 7 で追加）、`sealed class PlanGraphEdgeViewModel(string fromKey, string toKey, double perMinute, EdgeBeltLoad belt)`、`sealed class PlanGraphViewModel(IReadOnlyList<PlanGraphNodeViewModel> nodes, IReadOnlyList<PlanGraphEdgeViewModel> edges, DemandSolveStatus status)`、`static class PlanGraphBuilder { static PlanGraphViewModel Build(PlanContext context) }`、`static class PlanGraphAutoLayout { const float ColumnWidth = 280f; const float RowHeight = 150f; static IReadOnlyDictionary<MaterialKey, Vector2> Layout(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets) }`

- [x] **Step 1: 失敗するテストを書く**

`NodeGraphViewNodeDragTest.cs`（前例 `NodeGraphViewGestureTest` の押し方。ズーム 1 倍でキャンバスとパネルの px が等しい）:

```csharp
using System.Collections.Generic;
using Client.Ui.Components.NodeGraph;
using NUnit.Framework;
using UniRx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Tests.Ui.Components.NodeGraph
{
    public class NodeGraphViewNodeDragTest : NodeGraphTestStage
    {
        private NodeGraphView _view;
        private VisualElement _card;
        private List<NodeGraphNodeMove> _moves;
        private List<string> _taps;

        [SetUp]
        public void MountGraph()
        {
            _view = MountView(MountHost(400f, 300f));
            _card = Card("card-a");
            _view.SetGraph(new NodeGraphContent(new[] { Node("a", 0f, 0f, _card), Node("b", 100f, 0f, Card("card-b")) }, NodeGraphFocus.None));
            _moves = new List<NodeGraphNodeMove>();
            _taps = new List<string>();
            _view.OnNodeMoved.Subscribe(_moves.Add);
            _view.OnNodeTapped.Subscribe(_taps.Add);
            simulate.FrameUpdate();
        }

        [Test]
        public void 有効にしていなければ箱の押下はパンになる()
        {
            PressAndDrag(_card.worldBound.center, new Vector2(20f, 10f));
            AssertViewport(20f, 10f, 1f, ReadViewport(_view));
            CollectionAssert.IsEmpty(_moves);
        }

        [Test]
        public void 有効にすると箱だけが動き離すとツリー座標で流れる()
        {
            _view.EnableNodeDrag();
            var before = _card.worldBound.center;
            PressAndDrag(before, new Vector2(20f, 10f));

            AssertViewport(0f, 0f, 1f, ReadViewport(_view));
            Assert.AreEqual(before.x + 20f, _card.worldBound.center.x, Tolerance);
            Assert.AreEqual(1, _moves.Count);
            Assert.AreEqual("a", _moves[0].Key);
            // ツリー座標は Y が上向きなので画面で下へ 10 は -10
            // Tree coordinates are Y-up, so 10 down on screen is -10
            Assert.AreEqual(new Vector2(20f, -10f), _moves[0].TreePosition);
            CollectionAssert.IsEmpty(_taps);
        }

        [Test]
        public void 箱の外の押下は有効でもパンになる()
        {
            _view.EnableNodeDrag();
            PressAndDrag(_view.worldBound.min + new Vector2(5f, 5f), new Vector2(20f, 10f));
            AssertViewport(20f, 10f, 1f, ReadViewport(_view));
            CollectionAssert.IsEmpty(_moves);
        }

        [Test]
        public void 動かした後の再描画で箱の位置が変わってもキャンバスは画面上で動かない()
        {
            _view.EnableNodeDrag();
            var otherBefore = _view.Q("card-b").worldBound.center;
            _view.SetGraph(new NodeGraphContent(new[] { Node("a", -300f, 0f, Card("card-a2")), Node("b", 100f, 0f, Card("card-b2")) }, NodeGraphFocus.None));
            simulate.FrameUpdate();
            Assert.AreEqual(otherBefore.x, _view.Q("card-b2").worldBound.center.x, Tolerance, "左へ広がった境界の分を視点で打ち消す");
        }

        [Test]
        public void ドラッグ中に作り直しが来ても箱は指に付いたままで離すと動かした分だけ流れる()
        {
            // 他者の編集の放送で、保存位置が動かす前のままの箱が作り直される（裁定「5件とも直す」の④）
            // A broadcast from someone else's edit rebuilds the box at its pre-drag saved position (ruling item 4)
            _view.EnableNodeDrag();
            var start = _card.worldBound.center;
            simulate.MouseDown(start, MouseButton.LeftMouse);
            simulate.MouseMove(start + new Vector2(10f, 5f));
            _view.SetGraph(new NodeGraphContent(new[] { Node("a", 0f, 0f, Card("card-a3")), Node("b", 100f, 0f, Card("card-b3")) }, NodeGraphFocus.None));
            simulate.MouseMove(start + new Vector2(20f, 10f));
            simulate.MouseUp(start + new Vector2(20f, 10f), MouseButton.LeftMouse);
            simulate.FrameUpdate();

            Assert.AreEqual(start.x + 20f, _view.Q("card-a3").worldBound.center.x, Tolerance, "作り直した箱も指の位置にある");
            Assert.AreEqual(1, _moves.Count);
            Assert.AreEqual(new Vector2(20f, -10f), _moves[0].TreePosition);
        }

        // 基底 NodeGraphTestStage.Drag と同じ署名にしない（隠すと CS0108 になる）
        // Not named like the base NodeGraphTestStage.Drag (hiding it raises CS0108)
        private void PressAndDrag(Vector2 start, Vector2 delta)
        {
            simulate.MouseDown(start, MouseButton.LeftMouse);
            simulate.MouseMove(start + delta * 0.5f);
            simulate.MouseMove(start + delta);
            simulate.MouseUp(start + delta, MouseButton.LeftMouse);
            simulate.FrameUpdate();
        }
    }
}
```

`NodeGraphTestStage.Card(name)` はカードの `name` に testid を付けるので、`_view.Q("card-b")` で引ける。

`NodeGraphViewEdgeLabelTest.cs`:

```csharp
using Client.Ui.Components.NodeGraph;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Tests.Ui.Components.NodeGraph
{
    public class NodeGraphViewEdgeLabelTest : NodeGraphTestStage
    {
        [Test]
        public void ラベルは線の中点に置かれ押下を拾わない()
        {
            var view = MountView(MountHost(400f, 300f));
            var a = Card("card-a");
            var b = Card("card-b");
            var label = new Label("12/min") { name = "edge-label" };
            view.SetGraph(new NodeGraphContent(new[] { Node("a", 0f, 0f, a), Node("b", 200f, 0f, b, "a") }, new[] { new NodeGraphEdgeLabel("a", "b", label) }, NodeGraphFocus.None));
            simulate.FrameUpdate();

            var expected = (a.parent.worldBound.position + b.parent.worldBound.position) * 0.5f;
            Assert.AreEqual(expected.x, label.parent.worldBound.position.x, 1f);
            Assert.AreEqual(PickingMode.Ignore, label.parent.pickingMode);
        }

        [Test]
        public void 両端の無いラベルは置かずにログに出す()
        {
            var view = MountView(MountHost(400f, 300f));
            UnityEngine.TestTools.LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("NodeGraphView"));
            view.SetGraph(new NodeGraphContent(new[] { Node("a", 0f, 0f, Card("card-a")) }, new[] { new NodeGraphEdgeLabel("a", "missing", new Label("x")) }, NodeGraphFocus.None));
        }
    }
}
```

`NodeGraphTestStage.Node(key, x, y, card, params string[] previousKeys)` の最後の引数が前のキー。

`PlanGraphBuilderTest.cs`（自動配置は目標が右端・原料が左へ、手で動かした箱は保存位置、矢印の向き）:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Graph;
using NUnit.Framework;
using UnityEngine;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class PlanGraphBuilderTest
    {
        [Test]
        public void 目標を右端に原料ほど左の列へ並べ矢印は供給側から使う側()
        {
            var graph = PlanGraphBuilder.Build(Context(Array.Empty<PlanNodePosition>()));
            var ingot = graph.Nodes.Single(n => n.Material.Equals(Ingot));
            var dust = graph.Nodes.Single(n => n.Material.Equals(Dust));
            var ore = graph.Nodes.Single(n => n.Material.Equals(Ore));
            Assert.AreEqual(0f, ingot.TreePosition.x);
            Assert.AreEqual(-PlanGraphAutoLayout.ColumnWidth, dust.TreePosition.x);
            Assert.AreEqual(-PlanGraphAutoLayout.ColumnWidth * 2f, ore.TreePosition.x);
            CollectionAssert.AreEqual(new[] { dust.Key }, ingot.PreviousKeys);
            Assert.AreEqual(15d, graph.Edges.Single(e => e.FromKey == dust.Key && e.ToKey == ingot.Key).PerMinute, 1e-9);
        }

        [Test]
        public void 手で動かした箱は保存した位置に置く()
        {
            var graph = PlanGraphBuilder.Build(Context(new[] { new PlanNodePosition(Dust, new Vector2(50f, 60f)) }));
            Assert.AreEqual(new Vector2(50f, 60f), graph.Nodes.Single(n => n.Material.Equals(Dust)).TreePosition);
        }

        [Test]
        public void 循環しても列の深さは素材数で頭打ちになる()
        {
            var plan = Plan(new[] { Target(Oxygen, 10) }, Array.Empty<PlanProcessSetting>());
            var catalog = TankCycle();
            var graph = PlanGraphBuilder.Build(new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, false, default, false));
            Assert.IsTrue(graph.Nodes.All(n => -PlanGraphAutoLayout.ColumnWidth * graph.Nodes.Count <= n.TreePosition.x));
        }

        private static PlanContext Context(PlanNodePosition[] nodes)
        {
            var catalog = OreChain();
            var basePlan = Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanProcessSetting>());
            var plan = new ProductionPlanSnapshot(basePlan.PlanGuid, basePlan.Name, basePlan.Targets, basePlan.Belt, basePlan.Processes, nodes);
            return new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, false, default, false);
        }
    }
}
```

`MaterialRefResolver` がマスタに無い Guid（fixture の素材）で警告を出すので、このテストは `[SetUp]` でテスト mod を読み、`LogAssert.ignoreFailingMessages = true` にするか、`PlanGraphBuilder` が `MaterialRef` の解決を受け取る形にする。ここでは前者を採らず、`PlanGraphBuilder.Build` は `MaterialRef` を作らず `MaterialKey` だけを持ち、`MaterialRefResolver.Resolve` は View 側（`PlanGraphTabView`）で呼ぶ。（判断記録 D13。L0 をマスタから切り離すため）

`PlanGraphTabViewTest.cs`（L1。台数と素材名が箱に出る・箱を押すと工程を選ぶ・下の帯に電力）:

```csharp
using System.Linq;
using Client.Tests.Ui.TestDoubles;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Graph;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.ViewModel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Kit = Client.Tests.Ui.Screens.ProductionPlanner.ProductionPlannerScreenTestKit;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    public class PlanGraphTabViewTest : ScreenTestHost
    {
        private Texture2D _texture;
        private RecordingProductionPlannerCommands _commands;
        private ProductionPlannerView _view;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            var materials = new ProductionMaterialPresenter(Kit.LoadMasterAndContent(_texture));
            var cursor = new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f));
            _commands = new RecordingProductionPlannerCommands();
            _view = new ProductionPlannerView(_commands, materials, cursor);
            _view.AddSection(new PlanGraphTabView(_view.TabContent(ProductionPlannerTab.Graph), _commands, materials, cursor));
            _view.AddSection(new PlanPowerFooter(_view.GraphFooter));
            _view.Render(Kit.OreChainPlan(ProductionPlannerTab.Graph, false));
            _view.SetShown(true);
            UiLayerStack.Build(rootVisualElement).GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(_view);
            simulate.FrameUpdate();
            simulate.FrameUpdate();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_texture);
        }

        [Test]
        public void 箱に台数と素材名が出て矢印に毎分とベルト本数が出る()
        {
            var counts = _view.Query<Label>(className: "plan-node-card__count").ToList().Select(l => l.text).ToList();
            CollectionAssert.Contains(counts, "2 machines (2.0)");
            var edgeTexts = _view.Query<Label>(className: "plan-graph__edge-label-text").ToList().Select(l => l.text).ToList();
            Assert.IsTrue(edgeTexts.Any(t => t.Contains("15/min")), string.Join(" | ", edgeTexts));
        }

        [Test]
        public void 箱を押すとその工程を選ぶ()
        {
            var card = _view.Query(className: "plan-node-card").First();
            var center = card.worldBound.center;
            simulate.MouseDown(center, MouseButton.LeftMouse);
            simulate.MouseUp(center, MouseButton.LeftMouse);
            simulate.FrameUpdate();
            Assert.IsTrue(_commands.Issued.Any(r => r.StartsWith("selectProcess:")));
        }

        [Test]
        public void 下の帯に必要電力が出る()
        {
            var footer = _view.GraphFooter.Query<Label>().ToList().Select(l => l.text).ToList();
            Assert.IsTrue(footer.Any(t => t.Contains("150")), string.Join(" | ", footer));
        }
    }
}
```

`simulate` は `ScreenTestHost` から使える。`RecordingProductionPlannerCommands` は `SelectProcess` を `selectProcess:<ノードのキー>` で記録する。

- [x] **Step 2: テストが失敗することを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `NodeGraphEdgeLabel`・`EnableNodeDrag`・`PlanGraphBuilder` が無いコンパイルエラー

- [x] **Step 3: 共有部品に矢印ラベルを足す**

`NodeGraphEdgeLabel.cs`:

```csharp
using UnityEngine.UIElements;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// 線（fromKey → toKey）の中点に置く表示。押下は拾わない
    /// Element placed at the midpoint of a line (fromKey → toKey); never picks presses
    /// </summary>
    public sealed class NodeGraphEdgeLabel
    {
        public string FromKey { get; }
        public string ToKey { get; }
        public VisualElement Label { get; }

        public NodeGraphEdgeLabel(string fromKey, string toKey, VisualElement label)
        {
            FromKey = fromKey;
            ToKey = toKey;
            Label = label;
        }
    }
}
```

`NodeGraphContent.cs`（研究・チャレンジの呼び出しは変えない。ラベルは常に空なので形の比較の結果も変わらない）。プロパティと ctor を次に替える（`using System;` を足す）:

```csharp
        public IReadOnlyList<NodeGraphNode> Nodes { get; }
        public IReadOnlyList<NodeGraphEdgeLabel> EdgeLabels { get; }
        public NodeGraphFocus InitialFocus { get; }

        public NodeGraphContent(IReadOnlyList<NodeGraphNode> nodes, NodeGraphFocus initialFocus) : this(nodes, Array.Empty<NodeGraphEdgeLabel>(), initialFocus)
        {
        }

        public NodeGraphContent(IReadOnlyList<NodeGraphNode> nodes, IReadOnlyList<NodeGraphEdgeLabel> edgeLabels, NodeGraphFocus initialFocus)
        {
            Nodes = nodes;
            EdgeLabels = edgeLabels;
            InitialFocus = initialFocus;
        }
```

`HasSameShapeAs` の注目点の比較（`return hasFocus == otherHasFocus && focus == otherFocus;`）を次に替え、`#region Internal` の中に `HasSameLabel` を足す:

```csharp
            if (hasFocus != otherHasFocus || focus != otherFocus) return false;
            // 矢印のラベルも並び・両端・要素の同一性まで見る
            // Edge labels are compared by order, endpoints and element identity too
            if (EdgeLabels.Count != other.EdgeLabels.Count) return false;
            for (var i = 0; i < EdgeLabels.Count; i++)
            {
                if (!HasSameLabel(EdgeLabels[i], other.EdgeLabels[i])) return false;
            }
            return true;
```

```csharp
            bool HasSameLabel(NodeGraphEdgeLabel label, NodeGraphEdgeLabel otherLabel)
            {
                return label.FromKey == otherLabel.FromKey && label.ToKey == otherLabel.ToKey && ReferenceEquals(label.Label, otherLabel.Label);
            }
```

`NodeGraphScene.cs`（`Rebuild` を「点の表→線とラベル」の形に組み直し、ドラッグ中の移動を足す。全文）:

```csharp
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// キャンバス上の線・ラベル・ノードの包みを組む
    /// Builds lines, labels and node wrappers on the canvas
    /// </summary>
    internal sealed class NodeGraphScene
    {
        private readonly VisualElement _canvas;
        private readonly NodeGraphEdgeLayer _edgeLayer = new();
        private readonly VisualElement _labelLayer = new() { pickingMode = PickingMode.Ignore };
        private readonly Dictionary<VisualElement, string> _keyByWrapper = new();
        private readonly Dictionary<string, VisualElement> _wrapperByKey = new();
        private readonly Dictionary<string, Vector2> _pointByKey = new();
        private readonly List<(string from, string to)> _lineKeys = new();
        private readonly List<(NodeGraphEdgeLabel label, VisualElement holder)> _labels = new();
        private NodeGraphCanvasBounds _bounds;

        public NodeGraphScene(VisualElement canvas)
        {
            _canvas = canvas;
            _canvas.Add(_edgeLayer);
            _labelLayer.AddToClassList("node-graph__label-layer");
            _canvas.Add(_labelLayer);
            ApplyBounds(NodeGraphGeometry.ComputeCanvasBounds(Array.Empty<Vector2>(), NodeGraphGeometry.CanvasPadding));
        }

        public bool HasNodes => 0 < _keyByWrapper.Count;

        public void Rebuild(IReadOnlyList<NodeGraphNode> nodes, IReadOnlyList<NodeGraphEdgeLabel> labels)
        {
            // 前の包み・ラベルを外し、重複キーを除いたノードの境界を決める
            // Remove previous wrappers and labels, then size the canvas from the de-duplicated nodes
            foreach (var wrapper in _keyByWrapper.Keys) wrapper.RemoveFromHierarchy();
            _keyByWrapper.Clear();
            _wrapperByKey.Clear();
            _pointByKey.Clear();
            _lineKeys.Clear();
            _labelLayer.Clear();
            _labels.Clear();
            var placed = new List<NodeGraphNode>();
            foreach (var node in nodes)
            {
                if (_wrapperByKey.ContainsKey(node.Key) || placed.Exists(p => p.Key == node.Key))
                {
                    Debug.LogError($"[NodeGraphView] duplicate node key '{node.Key}' is not placed");
                    continue;
                }
                placed.Add(node);
            }
            var positions = new List<Vector2>();
            foreach (var node in placed) positions.Add(node.TreePosition);
            ApplyBounds(NodeGraphGeometry.ComputeCanvasBounds(positions, NodeGraphGeometry.CanvasPadding));

            // 点の表を作り、線・ノード・ラベルを置く
            // Build the point table, then place lines, nodes and labels
            foreach (var node in placed) _pointByKey[node.Key] = ToCanvasPoint(node.TreePosition);
            foreach (var node in placed) AddLines(node);
            foreach (var node in placed) AddWrapper(node);
            foreach (var label in labels) AddLabel(label);
            Redraw();

            #region Internal

            void AddLines(NodeGraphNode node)
            {
                foreach (var previousKey in node.PreviousKeys)
                {
                    if (_pointByKey.ContainsKey(previousKey))
                    {
                        _lineKeys.Add((node.Key, previousKey));
                        continue;
                    }
                    Debug.LogError($"[NodeGraphView] node '{node.Key}' refers to missing previous key '{previousKey}'; the line is not drawn");
                }
            }

            void AddWrapper(NodeGraphNode node)
            {
                var wrapper = new VisualElement { pickingMode = PickingMode.Ignore };
                wrapper.AddToClassList("node-graph__node");
                wrapper.Add(node.Card);
                _canvas.Add(wrapper);
                _keyByWrapper.Add(wrapper, node.Key);
                _wrapperByKey.Add(node.Key, wrapper);
            }

            void AddLabel(NodeGraphEdgeLabel label)
            {
                if (!_pointByKey.ContainsKey(label.FromKey) || !_pointByKey.ContainsKey(label.ToKey))
                {
                    Debug.LogError($"[NodeGraphView] edge label '{label.FromKey}' -> '{label.ToKey}' refers to a missing node; not placed");
                    return;
                }
                var holder = new VisualElement { pickingMode = PickingMode.Ignore };
                holder.AddToClassList("node-graph__edge-label");
                label.Label.pickingMode = PickingMode.Ignore;
                holder.Add(label.Label);
                _labelLayer.Add(holder);
                _labels.Add((label, holder));
            }

            #endregion
        }

        public void MoveNode(string key, Vector2 canvasDelta)
        {
            // ドラッグ中は境界を変えず、点だけ動かして線・ラベル・包みを置き直す
            // While dragging, keep the bounds and only move the point, re-placing lines, labels and the wrapper
            _pointByKey[key] += canvasDelta;
            Redraw();
        }

        public Vector2 TreePositionOf(string key)
        {
            var point = _pointByKey[key];
            return new Vector2(point.x - _bounds.OffsetX, _bounds.OffsetY - point.y);
        }

        public Vector2 ToCanvasPoint(Vector2 treePoint) => NodeGraphGeometry.ToCanvasPoint(treePoint, _bounds);

        public bool ContainsKey(string key) => _wrapperByKey.ContainsKey(key);

        public bool TryFindNodeKey(VisualElement pressTarget, out string key)
        {
            for (var current = pressTarget; current != null && current != _canvas; current = current.parent)
            {
                if (_keyByWrapper.TryGetValue(current, out key)) return true;
            }
            key = null;
            return false;
        }

        private void Redraw()
        {
            var lines = new List<NodeGraphLine>();
            foreach (var (from, to) in _lineKeys) lines.Add(NodeGraphGeometry.LineBetween(_pointByKey[from], _pointByKey[to]));
            _edgeLayer.SetLines(lines);
            foreach (var (key, wrapper) in _wrapperByKey)
            {
                wrapper.style.left = _pointByKey[key].x;
                wrapper.style.top = _pointByKey[key].y;
            }
            foreach (var (label, holder) in _labels)
            {
                var middle = (_pointByKey[label.FromKey] + _pointByKey[label.ToKey]) * 0.5f;
                holder.style.left = middle.x;
                holder.style.top = middle.y;
            }
        }

        private void ApplyBounds(NodeGraphCanvasBounds bounds)
        {
            _bounds = bounds;
            _canvas.style.width = bounds.Width;
            _canvas.style.height = bounds.Height;
        }
    }
}
```

線の向き（`LineBetween(node, previous)`）は元の実装と同じ。ラベルの層は線より上・ノードより下（`_canvas` へ線→ラベル層→ノードの順に足すので、`Rebuild` のたびに足すノードは常にラベル層より後ろの兄弟になる）。既存の `NodeGraphViewRenderTest`・`NodeGraphViewLookTest` が通ることで、研究・チャレンジの見た目が変わらないことを確かめる。

`NodeGraphView.uss` に足す:

```css
/* 矢印のラベル: 中点に中心を合わせる。押下を拾わない（ノードの押下とパンを邪魔しない） */
/* Edge label: centered on the midpoint; never picks presses (does not block node presses or pans) */
.node-graph__label-layer {
    position: absolute;
    left: 0;
    top: 0;
}

.node-graph__edge-label {
    position: absolute;
    width: 0;
    height: 0;
    align-items: center;
    justify-content: center;
}

.node-graph__edge-label > * {
    flex-shrink: 0;
}
```

- [x] **Step 4: 共有部品に箱のドラッグを足す**

`NodeGraphNodeMove.cs`:

```csharp
using UnityEngine;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// ドラッグで動かした箱の行き先（ツリー座標・Y 上向き）
    /// Destination of a dragged node (tree coordinates, Y up)
    /// </summary>
    public readonly struct NodeGraphNodeMove
    {
        public string Key { get; }
        public Vector2 TreePosition { get; }

        public NodeGraphNodeMove(string key, Vector2 treePosition)
        {
            Key = key;
            TreePosition = treePosition;
        }
    }
}
```

`NodeGraphNodeDragger.cs`:

```csharp
using System;
using UniRx;
using UnityEngine;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// 有効にした View だけ、箱の押下からのドラッグを箱の移動にする
    /// For views that enable it, turns a drag that starts on a node into moving that node
    /// </summary>
    internal sealed class NodeGraphNodeDragger
    {
        private readonly NodeGraphScene _scene;
        private readonly Subject<NodeGraphNodeMove> _onNodeMoved = new();
        private Vector2 _draggedCanvas;
        private string _draggingKey;

        public bool IsEnabled { get; private set; }
        public IObservable<NodeGraphNodeMove> OnNodeMoved => _onNodeMoved;

        public NodeGraphNodeDragger(NodeGraphScene scene)
        {
            _scene = scene;
        }

        public void Enable()
        {
            IsEnabled = true;
        }

        public bool TryBegin(string pressedKey)
        {
            // 動かせる箱を押したときだけ、その箱を動かし中として覚える
            // Remember the box as being dragged only when a draggable box was pressed
            if (!IsEnabled || pressedKey == null || !_scene.ContainsKey(pressedKey)) return false;
            _draggingKey = pressedKey;
            _draggedCanvas = Vector2.zero;
            return true;
        }

        public void ReapplyAfterRebuild()
        {
            // 作り直しは保存位置（動かす前）に箱を置くので、動かした分を足し直して指に付けたままにする
            // A rebuild puts the box at its saved (pre-drag) position, so re-add the dragged offset to keep it under the pointer
            // silent-ok: 動かしていない / 正常系
            if (_draggingKey == null) return;
            // silent-ok: 作り直しで箱が消えた / 離したときに End が「消えた」をログに出す
            if (!_scene.ContainsKey(_draggingKey)) return;
            _scene.MoveNode(_draggingKey, _draggedCanvas);
        }

        public void DragBy(string key, Vector2 panelDelta, float viewportScale)
        {
            // パネルの px をズームで割ってキャンバスの px にする
            // Divide panel px by the zoom to get canvas px
            var canvasDelta = panelDelta / viewportScale;
            _draggedCanvas += canvasDelta;
            _scene.MoveNode(key, canvasDelta);
        }

        public void End(string key)
        {
            // 押している間に SetGraph でキーが消えたら流さず知らせる
            // If SetGraph removed the key during the press, report instead of emitting
            var moved = _draggedCanvas;
            _draggedCanvas = Vector2.zero;
            _draggingKey = null;
            if (!_scene.ContainsKey(key))
            {
                Debug.LogWarning($"[NodeGraphView] node move dropped: node '{key}' is no longer in the graph");
                return;
            }
            // silent-ok: 動いていない（閾値ちょうど）なら流さない / 正常系
            if (moved == Vector2.zero) return;
            _onNodeMoved.OnNext(new NodeGraphNodeMove(key, _scene.TreePositionOf(key)));
        }

        public void Cancel(string key)
        {
            // 取消は元の位置へ戻す
            // A cancel puts the node back
            if (_scene.ContainsKey(key)) _scene.MoveNode(key, -_draggedCanvas);
            _draggedCanvas = Vector2.zero;
            _draggingKey = null;
        }
    }
}
```

`NodeGraphPanController.cs`（98 行→125 行。全文。`OnTapped` は変えない＝閾値未満の解放は箱の上でもタップ）:

```csharp
using Client.Ui.Foundation.Input.Gesture;
using Client.Ui.Foundation.Motion.Playback;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Ui.Components.NodeGraph
{
    /// <summary>
    /// ビューポートの押下を分類してパン・タップ・滑走・箱の移動にする。web: web@6248097123/src/shared/treeView/useTreePanGesture.ts と viewport/usePanInertia.ts
    /// Classifies viewport presses into pan, tap, glide and node move; web: useTreePanGesture.ts and viewport/usePanInertia.ts
    /// </summary>
    /// <remarks>
    /// UiPressMove は時刻を持たないので、ポインタ事象の時刻を UiPressGesture より先に登録した受け手で記録して速度に使う（A-116）
    /// UiPressMove carries no time, so pointer event timestamps are recorded by callbacks registered before UiPressGesture and used for velocity (A-116)
    /// </remarks>
    internal sealed class NodeGraphPanController : IUiPressGestureHandler
    {
        private readonly NodeGraphView _view;
        private readonly NodeGraphPointerFeedback _pointerFeedback;
        private readonly NodeGraphNodeDragger _dragger;
        private readonly NodeGraphPanInertiaTracker _tracker = new();
        private UiMotionHandle _glide;
        private long _lastPointerTimestamp;
        private VisualElement _lastPointerDownTarget;
        private string _pressedNodeKey;
        private bool _draggingNode;

        public NodeGraphPanController(NodeGraphView view, NodeGraphPointerFeedback pointerFeedback, NodeGraphNodeDragger dragger)
        {
            _view = view;
            _pointerFeedback = pointerFeedback;
            _dragger = dragger;

            // 同じ要素の同じ相の受け手は登録順に走るので、記録と滑走の停止を先に登録する
            // Callbacks on the same element and phase run in registration order, so recording and glide stop go first
            view.RegisterCallback<PointerDownEvent>(OnAnyPointerDown);
            view.RegisterCallback<PointerMoveEvent>(evt => _lastPointerTimestamp = evt.timestamp);
            view.RegisterCallback<PointerUpEvent>(evt => _lastPointerTimestamp = evt.timestamp);
            new UiPressGesture(view, this);
        }

        public void CancelGlide()
        {
            // silent-ok: 滑走していなければ止めるものが無い / 正常系で知らせる相手はいない
            if (_glide == null) return;
            _glide.Cancel();
            _glide = null;
        }

        public void OnPressStarted(Vector2 panelPosition)
        {
            // 押した時点でノードのキーを覚える。箱を動かせる View で箱を押したら、この押下は箱の移動になる
            // Remember the node key at press time; on node-draggable views a press on a node becomes a node move
            _tracker.Reset();
            _pressedNodeKey = _view.FindNodeKey(_lastPointerDownTarget);
            _draggingNode = _dragger.TryBegin(_pressedNodeKey);
        }

        public void OnDragMoved(UiPressMove move)
        {
            if (_draggingNode)
            {
                _dragger.DragBy(_pressedNodeKey, move.SinceLast, _view.ViewportScale);
                return;
            }

            // パン中は握った手のカーソルとクラスにする（Web の :active の grabbing）
            // Show the grabbing cursor and class while panning (the Web :active grabbing)
            _pointerFeedback.StartPanning();

            // 座標はパネル px（＝ビューポートの局所の px）なので、そのまま速度とパンに使う
            // Coordinates are panel px (= viewport-local px), so they feed velocity and pan as-is
            _tracker.TrackMove(move.SinceLast, _lastPointerTimestamp);
            _view.PanBy(move.SinceLast);
        }

        public void OnDragEnded(Vector2 panelPosition)
        {
            if (_draggingNode)
            {
                _draggingNode = false;
                _dragger.End(_pressedNodeKey);
                return;
            }
            _pointerFeedback.EndPanning(panelPosition);
            // silent-ok: 止まってから離した・遅い回は Web と同じく滑走しない / 正常系で知らせる相手はいない
            if (!_tracker.TryStartFling(_lastPointerTimestamp, out var velocity)) return;
            _glide = UiMotionPlayer.Play(_view, NodeGraphPanVelocity.CreateGlide(velocity.magnitude, new NodeGraphGlideStep(_view, velocity.normalized)));
        }

        public void OnTapped(VisualElement pressTarget)
        {
            _draggingNode = false;
            _view.TapNode(_pressedNodeKey);
        }

        public void OnAborted(bool dragged)
        {
            // 取消・捕捉の喪失はドラッグ済みでも滑走させず、握った手を戻す。箱の移動中なら元の位置へ戻す
            // A cancel or lost capture never glides, drops the grabbing cursor, and puts a dragged node back
            if (_draggingNode)
            {
                _draggingNode = false;
                _dragger.Cancel(_pressedNodeKey);
            }
            _pointerFeedback.AbortPanning();
            _tracker.Reset();
            CancelGlide();
        }

        private void OnAnyPointerDown(PointerDownEvent evt)
        {
            // 押下は受理の可否（右ボタン・第 2 ポインタ）によらず滑走を止める（Web の onPointerDown の包み）
            // Any press stops the glide whether or not it is accepted (right button, second pointer), like the Web onPointerDown wrapper
            _lastPointerTimestamp = evt.timestamp;
            _lastPointerDownTarget = evt.target as VisualElement;
            CancelGlide();
        }
    }
}
```

`NodeGraphView.cs`（今 177 行→196 行）。足すのは次の 5 か所。

① フィールド `private readonly NodeGraphPanController _pan;` の直後:

```csharp
        private readonly NodeGraphNodeDragger _dragger;
```

② `public IObservable<string> OnNodeTapped => _onNodeTapped;` の直後:

```csharp
        public IObservable<NodeGraphNodeMove> OnNodeMoved => _dragger.OnNodeMoved;
```

③ ctor の `_pan = new NodeGraphPanController(this, _pointerFeedback);` を次の 2 行に替える:

```csharp
            _dragger = new NodeGraphNodeDragger(_scene);
            _pan = new NodeGraphPanController(this, _pointerFeedback, _dragger);
```

④ `SetGraph` の `_scene.Rebuild(content.Nodes);` を次に替える（`SetGraph` は境界が変わっても中央へ寄せ直さない。寄せるのは初回の `CenterOnInitialFocusOnce` だけ）:

```csharp
            // 箱を動かせる View では、境界の広がりで画面上の絵が動かないよう視点で打ち消す
            // On node-draggable views, offset the viewport so growing bounds do not shift the picture on screen
            var originBefore = _scene.ToCanvasPoint(Vector2.zero);
            _scene.Rebuild(content.Nodes, content.EdgeLabels);
            var shift = originBefore - _scene.ToCanvasPoint(Vector2.zero);
            if (_dragger.IsEnabled && shift != Vector2.zero) PanBy(shift * _viewport.Scale);
            // ドラッグ中の作り直し（他者の編集の放送）でも箱を指に付けたままにする
            // Keep a box under the pointer when a rebuild (someone else's edit broadcast) arrives mid-drag
            _dragger.ReapplyAfterRebuild();
```

⑤ `internal void PanBy(Vector2 delta)` の直前:

```csharp
        // 箱のドラッグを有効にする（研究・チャレンジは呼ばない）
        // Enable node dragging (research and challenges never call this)
        public void EnableNodeDrag() => _dragger.Enable();

        internal float ViewportScale => _viewport.Scale;
```

- [x] **Step 5: グラフの VM と自動配置を書く**

`PlanGraphViewModel.cs`:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Graph
{
    public sealed class PlanGraphNodeViewModel
    {
        public MaterialKey Material { get; }
        public ProcessResult Result { get; }
        public Vector2 TreePosition { get; }
        public IReadOnlyList<string> PreviousKeys { get; }
        public bool IsSelected { get; }
        public string Key => Material.ToNodeKey();

        public PlanGraphNodeViewModel(MaterialKey material, ProcessResult result, Vector2 treePosition, IReadOnlyList<string> previousKeys, bool isSelected)
        {
            Material = material;
            Result = result;
            TreePosition = treePosition;
            PreviousKeys = previousKeys;
            IsSelected = isSelected;
        }
    }

    public sealed class PlanGraphEdgeViewModel
    {
        public string FromKey { get; }
        public string ToKey { get; }
        public double PerMinute { get; }
        public EdgeBeltLoad Belt { get; }

        public PlanGraphEdgeViewModel(string fromKey, string toKey, double perMinute, EdgeBeltLoad belt)
        {
            FromKey = fromKey;
            ToKey = toKey;
            PerMinute = perMinute;
            Belt = belt;
        }
    }

    public sealed class PlanGraphViewModel
    {
        public IReadOnlyList<PlanGraphNodeViewModel> Nodes { get; }
        public IReadOnlyList<PlanGraphEdgeViewModel> Edges { get; }
        public DemandSolveStatus Status { get; }

        public PlanGraphViewModel(IReadOnlyList<PlanGraphNodeViewModel> nodes, IReadOnlyList<PlanGraphEdgeViewModel> edges, DemandSolveStatus status)
        {
            Nodes = nodes;
            Edges = edges;
            Status = status;
        }
    }
}
```

`PlanGraphAutoLayout.cs`（目標を x=0、使う側から 1 段遠いほど左の列。循環しても素材数で頭打ち）:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Graph
{
    /// <summary>
    /// 工程の箱の自動配置（右端が目標、原料ほど左。列の中は上から並べる）
    /// Automatic box layout (targets on the right, raw materials further left; stacked top-down in each column)
    /// </summary>
    public static class PlanGraphAutoLayout
    {
        public const float ColumnWidth = 280f;
        public const float RowHeight = 150f;

        public static IReadOnlyDictionary<MaterialKey, Vector2> Layout(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets)
        {
            // 深さ = 目標からの最長の段数。循環でも増え続けないよう素材数で打ち切る
            // Depth is the longest step count from the targets; capped by the material count so cycles cannot grow it forever
            var materials = result.Processes.Select(p => p.Process.Material).ToList();
            var depth = materials.ToDictionary(m => m, _ => 0);
            var targetKeys = new HashSet<MaterialKey>(targets.Select(t => MaterialKey.Item(t.ItemGuid)));
            for (var pass = 0; pass < materials.Count; pass++)
            {
                var changed = false;
                foreach (var edge in result.Edges)
                {
                    if (!depth.ContainsKey(edge.From) || !depth.ContainsKey(edge.To)) continue;
                    // 入力は使う側より 1 段左、副産物は作る側と同じ段の 1 つ右寄り（列を増やさない）
                    // Inputs sit one column left of the consumer; by-products share the producer's column (no extra column)
                    var (left, right) = edge.Kind == PlanEdgeKind.Input ? (edge.From, edge.To) : (edge.To, edge.From);
                    var wanted = edge.Kind == PlanEdgeKind.Input ? depth[right] + 1 : Math.Max(0, depth[right] - 1);
                    if (targetKeys.Contains(left) || wanted <= depth[left] || materials.Count < wanted) continue;
                    depth[left] = wanted;
                    changed = true;
                }
                if (!changed) break;
            }

            // 列ごとに見つかった順で上から置く（Y 上向きなので下へ行くほど負）
            // Place top-down within each column in discovery order (Y up, so lower rows are negative)
            var positions = new Dictionary<MaterialKey, Vector2>();
            foreach (var column in materials.GroupBy(m => depth[m]))
            {
                var row = 0;
                foreach (var material in column) positions[material] = new Vector2(-column.Key * ColumnWidth, -row++ * RowHeight);
            }
            return positions;
        }
    }
}
```

`PlanGraphBuilder.cs`:

```csharp
using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Graph
{
    /// <summary>
    /// 計算結果からグラフの箱と矢印を組む（手で動かした箱は保存位置）
    /// Builds graph boxes and arrows from the result (hand-moved boxes use their saved position)
    /// </summary>
    public static class PlanGraphBuilder
    {
        public static PlanGraphViewModel Build(PlanContext context)
        {
            var result = context.Result;
            var auto = PlanGraphAutoLayout.Layout(result, context.Plan.Targets);
            var hasSelection = context.TryGetSelectedProcess(out var selected);

            // 箱の前のキーは、その箱へ入ってくる矢印の出どころ
            // A box's previous keys are the sources of arrows entering it
            var nodes = new List<PlanGraphNodeViewModel>();
            foreach (var process in result.Processes)
            {
                var material = process.Process.Material;
                var position = context.Plan.TryGetNodePosition(material, out var saved) ? saved : auto[material];
                var previous = result.Edges.Where(e => e.To.Equals(material)).Select(e => e.From.ToNodeKey()).Distinct().ToList();
                nodes.Add(new PlanGraphNodeViewModel(material, process, position, previous, hasSelection && selected.Equals(material)));
            }
            var edges = result.Edges.Select(e => new PlanGraphEdgeViewModel(e.From.ToNodeKey(), e.To.ToNodeKey(), e.PerMinute, e.Belt)).ToList();
            return new PlanGraphViewModel(nodes, edges, result.Status);
        }
    }
}
```

同じ 2 つの箱の間に入力と副産物の矢印が両方ある場合、線は 1 本で、ラベルは 2 つ重なる。v8 マスタにその形は無い（判断記録 D14）。

- [x] **Step 6: 箱・グラフタブ・下の帯を描く**

`PlanNodeCard.cs`（機械はアイコンだけ、台数と素材名を大きく、毎分は小さく）:

```csharp
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Icons;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Graph;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Graph
{
    /// <summary>
    /// 工程の箱（機械のアイコン・台数・素材のアイコンと名前・毎分・供給/未解放/余剰）。押下は拾わない（NodeGraphView のタップで受ける）
    /// Process box (machine icon, count, material icon and name, per minute, supplied/locked/surplus); picks no presses (taps come through NodeGraphView)
    /// </summary>
    public static class PlanNodeCard
    {
        public static VisualElement Create(PlanGraphNodeViewModel node, ProductionMaterialPresenter materials)
        {
            var card = new VisualElement { name = $"plan-node-{node.Key}", pickingMode = PickingMode.Position };
            card.AddToClassList("plan-node-card");
            card.EnableInClassList("plan-node-card--selected", node.IsSelected);
            card.EnableInClassList("plan-node-card--target", node.Result.IsTarget);

            // 1 行目: 機械のアイコンと台数（大）
            // Row 1: machine icon and count (large)
            var head = Row("plan-node-card__head");
            switch (node.Result.Process)
            {
                case RecipeProcess recipe:
                    head.Add(Icon(materials.MachineIcon(recipe.Recipe.Machine)));
                    head.Add(Text(ProductionNumberText.MachineCount(node.Result.MachineCount, node.Result.MachineCountCeiling), "plan-node-card__count"));
                    break;
                case SourceProcess source:
                    head.Add(Icon(materials.MachineIcon(source.Source.Machine)));
                    head.Add(Text(ProductionNumberText.MachineCount(node.Result.MachineCount, node.Result.MachineCountCeiling), "plan-node-card__count"));
                    break;
                case SuppliedProcess:
                    head.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.Supplied, new[] { new Client.Localization.LocalizationTextParam("value", ProductionNumberText.Decimal(node.Result.ProducedPerMinute)) }), "plan-node-card__count"));
                    break;
                default:
                    head.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.Locked), "plan-node-card__count"));
                    break;
            }
            card.Add(head);

            // 2 行目: 素材のアイコンと名前（大）、3 行目: 毎分（小）と余剰
            // Row 2: material icon and name (large); row 3: per minute (small) and surplus
            var display = MaterialRefResolver.Resolve(node.Material);
            var name = Row("plan-node-card__material");
            if (materials.TryIcon(display, out var icon)) name.Add(Icon(icon));
            name.Add(Text(materials.Name(display), "plan-node-card__name"));
            card.Add(name);
            card.Add(Text(ProductionNumberText.PerMinute(node.Result.ProducedPerMinute), "plan-node-card__per-minute"));
            if (0d < node.Result.SurplusPerMinute) card.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.Surplus, new[] { new Client.Localization.LocalizationTextParam("value", ProductionNumberText.Decimal(node.Result.SurplusPerMinute)) }), "plan-node-card__surplus"));
            return card;
        }

        private static VisualElement Row(string className)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList(className);
            return row;
        }

        private static GameIcon Icon(UiIcon icon)
        {
            var element = new GameIcon { pickingMode = PickingMode.Ignore };
            element.AddToClassList("plan-node-card__icon");
            element.SetIcon(icon, GameIconFallback.IdText);
            return element;
        }

        private static LocalizedLabel Text(UiText text, string className)
        {
            var label = new LocalizedLabel(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }
    }
}
```

（カード自身は `PickingMode.Position` で、`NodeGraphScene.TryFindNodeKey` が親を辿って包みのキーを引けるようにする。研究のカードと同じく Button・Clickable は使わない。）

`PlanGraphTabView.cs`:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.NodeGraph;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Graph;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UniRx;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Graph
{
    /// <summary>
    /// グラフタブ（素材ごとの箱・矢印の毎分とベルト本数・未収束の注意）
    /// Graph tab (one box per material, per-minute and belt count on arrows, non-convergence notice)
    /// </summary>
    public sealed class PlanGraphTabView : IProductionPlannerSection
    {
        private readonly NodeGraphView _graph;
        private readonly LocalizedLabel _notConverged;
        private readonly ProductionMaterialPresenter _materials;

        public PlanGraphTabView(VisualElement host, IProductionPlannerCommands commands, ProductionMaterialPresenter materials, IUiOsCursor osCursor)
        {
            _materials = materials;
            _notConverged = new LocalizedLabel(new UiText(LocalizationKeys.Ui.ProductionPlanner.NotConverged)) { name = "production-planner-not-converged" };
            _notConverged.AddToClassList("plan-graph__warning");
            _graph = new NodeGraphView("production-planner", osCursor);
            _graph.AddToClassList("plan-graph");
            _graph.EnableNodeDrag();

            // 箱を押すと工程を選び、動かすと位置を保存する
            // A tap selects the process; a move saves the position
            _graph.OnNodeTapped.Subscribe(key =>
            {
                if (MaterialKey.TryParseNodeKey(key, out var material)) commands.SelectProcess(material);
            });
            _graph.OnNodeMoved.Subscribe(move =>
            {
                if (MaterialKey.TryParseNodeKey(move.Key, out var material)) commands.MoveNode(material, move.TreePosition);
            });
            // 下の帯（GraphFooter）より前に入れる
            // Insert before the footer (GraphFooter)
            host.Insert(0, _graph);
            host.Insert(0, _notConverged);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            // silent-ok: 見えていないタブは描かない / タブを切り替えた Render で描く
            if (tab != ProductionPlannerTab.Graph) return;
            var graph = PlanGraphBuilder.Build(context);
            UiDisplay.SetShown(_notConverged, graph.Status == DemandSolveStatus.NotConverged);

            var nodes = new List<NodeGraphNode>();
            foreach (var node in graph.Nodes) nodes.Add(new NodeGraphNode(node.Key, node.TreePosition, node.PreviousKeys, PlanNodeCard.Create(node, _materials)));
            var labels = new List<NodeGraphEdgeLabel>();
            foreach (var edge in graph.Edges) labels.Add(new NodeGraphEdgeLabel(edge.FromKey, edge.ToKey, EdgeLabel(edge)));
            var focus = 0 < graph.Nodes.Count ? NodeGraphFocus.At(graph.Nodes[0].TreePosition) : NodeGraphFocus.None;
            _graph.SetGraph(new NodeGraphContent(nodes, labels, focus));
        }

        private static VisualElement EdgeLabel(PlanGraphEdgeViewModel edge)
        {
            // 「N/分」と、アイテムの矢印なら「ベルト N本」
            // "N/min", plus "N belts" on item arrows
            var box = new VisualElement();
            box.AddToClassList("plan-graph__edge-label");
            box.Add(Line(ProductionNumberText.PerMinute(edge.PerMinute)));
            if (edge.Belt is ItemBeltLoad belts) box.Add(Line(new UiText(LocalizationKeys.Ui.ProductionPlanner.BeltCount, new[] { new Client.Localization.LocalizationTextParam("count", belts.Belts.ToString()) })));
            if (edge.Belt is NoBeltLoad) box.Add(Line(new UiText(LocalizationKeys.Ui.ProductionPlanner.NoBelt)));
            return box;

            LocalizedLabel Line(UiText text)
            {
                var label = new LocalizedLabel(text) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("plan-graph__edge-label-text");
                label.AddToClassList(UiTypographyClass.TextXs);
                return label;
            }
        }
    }
}
```

`NodeGraphFocus.At(Vector2 treePoint)`（`Graph/NodeGraphFocus.cs`）。最初に開いたときだけ注目点へ寄り、その後の Render では視点を動かさない（`NodeGraphView` の既存の振る舞い）。

`PlanPowerFooter.cs`（必要電力と歯車動力。採掘量は出さない）:

```csharp
using System.Globalization;
using System.Linq;
using Client.Localization;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Graph
{
    /// <summary>
    /// グラフ下の帯（必要電力・回転数ごとの歯車トルクと合計の歯車動力）
    /// Footer under the graph (electric power, gear torque per rpm and total gear power)
    /// </summary>
    public sealed class PlanPowerFooter : IProductionPlannerSection
    {
        private readonly LocalizedLabel _electric;
        private readonly LocalizedLabel _gear;

        public PlanPowerFooter(VisualElement footer)
        {
            _electric = Create(footer, "production-planner-power-electric");
            _gear = Create(footer, "production-planner-power-gear");
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            var power = context.Result.Power;
            _electric.SetText(new UiText(LocalizationKeys.Ui.ProductionPlanner.ElectricPower, new[] { new LocalizationTextParam("value", ProductionNumberText.Decimal(power.ElectricWatts)) }));
            var perRpm = string.Join(" / ", power.GearByRpm.Select(g => $"{ProductionNumberText.Decimal(g.Torque)}@{g.Rpm.ToString(CultureInfo.InvariantCulture)}rpm"));
            _gear.SetText(new UiText(LocalizationKeys.Ui.ProductionPlanner.GearPower, new[] { new LocalizationTextParam("total", ProductionNumberText.Decimal(power.GearPower)), new LocalizationTextParam("detail", perRpm) }));
        }

        private static LocalizedLabel Create(VisualElement footer, string testid)
        {
            // 計画が無い間は Render が来ないので、空の文で載せる（文の無い LocalizedLabel は載せた時に LogError を出す）
            // Render does not run without a plan, so attach with empty text (a text-less LocalizedLabel logs an error on attach)
            var label = new LocalizedLabel(UiText.Empty) { name = testid };
            label.AddToClassList(UiTypographyClass.TextSm);
            label.AddToClassList("production-planner__power");
            footer.Add(label);
            return label;
        }
    }
}
```

`PlanGraph.uss`:

```css
/* グラフはタブの中身いっぱい、下の帯の上 */
/* The graph fills the tab content above the footer */
.plan-graph {
    flex-grow: 1;
}

.plan-graph__warning {
    color: var(--mantine-color-red-text);
}

/* 箱: 中心を点に据える。台数と素材名を大きく、毎分は小さく */
/* Box: centered on its point; count and material name large, per minute small */
.plan-node-card {
    width: 190px;
    translate: -50% -50%;
    padding: var(--mantine-spacing-xs);
    border-width: 1px;
    border-color: var(--mantine-color-default-border);
    border-radius: var(--mantine-radius-sm);
    background-color: var(--mantine-color-dark-7);
}

.plan-node-card--target {
    border-color: var(--mantine-color-blue-text);
}

.plan-node-card--selected {
    border-width: 2px;
    border-color: var(--mantine-color-green-text);
}

.plan-node-card__head,
.plan-node-card__material {
    flex-direction: row;
    align-items: center;
}

.plan-node-card__icon {
    width: 28px;
    height: 28px;
    margin-right: var(--mantine-spacing-xs);
}

.plan-node-card__count,
.plan-node-card__name {
    font-size: var(--mantine-font-size-lg);
    -unity-font-style: bold;
}

.plan-node-card__per-minute {
    font-size: var(--mantine-font-size-xs);
    color: var(--mantine-color-dimmed);
}

.plan-node-card__surplus {
    font-size: var(--mantine-font-size-xs);
    color: var(--mantine-color-dimmed);
}

.plan-graph__edge-label {
    align-items: center;
    padding: 0 var(--mantine-spacing-xs);
    background-color: var(--mantine-color-dark-8);
    border-radius: var(--mantine-radius-xs);
}

.production-planner__power {
    margin-right: var(--mantine-spacing-lg);
}
```

`ProductionPlannerPresenter.Initialize` の `var view = …` の直後に 2 行:

```csharp
            view.AddSection(new Graph.PlanGraphTabView(view.TabContent(ProductionPlannerTab.Graph), _commands, materials, _osCursor));
            view.AddSection(new Graph.PlanPowerFooter(view.GraphFooter));
```

文言（CSV の末尾）:

```csv
ui.productionPlanner.supplied,Supplied {value}/min,Supplied {value}/min,供給 {value}/分,Geliefert {value}/min,공급 {value}/분
ui.productionPlanner.locked,Not unlocked,Not unlocked,未解放,Nicht freigeschaltet,미해금
ui.productionPlanner.surplus,Surplus {value}/min,Surplus {value}/min,余剰 {value}/分,Überschuss {value}/min,잉여 {value}/분
ui.productionPlanner.beltCount,{count} belts,{count} belts,ベルト {count}本,{count} Bänder,벨트 {count}개
ui.productionPlanner.noBelt,No belt unlocked,No belt unlocked,ベルト未解放,Kein Band freigeschaltet,벨트 미해금
ui.productionPlanner.notConverged,The chain loops and could not be solved; numbers are approximate,The chain loops and could not be solved; numbers are approximate,レシピが循環して計算が収まりません（数は途中の値）,Die Kette ist zyklisch und nicht lösbar; Werte sind Näherungen,레시피가 순환해 계산이 수렴하지 않습니다(값은 근사치)
ui.productionPlanner.electricPower,Power {value},Power {value},必要電力 {value},Strom {value},필요 전력 {value}
ui.productionPlanner.gearPower,Gear power {total} ({detail}),Gear power {total} ({detail}),歯車動力 {total}（{detail}）,Zahnradleistung {total} ({detail}),기어 동력 {total} ({detail})
```

`_CompileRequester.cs` の `dummyText` を `PP-2026-12-02-6` に。`component-catalog.md` のノードグラフの行に「`EnableNodeDrag()`（opt-in。箱の押下からのドラッグを箱の移動にし、離すと `IObservable<NodeGraphNodeMove> OnNodeMoved` にツリー座標で流す。境界の広がりは視点で打ち消す）／`NodeGraphContent(nodes, edgeLabels, focus)`（`NodeGraphEdgeLabel(fromKey, toKey, VisualElement)` を線の中点に置く。押下は拾わない）」を足し、使う画面に「production-planner」を足す。

- [x] **Step 7: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^(?!.*\.Calculation\.V8).*(?:NodeGraph|Research|Challenge|PlanGraph|ProductionPlanner|UiThemeImportBundle)"`
Expected: ErrorCount 0 / 全 PASS（研究・チャレンジの既存 L1 が変わらず通ること）

- [x] **Step 8: コミットする**

```bash
git add moorestech_client "Localization/localization.csv" .agents/skills/ref-uitk-design/references/component-catalog.md
git commit -m "生産計画のグラフタブを足し、NodeGraphViewに箱のドラッグと矢印ラベルをopt-inで足す"
```

### Task 7: 合算一覧・ツリー・原料表のタブと「電力も表示」

3 つのタブはどれも「State の純関数で行を組む → Screen の View が行を描く」。行の組み立ては L0 で、描画は L1 で確かめる。

実装時の確認（R9・R17・D18・D21）: `ProductionByproductFlow` で需要に充当した受取量を集計する。合算一覧とグラフの箱は自工程産出に受取を加え、内訳を表示する。ツリーは枝の割当量に応じ、副産物を優先して供給元と原料までたどる。複数の供給元では出力量に比例して配分する。各枝は稼働の取り分を示し、合算台数は機械を持つ工程だけに数える。下の実装例はこの契約の追加前。

**Files:**
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionByproductFlow.cs`（副産物の入る量をグラフ・合算・ツリーで共用）
- Modify: `PlanGraphViewModel.cs`・`PlanGraphBuilder.cs`・`PlanNodeCard.cs`・`ProductionNumberText.cs`（グラフで自工程産出と副産物の受取を表示）
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Tables/MergedListRow.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Tables/MergedListRowsBuilder.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Tables/PlanTreeRow.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Tables/PlanTreeBuilder.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Tables/RawMaterialRow.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Tables/RawMaterialRowsBuilder.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionPowerText.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Tables/ProcessMachineCell.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Tables/MergedListTabView.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Tables/PlanTreeTabView.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Tables/RawMaterialTabView.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Tables/PlanTables.uss`
- Modify: `moorestech_client/Assets/UI Toolkit/GameUi/GameUiTheme.tss`（`PlanTables.uss` の `@import` を 1 行）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/ProductionPlannerPresenter.cs`（区画を 3 つ登録）
- Modify: `Localization/localization.csv`・`_CompileRequester.cs`（`PP-2026-12-02-7`）
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/MergedListRowsBuilderTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/PlanTreeBuilderTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/RawMaterialRowsTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/ProductionPlannerTablesTest.cs`

**Interfaces:**
- Consumes: Task 2 の `ProductionPlanResult`・`ProcessResult`・`PlanEdge`（`Kind == Input` は `From` が材料・`To` が使う側の素材）・`ProcessPower`、Task 5 の `PlanContext`・`IProductionPlannerSection`・`ProductionMaterialPresenter`・`ProductionNumberText`・`MaterialRefResolver`・`IProductionPlannerCommands.SetShowPower/SelectProcess`
- Produces（`Client.Ui.State.ProductionPlanner.ViewModel.Tables`）:
  - `sealed class MergedListRow(ProcessResult process, double receivedByproductPerMinute)`（`MaterialKey Material`・`double ReceivedByproductPerMinute`）・`static class MergedListRowsBuilder { static IReadOnlyList<MergedListRow> Build(ProductionPlanResult result); static int TotalMachines(IReadOnlyList<MergedListRow> rows) }`（目標が先、その後は計算の順。台数の合計は切り上げた台数の和）
  - `sealed class PlanTreeRow(int depth, IReadOnlyList<bool> ancestorHasNext, bool hasNextSibling, MaterialKey material, ProcessResult process, double perMinute, double machineCount, bool isCycle, bool isByproductSource)`（`bool IsByproductSource`）・`static class PlanTreeBuilder`（`MaxRows = 400`、`Build(ProductionPlanResult, IReadOnlyList<PlanTarget>)`・`Build(ProductionPlanResult, IReadOnlyList<PlanTarget>, out bool truncated)`）
  - `sealed class RawMaterialRow(MaterialKey material, ProcessResult process, double perMinute)`・`static class RawMaterialRowsBuilder { static IReadOnlyList<RawMaterialRow> Build(ProductionPlanResult result) }`
  - `static class ProductionPowerText { static UiText Of(ProcessPower power) }`（電気は「N W」、歯車は「トルク N @ R rpm」、無しは空）

- [x] **Step 1: 失敗するテストを書く**

`MergedListRowsBuilderTest.cs`:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class MergedListRowsBuilderTest
    {
        [Test]
        public void 目標が先頭で合計台数は切り上げた台数の和()
        {
            // インゴット 30/分: 炉 2 台・粉砕機 0.5→1 台・採掘機 0.125→1 台
            // Ingot 30/min: 2 furnaces, crusher 0.5→1, miner 0.125→1
            var result = ProductionPlanCalculator.Calculate(OreChain(), Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanProcessSetting>()));
            var rows = MergedListRowsBuilder.Build(result);
            Assert.AreEqual(Ingot, rows[0].Material);
            CollectionAssert.AreEquivalent(new[] { Ingot, Dust, Ore }, rows.Select(r => r.Material));
            Assert.AreEqual(4, MergedListRowsBuilder.TotalMachines(rows));
        }
    }
}
```

`PlanTreeBuilderTest.cs`（L 字の字下げ・使い先ごとの行と台数・循環の打ち切り）:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class PlanTreeBuilderTest
    {
        [Test]
        public void 目標から原料まで字下げでたどる()
        {
            var plan = Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(OreChain(), plan), plan.Targets);
            CollectionAssert.AreEqual(new[] { Ingot, Dust, Ore }, rows.Select(r => r.Material));
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, rows.Select(r => r.Depth));
            Assert.AreEqual(15d, rows[1].PerMinute, 1e-9);
            Assert.AreEqual(0.5d, rows[1].MachineCount, 1e-9);
            Assert.IsFalse(rows[1].HasNextSibling, "一人っ子は └");
        }

        [Test]
        public void 同じ素材を2つの目標が使えば使い先ごとに行を分けその分の台数を出す()
        {
            // 粉 15/分（インゴット用）と粉 30/分（目標）: 粉砕機は合計 1.5 台、インゴット側の行は 0.5 台
            // Dust 15/min for ingot and dust 30/min as a target: 1.5 crushers total, 0.5 on the ingot row
            var plan = Plan(new[] { Target(Ingot, 30), Target(Dust, 30) }, Array.Empty<PlanProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(OreChain(), plan), plan.Targets);
            var dustRows = rows.Where(r => r.Material.Equals(Dust)).ToList();
            Assert.AreEqual(2, dustRows.Count);
            Assert.AreEqual(0.5d, dustRows.Single(r => r.Depth == 1).MachineCount, 1e-9);
            Assert.AreEqual(1.0d, dustRows.Single(r => r.Depth == 0).MachineCount, 1e-9);
        }

        [Test]
        public void 循環はたどりかけた素材で止めて印を付ける()
        {
            var plan = Plan(new[] { Target(Oxygen, 10) }, Array.Empty<PlanProcessSetting>());
            var rows = PlanTreeBuilder.Build(ProductionPlanCalculator.Calculate(TankCycle(), plan), plan.Targets);
            Assert.IsTrue(rows.Any(r => r.IsCycle));
            Assert.LessOrEqual(rows.Count, PlanTreeBuilder.MaxRows);
        }
    }
}
```

`RawMaterialRowsTest.cs`:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class RawMaterialRowsTest
    {
        [Test]
        public void 採掘と供給の素材だけを並べ加工の素材は出さない()
        {
            var supplied = new PlanProcessSetting(Dust, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Supply);
            var plan = Plan(new[] { Target(Ingot, 30) }, new[] { supplied });
            var rows = RawMaterialRowsBuilder.Build(ProductionPlanCalculator.Calculate(OreChain(), plan));
            // 粉を供給にしたので鉱石は計画から外れ、原料は粉だけ
            // Dust is supplied, so ore drops out and dust is the only raw material
            Assert.AreEqual(Dust, rows.Single().Material);
            Assert.IsInstanceOf<SuppliedProcess>(rows.Single().Process.Process);
            Assert.AreEqual(15d, rows.Single().PerMinute, 1e-9);
        }

        [Test]
        public void 採掘機で取る素材は取り方つきで出る()
        {
            var plan = Plan(new[] { Target(Ingot, 30) }, Array.Empty<PlanProcessSetting>());
            var rows = RawMaterialRowsBuilder.Build(ProductionPlanCalculator.Calculate(OreChain(), plan));
            Assert.AreEqual(Ore, rows.Single().Material);
            Assert.IsInstanceOf<SourceProcess>(rows.Single().Process.Process);
            Assert.AreEqual(7.5d, rows.Single().PerMinute, 1e-9);
        }
    }
}
```

`ProductionPlannerTablesTest.cs`（L1。台数と素材名が大きい字・毎分は小さい字・機械はアイコンだけ・電力の列は切り替えたときだけ・合計台数）:

```csharp
using System.Linq;
using Client.Tests.Ui.TestDoubles;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Tables;
using Client.Ui.State.ProductionPlanner;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Kit = Client.Tests.Ui.Screens.ProductionPlanner.ProductionPlannerScreenTestKit;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    public class ProductionPlannerTablesTest : ScreenTestHost
    {
        private Texture2D _texture;
        private RecordingProductionPlannerCommands _commands;
        private ProductionPlannerView _view;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            var materials = new ProductionMaterialPresenter(Kit.LoadMasterAndContent(_texture));
            var cursor = new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f));
            _commands = new RecordingProductionPlannerCommands();
            _view = new ProductionPlannerView(_commands, materials, cursor);
            _view.AddSection(new MergedListTabView(_view.TabContent(ProductionPlannerTab.MergedList), _commands, materials));
            _view.AddSection(new PlanTreeTabView(_view.TabContent(ProductionPlannerTab.Tree), _commands, materials));
            _view.AddSection(new RawMaterialTabView(_view.TabContent(ProductionPlannerTab.RawTable), materials));
            _view.SetShown(true);
            UiLayerStack.Build(rootVisualElement).GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(_view);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_texture);
        }

        [Test]
        public void 合算一覧は台数と素材名を大きく毎分を小さく機械はアイコンだけ()
        {
            Render(ProductionPlannerTab.MergedList, false);
            var row = _view.Query(className: "plan-table__row").First();
            var count = row.Q<Label>(className: "plan-table__count");
            var name = row.Q<Label>(className: "plan-table__name");
            var perMinute = row.Q<Label>(className: "plan-table__per-minute");
            Assert.Greater(count.resolvedStyle.fontSize, perMinute.resolvedStyle.fontSize);
            Assert.Greater(name.resolvedStyle.fontSize, perMinute.resolvedStyle.fontSize);
            Assert.IsNull(row.Q<Label>(className: "plan-table__machine-name"), "機械名の字は出さない");
            Assert.IsNotNull(row.Q(className: "plan-table__machine-icon"));
            Assert.IsTrue(_view.Q<Label>("production-planner-merged-total").text.Contains("4"));
        }

        [Test]
        public void 電力の列は電力も表示のときだけ出て押すとコマンドへ渡る()
        {
            Render(ProductionPlannerTab.MergedList, false);
            Assert.AreEqual(0, _view.Query(className: "plan-table__power").ToList().Count(e => e.resolvedStyle.display == DisplayStyle.Flex));
            Render(ProductionPlannerTab.MergedList, true);
            Assert.Greater(_view.Query(className: "plan-table__power").ToList().Count(e => e.resolvedStyle.display == DisplayStyle.Flex), 0);

            simulate.Click(_view.Q("production-planner-show-power").worldBound.center);
            simulate.FrameUpdate();
            CollectionAssert.Contains(_commands.Issued.ToList(), "setShowPower:False");
        }

        [Test]
        public void ツリーは字下げの深さで左の余白が増える()
        {
            Render(ProductionPlannerTab.Tree, false);
            var rows = _view.Query(className: "plan-tree__row").ToList();
            Assert.AreEqual(3, rows.Count);
            Assert.Less(rows[0].Q(className: "plan-tree__item").worldBound.x, rows[2].Q(className: "plan-tree__item").worldBound.x);
        }

        [Test]
        public void 原料表は採掘の素材だけを出す()
        {
            Render(ProductionPlannerTab.RawTable, false);
            Assert.AreEqual(1, _view.Query(className: "plan-raw__row").ToList().Count);
        }

        private void Render(ProductionPlannerTab tab, bool showPower)
        {
            _view.Render(Kit.OreChainPlan(tab, showPower));
            simulate.FrameUpdate();
            simulate.FrameUpdate();
        }
    }
}
```

`FormButton` の押し方は `FormButtonTest` と同じ（`simulate.Click(button.worldBound.center)`）。

- [x] **Step 2: テストが失敗することを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `MergedListRowsBuilder` などが無いコンパイルエラー

- [x] **Step 3: 行の組み立てを書く**

`MergedListRow.cs`:

```csharp
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    public sealed class MergedListRow
    {
        public ProcessResult Process { get; }
        public MaterialKey Material => Process.Process.Material;

        public MergedListRow(ProcessResult process)
        {
            Process = process;
        }
    }
}
```

`MergedListRowsBuilder.cs`:

```csharp
using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    /// <summary>
    /// 合算一覧の行（素材ごとに 1 行。目標が先）
    /// Rows of the merged list (one per material, targets first)
    /// </summary>
    public static class MergedListRowsBuilder
    {
        public static IReadOnlyList<MergedListRow> Build(ProductionPlanResult result)
        {
            // OrderBy は安定ソートなので、目標の中・目標以外の中は計算の順を保つ
            // OrderBy is stable, so the calculation order is kept within targets and non-targets
            return result.Processes.OrderBy(p => p.IsTarget ? 0 : 1).Select(p => new MergedListRow(p)).ToList();
        }

        public static int TotalMachines(IReadOnlyList<MergedListRow> rows) => rows.Sum(r => r.Process.MachineCountCeiling);
    }
}
```

`PlanTreeRow.cs`:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    /// <summary>
    /// ツリーの 1 行（使い先 1 つ分の素材と台数。L 字の線を引くための兄弟の有無）
    /// One tree row (a material for one consumer with its share of machines, plus sibling flags for L-lines)
    /// </summary>
    public sealed class PlanTreeRow
    {
        public int Depth { get; }
        public IReadOnlyList<bool> AncestorHasNext { get; }
        public bool HasNextSibling { get; }
        public MaterialKey Material { get; }
        public ProcessResult Process { get; }
        public double PerMinute { get; }
        public double MachineCount { get; }
        public bool IsCycle { get; }

        public PlanTreeRow(int depth, IReadOnlyList<bool> ancestorHasNext, bool hasNextSibling, MaterialKey material, ProcessResult process, double perMinute, double machineCount, bool isCycle)
        {
            Depth = depth;
            AncestorHasNext = ancestorHasNext;
            HasNextSibling = hasNextSibling;
            Material = material;
            Process = process;
            PerMinute = perMinute;
            MachineCount = machineCount;
            IsCycle = isCycle;
        }
    }
}
```

`PlanTreeBuilder.cs`（使い先の取り分 = その使い先へ流れる毎分 ÷ その工程の総生産。子の流れは入力の矢印の毎分 × 親の取り分）:

```csharp
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    /// <summary>
    /// 目標から原料までの L 字ツリーの行（同じ素材も使い先ごとに別の行）
    /// Rows of the L-shaped tree from targets to raw materials (one row per consumer even for the same material)
    /// </summary>
    public static class PlanTreeBuilder
    {
        public const int MaxRows = 400;

        public static IReadOnlyList<PlanTreeRow> Build(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets)
        {
            var rows = new List<PlanTreeRow>();
            var path = new HashSet<MaterialKey>();
            var truncated = false;
            for (var i = 0; i < targets.Count; i++)
            {
                AddRow(MaterialKey.Item(targets[i].ItemGuid), targets[i].PerMinute, 0, new List<bool>(), i < targets.Count - 1);
            }
            return rows;

            #region Internal

            void AddRow(MaterialKey material, double perMinute, int depth, List<bool> ancestorHasNext, bool hasNext)
            {
                // 行数の上限で打ち切る（巨大な木で画面が固まらないように）。開発者へ知らせる
                // Stop at the row cap (so a huge tree cannot freeze the screen) and tell developers
                if (MaxRows <= rows.Count)
                {
                    if (!truncated) Debug.LogWarning($"[ProductionPlanner] tree truncated at {MaxRows} rows");
                    truncated = true;
                    return;
                }
                if (!result.TryGetProcess(material, out var process)) return;

                // 取り分 = この使い先の毎分 ÷ その工程の総生産
                // Share = this consumer's per-minute ÷ the process's total output
                var share = 0d < process.ProducedPerMinute ? perMinute / process.ProducedPerMinute : 0d;
                var isCycle = path.Contains(material);
                rows.Add(new PlanTreeRow(depth, ancestorHasNext.ToList(), hasNext, material, process, perMinute, process.MachineCount * share, isCycle));
                if (isCycle) return;

                // 子は、この素材へ入る入力の矢印の出どころ
                // Children are the sources of input arrows entering this material
                var inputs = result.Edges.Where(e => e.Kind == PlanEdgeKind.Input && e.To.Equals(material)).ToList();
                path.Add(material);
                var childAncestors = ancestorHasNext.Append(hasNext).ToList();
                for (var i = 0; i < inputs.Count; i++) AddRow(inputs[i].From, inputs[i].PerMinute * share, depth + 1, childAncestors, i < inputs.Count - 1);
                path.Remove(material);
            }

            #endregion
        }
    }
}
```

警告は最初に打ち切った 1 回だけ出す（`truncated`）。

`RawMaterialRow.cs`:

```csharp
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    public sealed class RawMaterialRow
    {
        public MaterialKey Material { get; }
        public ProcessResult Process { get; }
        public double PerMinute { get; }

        public RawMaterialRow(MaterialKey material, ProcessResult process, double perMinute)
        {
            Material = material;
            Process = process;
            PerMinute = perMinute;
        }
    }
}
```

`RawMaterialRowsBuilder.cs`:

```csharp
using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    /// <summary>
    /// 原料表の行（採掘・液体源・供給・未解放の素材）
    /// Raw-material rows (mined, pumped, supplied or locked materials)
    /// </summary>
    public static class RawMaterialRowsBuilder
    {
        public static IReadOnlyList<RawMaterialRow> Build(ProductionPlanResult result)
        {
            // 未解放は作られないので、必要量（需要）を出す
            // Locked materials are never produced, so show the demand instead
            return result.Processes
                .Where(p => p.Process is SourceProcess || p.Process is SuppliedProcess || p.Process is LockedProcess)
                .Select(p => new RawMaterialRow(p.Process.Material, p, p.Process is LockedProcess ? p.DemandPerMinute : p.ProducedPerMinute))
                .ToList();
        }
    }
}
```

`ProductionPowerText.cs`:

```csharp
using System.Globalization;
using Client.Localization;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 工程の動力の文言（電気は W、歯車はトルクと回転数）
    /// Process power text (W for electric, torque and rpm for gears)
    /// </summary>
    public static class ProductionPowerText
    {
        public static UiText Of(ProcessPower power)
        {
            if (0d < power.ElectricWatts) return new UiText(LocalizationKeys.Ui.ProductionPlanner.PowerWatts, new[] { new LocalizationTextParam("value", ProductionNumberText.Decimal(power.ElectricWatts)) });
            if (0d < power.GearTorque)
            {
                var parameters = new[] { new LocalizationTextParam("torque", ProductionNumberText.Decimal(power.GearTorque)), new LocalizationTextParam("rpm", power.GearRpm.ToString(CultureInfo.InvariantCulture)) };
                return new UiText(LocalizationKeys.Ui.ProductionPlanner.PowerGear, parameters);
            }
            return UiText.Empty;
        }
    }
}
```

- [x] **Step 4: タブを描く**

`ProcessMachineCell.cs`（機械のアイコンと台数。供給・未解放は文言。3 つのタブで共用）:

```csharp
using Client.Localization;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Tables
{
    /// <summary>
    /// 表の「機械のアイコン＋台数」の欄（機械名の字は出さない）
    /// Table cell with the machine icon and count (no machine name text)
    /// </summary>
    public static class ProcessMachineCell
    {
        public static VisualElement Create(ProcessResult process, double machineCount, ProductionMaterialPresenter materials)
        {
            var cell = new VisualElement();
            cell.AddToClassList("plan-table__machine");
            if (!ProcessMachineMath.TryGetMachine(process.Process, out var machine))
            {
                // 供給・未解放は機械が無いので文言だけ
                // Supplied and locked have no machine, so only a label
                var key = process.Process is SuppliedProcess ? LocalizationKeys.Ui.ProductionPlanner.SuppliedShort : LocalizationKeys.Ui.ProductionPlanner.Locked;
                cell.Add(Label(new UiText(key), "plan-table__count"));
                return cell;
            }
            var icon = new GameIcon();
            icon.AddToClassList("plan-table__machine-icon");
            icon.SetIcon(materials.MachineIcon(machine), GameIconFallback.IdText);
            cell.Add(icon);
            cell.Add(Label(ProductionNumberText.MachineCount(machineCount, ProcessMachineMath.Ceiling(machineCount)), "plan-table__count"));
            return cell;
        }

        // 素材のアイコンと名前（大）。3 つのタブで共用
        // Material icon and name (large), shared by the three tabs
        public static VisualElement MaterialCell(MaterialKey material, ProductionMaterialPresenter materials)
        {
            var cell = new VisualElement();
            cell.AddToClassList("plan-table__material");
            var display = MaterialRefResolver.Resolve(material);
            if (materials.TryIcon(display, out var icon))
            {
                var iconElement = new GameIcon();
                iconElement.AddToClassList("plan-table__material-icon");
                iconElement.SetIcon(icon, GameIconFallback.IdText);
                cell.Add(iconElement);
            }
            cell.Add(Label(materials.Name(display), "plan-table__name"));
            return cell;
        }

        public static LocalizedLabel Label(UiText text, string className)
        {
            var label = new LocalizedLabel(text);
            label.AddToClassList(className);
            return label;
        }
    }
}
```

（`using Client.Game.InGame.ProductionPlan.Model;` を足す。ツリーの行は使い先の取り分の台数なので、切り上げはここで計算する。`ProcessResult.MachineCountCeiling` と同じ式。）

`MergedListTabView.cs`:

```csharp
using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Layout;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using Client.Ui.State.Text;
using Client.Localization;
using Mooresmaster.Localization.Generated;
using UniRx;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Tables
{
    /// <summary>
    /// 合算一覧タブ（素材ごと 1 行・右上の「電力も表示」・末尾に合計台数）
    /// Merged list tab (one row per material, "show power" at the top right, total machines at the end)
    /// </summary>
    public sealed class MergedListTabView : IProductionPlannerSection
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly FormButton _showPower;
        private readonly GameScrollView _rows;
        private readonly Client.Ui.Foundation.Text.LocalizedLabel _total;
        private bool _showPowerValue;

        public MergedListTabView(VisualElement host, IProductionPlannerCommands commands, ProductionMaterialPresenter materials)
        {
            _commands = commands;
            _materials = materials;
            var header = new VisualElement();
            header.AddToClassList("plan-table__header");
            _showPower = new FormButton("production-planner-show-power", new UiText(LocalizationKeys.Ui.ProductionPlanner.ShowPower), FormButtonVariant.Subtle);
            _showPower.OnClicked.Subscribe(_ => _commands.SetShowPower(!_showPowerValue));
            header.Add(_showPower);
            host.Add(header);
            _rows = new GameScrollView("production-planner-merged-rows", GameScrollAxis.Vertical);
            _rows.AddToClassList("plan-table__rows");
            host.Add(_rows);
            _total = ProcessMachineCell.Label(UiText.Empty, "plan-table__total");
            _total.name = "production-planner-merged-total";
            host.Add(_total);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            // silent-ok: 見えていないタブは描かない / タブを切り替えた Render で描く
            if (tab != ProductionPlannerTab.MergedList) return;
            _showPowerValue = context.ShowPower;
            _showPower.SetVariant(context.ShowPower ? FormButtonVariant.Filled : FormButtonVariant.Subtle);

            // 素材ごとの行: 素材のアイコンと名前（大）・機械のアイコンと台数（大）・毎分（小）・電力（切替）
            // Per-material rows: material icon and name (large), machine icon and count (large), per minute (small), power (toggle)
            var rows = MergedListRowsBuilder.Build(context.Result);
            _rows.contentContainer.Clear();
            foreach (var row in rows)
            {
                var element = new VisualElement();
                element.AddToClassList("plan-table__row");
                var material = row.Material;
                element.RegisterCallback<ClickEvent>(_ => _commands.SelectProcess(material));
                element.Add(ProcessMachineCell.MaterialCell(material, _materials));
                element.Add(ProcessMachineCell.Create(row.Process, row.Process.MachineCount, _materials));
                element.Add(ProcessMachineCell.Label(ProductionNumberText.PerMinute(row.Process.ProducedPerMinute), "plan-table__per-minute"));
                var power = ProcessMachineCell.Label(ProductionPowerText.Of(row.Process.Power), "plan-table__power");
                UiDisplay.SetShown(power, context.ShowPower);
                element.Add(power);
                _rows.contentContainer.Add(element);
            }
            _total.SetText(new UiText(LocalizationKeys.Ui.ProductionPlanner.TotalMachines, new[] { new LocalizationTextParam("count", MergedListRowsBuilder.TotalMachines(rows).ToString()) }));
        }
    }
}
```

行の押下は `ClickEvent`（行は表の行で、ボタンの見た目を持たない。前例 `Client.Ui/Screens/BlockInventory/Machine/RecipeSelection/MachineRecipeSelectionRowView.cs`）。

`PlanTreeTabView.cs`（L 字は字で引く。「│ 」「├ 」「└ 」を等幅でない字でも揃うように 1 段ごとに固定幅の箱へ入れる）:

```csharp
using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Tables
{
    /// <summary>
    /// ツリータブ（L 字の線と字下げ。行は使い先ごと）
    /// Tree tab (L-lines and indentation; one row per consumer)
    /// </summary>
    public sealed class PlanTreeTabView : IProductionPlannerSection
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly GameScrollView _rows;

        public PlanTreeTabView(VisualElement host, IProductionPlannerCommands commands, ProductionMaterialPresenter materials)
        {
            _commands = commands;
            _materials = materials;
            _rows = new GameScrollView("production-planner-tree-rows", GameScrollAxis.Vertical);
            _rows.AddToClassList("plan-table__rows");
            host.Add(_rows);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            // silent-ok: 見えていないタブは描かない / タブを切り替えた Render で描く
            if (tab != ProductionPlannerTab.Tree) return;
            _rows.contentContainer.Clear();
            foreach (var row in PlanTreeBuilder.Build(context.Result, context.Plan.Targets)) _rows.contentContainer.Add(CreateRow(row));

            #region Internal

            VisualElement CreateRow(PlanTreeRow row)
            {
                var element = new VisualElement();
                element.AddToClassList("plan-tree__row");
                var material = row.Material;
                element.RegisterCallback<ClickEvent>(_ => _commands.SelectProcess(material));

                // 祖先ごとの縦線と、自分の枝（├ か └）
                // A vertical line per ancestor, then this row's branch (├ or └)
                foreach (var ancestorHasNext in row.AncestorHasNext) element.Add(Guide(ancestorHasNext ? "│" : string.Empty));
                if (0 < row.Depth) element.Add(Guide(row.HasNextSibling ? "├" : "└"));

                var item = new VisualElement();
                item.AddToClassList("plan-tree__item");
                item.Add(ProcessMachineCell.MaterialCell(row.Material, _materials));
                item.Add(ProcessMachineCell.Create(row.Process, row.MachineCount, _materials));
                item.Add(ProcessMachineCell.Label(ProductionNumberText.PerMinute(row.PerMinute), "plan-table__per-minute"));
                if (row.IsCycle) item.Add(ProcessMachineCell.Label(new UiText(LocalizationKeys.Ui.ProductionPlanner.Cycle), "plan-table__per-minute"));
                element.Add(item);
                return element;
            }

            VisualElement Guide(string glyph)
            {
                var guide = new Label(glyph);
                guide.AddToClassList("plan-tree__guide");
                return guide;
            }

            #endregion
        }
    }
}
```

目標の行（深さ 0）は枝の字を出さない。`AncestorHasNext` は深さ 0 の行で空、深さ 1 の行で目標の行の「次の目標があるか」1 つ。`Label` に生の字を入れるのは罫線の字で、訳す文言ではない（`LocalizedLabel` を使わない理由）。

`RawMaterialTabView.cs`:

```csharp
using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Tables
{
    /// <summary>
    /// 原料表タブ（原料・毎分・取り方）
    /// Raw-material tab (material, per minute, how it is obtained)
    /// </summary>
    public sealed class RawMaterialTabView : IProductionPlannerSection
    {
        private readonly ProductionMaterialPresenter _materials;
        private readonly GameScrollView _rows;

        public RawMaterialTabView(VisualElement host, ProductionMaterialPresenter materials)
        {
            _materials = materials;
            _rows = new GameScrollView("production-planner-raw-rows", GameScrollAxis.Vertical);
            _rows.AddToClassList("plan-table__rows");
            host.Add(_rows);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            // silent-ok: 見えていないタブは描かない / タブを切り替えた Render で描く
            if (tab != ProductionPlannerTab.RawTable) return;
            _rows.contentContainer.Clear();
            foreach (var row in RawMaterialRowsBuilder.Build(context.Result))
            {
                var element = new VisualElement();
                element.AddToClassList("plan-raw__row");
                element.AddToClassList("plan-table__row");
                element.Add(ProcessMachineCell.MaterialCell(row.Material, _materials));
                element.Add(ProcessMachineCell.Label(ProductionNumberText.PerMinute(row.PerMinute), "plan-table__per-minute"));
                element.Add(ProcessMachineCell.Create(row.Process, row.Process.MachineCount, _materials));
                _rows.contentContainer.Add(element);
            }
        }
    }
}
```


`PlanTables.uss`:

```css
/* 表の行: 台数と素材名を大きく、毎分は小さく */
/* Table rows: count and material name large, per minute small */
.plan-table__header {
    flex-direction: row;
    justify-content: flex-end;
    flex-shrink: 0;
}

.plan-table__rows {
    flex-grow: 1;
}

.plan-table__row,
.plan-tree__row {
    flex-direction: row;
    align-items: center;
    padding: var(--mantine-spacing-xs) 0;
    border-bottom-width: 1px;
    border-bottom-color: var(--mantine-color-default-border);
}

.plan-table__material,
.plan-table__machine,
.plan-tree__item {
    flex-direction: row;
    align-items: center;
}

.plan-table__material {
    width: 40%;
}

.plan-table__machine {
    width: 25%;
}

.plan-table__material-icon,
.plan-table__machine-icon {
    width: 28px;
    height: 28px;
    margin-right: var(--mantine-spacing-xs);
}

.plan-table__name,
.plan-table__count {
    font-size: var(--mantine-font-size-lg);
    -unity-font-style: bold;
}

.plan-table__per-minute,
.plan-table__power {
    font-size: var(--mantine-font-size-xs);
    color: var(--mantine-color-dimmed);
    margin-left: var(--mantine-spacing-sm);
}

.plan-table__total {
    flex-shrink: 0;
    font-size: var(--mantine-font-size-lg);
    -unity-font-style: bold;
    -unity-text-align: middle-right;
    margin-top: var(--mantine-spacing-sm);
}

.plan-tree__guide {
    width: 20px;
    color: var(--mantine-color-dimmed);
    -unity-text-align: middle-center;
}

.plan-tree__item > .plan-table__machine,
.plan-tree__item > .plan-table__material {
    width: auto;
    margin-left: var(--mantine-spacing-md);
}
```

`ProductionPlannerPresenter.Initialize` に 3 行:

```csharp
            view.AddSection(new Tables.MergedListTabView(view.TabContent(ProductionPlannerTab.MergedList), _commands, materials));
            view.AddSection(new Tables.PlanTreeTabView(view.TabContent(ProductionPlannerTab.Tree), _commands, materials));
            view.AddSection(new Tables.RawMaterialTabView(view.TabContent(ProductionPlannerTab.RawTable), materials));
```

文言（CSV の末尾）:

```csv
ui.productionPlanner.showPower,Show power,Show power,電力も表示,Strom anzeigen,전력 표시
ui.productionPlanner.totalMachines,Total {count} machines,Total {count} machines,合計 {count}台,Gesamt {count} Maschinen,합계 {count}대
ui.productionPlanner.suppliedShort,Supplied,Supplied,供給,Geliefert,공급
ui.productionPlanner.cycle,(loops back),(loops back),（循環）,(Zyklus),(순환)
ui.productionPlanner.powerWatts,{value} W,{value} W,{value} W,{value} W,{value} W
ui.productionPlanner.powerGear,Torque {torque} @ {rpm} rpm,Torque {torque} @ {rpm} rpm,トルク {torque} @ {rpm} rpm,Drehmoment {torque} @ {rpm} U/min,토크 {torque} @ {rpm} rpm
```

`_CompileRequester.cs` の `dummyText` を `PP-2026-12-02-7` に。

- [x] **Step 5: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^(?!.*\.Calculation\.V8).*(?:MergedListRowsBuilder|PlanTreeBuilder|RawMaterialRows|ProductionPlannerTables|ProductionPlanner|UiThemeImportBundle)"`
Expected: ErrorCount 0 / 全 PASS

- [x] **Step 6: コミットする**

```bash
git add moorestech_client "Localization/localization.csv"
git commit -m "生産計画の合算一覧・ツリー・原料表タブと「電力も表示」を足す"
```

### Task 8: 右の列（目標・ベルトの種類・押した工程の設定〈候補・モジュール・ここで止める〉）

Task 2 の確定契約: `ProcessMachineMath.RunRateFor` の毎分量は、同じ素材の再投入を引いた正味量。現在の工程が自己投入するレシピの場合、候補台数は公称の `ProducedPerMinute` から現在の同素材の再投入分を引いて比較する。自己投入レシピの現在候補でもグラフの台数と一致することを確かめる。テストの編集送信口は Task 4 の `Create`／`Update`／`Delete` を使う。

**Files:**
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Side/ProcessSettingsViewModel.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Side/ProcessSettingsBuilder.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Side/BeltChoiceRowsBuilder.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Side/ModuleSlotCycle.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Side/TargetPickerRowsBuilder.cs`（画面の中の品目一覧の行。裁定「画面の中で品目を選ぶ」）
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Side/TargetListSection.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Side/TargetPickerPanel.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Side/BeltChoiceSection.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Side/ProcessSettingsSection.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Side/ProcessCandidateButton.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Side/PlanSide.uss`
- Modify: `moorestech_client/Assets/UI Toolkit/GameUi/GameUiTheme.tss`（`PlanSide.uss` の `@import` を 1 行）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/ProductionPlannerPresenter.cs`（区画を 3 つ登録）
- Modify: `Localization/localization.csv`・`_CompileRequester.cs`（`PP-2026-12-02-8`）
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/ProcessSettingsBuilderTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/ModuleSlotCycleTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/TargetPickerRowsBuilderTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlannerCommandsTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/ProductionPlannerSideColumnTest.cs`

**Interfaces:**
- Consumes: Task 2 の `ProcessResolver.ListCandidates`・`ProcessResolver.Resolve`・`ResolvedProcess.SameChoiceAs`・`ProcessTable`、Task 5 の `PlanContext`・`IProductionPlannerCommands`・`ProductionPlannerCommands`・`ProductionPlanWireWriter.ToWire`（テストで store に計画を入れる）
- Produces（`Client.Ui.State.ProductionPlanner.ViewModel.Side`）:
  - `sealed class ProcessCandidateRow(ResolvedProcess candidate, bool isSelected, bool isAutoPick, double machineCount, IReadOnlyList<Guid> fittedModules)`（`IsSelected` は手動でこの候補に固定しているとき。自動のときはどの候補も false で、「自動」の行が選ばれる。`IsAutoPick` は `ProcessResolver.ResolveAuto` と同じ選択の印〈循環する候補は先頭でも付かない〉。`MachineCount` はグラフの箱と同じ `ProcessMachineMath` の式で、その候補の機械に収めたモジュールを掛けた台数。`FittedModules` はその候補を選んだときに送るモジュールの列）
  - `sealed class ProcessSettingsViewModel(MaterialKey material, ProcessResult current, bool isAuto, IReadOnlyList<ProcessCandidateRow> candidates, ProcessEndpoint endpoint, int moduleSlotCount, bool allowQualityModule, IReadOnlyList<Guid> moduleItemGuids, IReadOnlyList<Guid> autoFittedModules)`（`ModuleSlotCount` はサーバーの上限 `ProductionPlanValidator.MaxModulesPerProcess` で頭打ち。`AutoFittedModules` は「自動」を押したときに送る列）
  - `static class ProcessSettingsBuilder { static bool TryBuild(PlanContext context, out ProcessSettingsViewModel settings) }`（工程を押していない・計画から消えた工程なら false）
  - `sealed class BeltChoiceRow(BeltChoiceKind kind, Guid blockGuid, bool isSelected)`・`enum BeltChoiceKind { Auto, AutoNoBelt, Unlocked, LockedFixed }`（「自動でベルトあり／無し」は種別で分け、null で表さない。`AutoNoBelt` の行は `BlockGuid` を読まない）・`static class BeltChoiceRowsBuilder { static IReadOnlyList<BeltChoiceRow> Build(PlanContext context) }`（先頭が「自動」、続いて解放済みのベルト。計画に固定したベルトが未解放に戻っていれば、その行を `LockedFixed` で選ばれた印つきに出す＝表示と計画が一致する）
  - `static class ModuleSlotCycle { static IReadOnlyList<Guid> Next(IReadOnlyList<Guid> current, int slotIndex, int slotCount, bool allowQualityModule, IReadOnlyList<ProductionModule> modules) }`（その枠を「空→モジュール 1→…→空」と 1 つ送る。品質を受けない機械では品質モジュールを飛ばす。全部空なら空の列＝既定）
  - `sealed class TargetPickerRow(Guid itemGuid, ItemId itemId)`・`static class TargetPickerRowsBuilder { static IReadOnlyList<TargetPickerRow> Build(PlanContext context, string query) }`（マスタの並び順で、`ProductionCatalog.CanBeTarget` を満たし、まだ目標でなく、名前に検索語を含む〈大文字小文字を区別しない〉品目）

- [x] **Step 1: 失敗するテストを書く**

`ProcessSettingsBuilderTest.cs`（候補は「自動」の順位どおりで、先頭に自動で選ばれる印・各候補での台数。「自動」は候補とは別の行で、先頭の候補を押すと手動でそれに固定できる）:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class ProcessSettingsBuilderTest
    {
        [Test]
        public void 候補は自動の順で並び先頭に印があり各候補での台数を出す()
        {
            var context = Context(Array.Empty<PlanProcessSetting>(), true);
            Assert.IsTrue(ProcessSettingsBuilder.TryBuild(context, out var settings));
            Assert.IsTrue(settings.IsAuto);
            // 新しい炉の速いレシピ（3 秒）→ 遅いレシピ（6 秒）→ 古い炉（8 秒）
            // New furnace fast (3 s) → slow (6 s) → old furnace (8 s)
            var recipes = settings.Candidates.Select(c => ((RecipeProcess)c.Candidate).Recipe.RecipeGuid).ToArray();
            CollectionAssert.AreEqual(new[] { NewSmeltFastRecipe, NewSmeltRecipe, SmeltRecipe }, recipes);
            Assert.IsTrue(settings.Candidates[0].IsAutoPick);
            Assert.IsFalse(settings.Candidates.Any(c => c.IsSelected), "自動のときは「自動」の行が選ばれ、候補はどれも選ばれていない");
            // インゴット 30/分: 速いレシピは 1 台 40/分 → 0.75 台、古い炉は 15/分 → 2 台
            // Ingot 30/min: fast recipe makes 40/min per machine → 0.75; old furnace 15/min → 2
            Assert.AreEqual(0.75d, settings.Candidates[0].MachineCount, 1e-9);
            Assert.AreEqual(2d, settings.Candidates[2].MachineCount, 1e-9);
            Assert.AreEqual(2, settings.ModuleSlotCount);
        }

        [Test]
        public void 手動で選んだ候補に印が付き自動ではない()
        {
            var manual = new PlanProcessSetting(Ingot, new ManualRecipeChoice(SmeltRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            Assert.IsTrue(ProcessSettingsBuilder.TryBuild(Context(new[] { manual }, true), out var settings));
            Assert.IsFalse(settings.IsAuto);
            Assert.AreEqual(SmeltRecipe, ((RecipeProcess)settings.Candidates.Single(c => c.IsSelected).Candidate).Recipe.RecipeGuid);
        }

        [Test]
        public void 先頭の候補も手動で固定でき自動とは区別される()
        {
            var manual = new PlanProcessSetting(Ingot, new ManualRecipeChoice(NewSmeltFastRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            Assert.IsTrue(ProcessSettingsBuilder.TryBuild(Context(new[] { manual }, true), out var settings));
            Assert.IsFalse(settings.IsAuto);
            Assert.IsTrue(settings.Candidates[0].IsSelected);
        }

        [Test]
        public void 工程を押していなければ作らない()
        {
            Assert.IsFalse(ProcessSettingsBuilder.TryBuild(Context(Array.Empty<PlanProcessSetting>(), false), out _));
        }

        [Test]
        public void 循環する先頭の候補には自動の印を付けず自動が選ぶ候補に付ける()
        {
            // 再生レシピは順位で先頭に並ぶが、自動では採らない（裁定「ループに陥るなら採用しない」）
            // The regen recipe ranks first but auto never takes it (ruling "do not adopt it if it loops")
            var catalog = RegenCycle();
            var plan = Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanProcessSetting>());
            var context = new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, true, Ingot, false);
            Assert.IsTrue(ProcessSettingsBuilder.TryBuild(context, out var settings));
            Assert.IsFalse(settings.Candidates[0].IsAutoPick);
            Assert.AreEqual(SmeltRecipe, ((RecipeProcess)settings.Candidates.Single(c => c.IsAutoPick).Candidate).Recipe.RecipeGuid);
        }

        [Test]
        public void 今の候補の台数はグラフの箱の台数と同じ()
        {
            // 同じ ProcessMachineMath の式を通すので、モジュールの倍率を含めて一致する（裁定「5件とも直す」の⑤）
            // Both go through ProcessMachineMath, so they agree including module multipliers (ruling item 5)
            Assert.IsTrue(ProcessSettingsBuilder.TryBuild(Context(Array.Empty<PlanProcessSetting>(), true), out var settings));
            Assert.AreEqual(settings.Current.MachineCount, settings.Candidates.Single(c => c.IsAutoPick).MachineCount, 1e-9);
        }

        private static PlanContext Context(PlanProcessSetting[] processes, bool selectIngot)
        {
            var catalog = OreChainWithNewFurnace();
            var plan = Plan(new[] { Target(Ingot, 30) }, processes);
            return new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, selectIngot, Ingot, false);
        }
    }
}
```

`ModuleSlotCycleTest.cs`（モジュールは forUnitTest のマスタの実物。品質を見分けるのに `ModuleMasterElement.EffectAxis` が要る）:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class ModuleSlotCycleTest
    {
        private ProductionModule _speed;
        private ProductionModule _quality;

        [SetUp]
        public void LoadModules()
        {
            // forUnitTest の items.json の modules 節（速度 …0001・品質 …0005）
            // Modules from forUnitTest items.json (speed …0001, quality …0005)
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _speed = ModuleNamed("TestSpeedModule");
            _quality = ModuleNamed("TestQualityModule");
        }

        [Test]
        public void 枠は空からモジュールの順に送り全部空に戻ったら既定の空の列にする()
        {
            var modules = new[] { _speed, _quality };
            var slots = ModuleSlotCycle.Next(Array.Empty<Guid>(), 1, 2, true, modules);
            CollectionAssert.AreEqual(new[] { Guid.Empty, _speed.ItemGuid }, slots);
            slots = ModuleSlotCycle.Next(slots, 1, 2, true, modules);
            CollectionAssert.AreEqual(new[] { Guid.Empty, _quality.ItemGuid }, slots);
            slots = ModuleSlotCycle.Next(slots, 1, 2, true, modules);
            CollectionAssert.IsEmpty(slots, "全部空に戻ったら既定（空の列）");
        }

        [Test]
        public void 品質を受けない機械では品質モジュールを飛ばす()
        {
            var slots = ModuleSlotCycle.Next(new[] { _speed.ItemGuid }, 0, 1, false, new[] { _speed, _quality });
            CollectionAssert.IsEmpty(slots, "速度の次の品質を飛ばして空へ戻る");
        }

        private static ProductionModule ModuleNamed(string name)
        {
            var master = MasterHolder.ItemMaster.Items.Modules.Single(m => m.Name == name);
            return new ProductionModule(master.ItemGuid, MasterHolder.ItemMaster.GetItemId(master.ItemGuid), master);
        }
    }
}
```

保存する形は「枠の数だけの Guid の列。空の枠は `Guid.Empty`。全部空なら空の列（既定）」。計算側の `ProcessModifiers.From` は空の枠を飛ばす（Task 2）。サーバーの `ProductionPlanValidator` はモジュールに限り `Guid.Empty` を通す（Task 3 の `IsGuidOrEmptySlot`。ほかの Guid は Empty を拒む）。

`ProductionPlannerCommandsTest.cs`（R7: 候補を選ぶと手動、自動を選ぶと設定が消える。終点の切り替え。0 以下の毎分は送らない）:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.Screens;
using Client.Tests.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Commands;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    public class ProductionPlannerCommandsTest : ScreenTestHost
    {
        private FakeProductionPlanEditSender _sender;
        private ProductionPlannerCommands _commands;
        private ProductionPlanSnapshot _plan;

        [SetUp]
        public void SetUp()
        {
            _plan = ProductionCatalogFixture.Plan(new[] { ProductionCatalogFixture.Target(ProductionCatalogFixture.Ingot, 30) }, Array.Empty<PlanProcessSetting>());
            var store = new ClientProductionPlanStore();
            store.Apply(new[] { ProductionPlanWireWriter.ToWire(_plan) });
            var session = new ProductionPlannerSession();
            session.SelectPlan(_plan.PlanGuid);
            _sender = new FakeProductionPlanEditSender();
            _commands = new ProductionPlannerCommands(store, session, _sender, null, new FixedCatalogLookup(ProductionCatalogFixture.OreChain()), Toaster);
        }

        [Test]
        public void 候補を選ぶと手動になり自動を選ぶと設定が消える()
        {
            var catalog = ProductionCatalogFixture.OreChainWithNewFurnace();
            var oldFurnace = ProcessResolver.ListCandidates(catalog, ProductionCatalogFixture.Ingot).Last();
            _commands.ChooseCandidate(ProductionCatalogFixture.Ingot, oldFurnace, Array.Empty<Guid>());
            var choice = (ManualRecipeChoice)_sender.Upserts.Last().GetProcessSetting(ProductionCatalogFixture.Ingot).Machine;
            Assert.AreEqual(ProductionCatalogFixture.SmeltRecipe, choice.RecipeGuid);

            _commands.ChooseAuto(ProductionCatalogFixture.Ingot, Array.Empty<Guid>());
            Assert.AreEqual(0, _sender.Upserts.Last().Processes.Count);
        }

        [Test]
        public void 機械を替えると渡された収めた後のモジュールの列を送る()
        {
            // 列の切り詰めは右の列の VM（FitModules）が済ませ、コマンドはそのまま送る
            // The side-column VM (FitModules) has already trimmed the list; the command sends it as given
            var oldFurnace = ProcessResolver.ListCandidates(ProductionCatalogFixture.OreChainWithNewFurnace(), ProductionCatalogFixture.Ingot).Last();
            var fitted = new[] { Guid.Parse("00000000-0000-0000-0000-0000000f0001") };
            _commands.ChooseCandidate(ProductionCatalogFixture.Ingot, oldFurnace, fitted);
            CollectionAssert.AreEqual(fitted, _sender.Upserts.Last().GetProcessSetting(ProductionCatalogFixture.Ingot).ModuleItemGuids);
        }

        [Test]
        public void 目標にできない品目は送らず理由のトーストを出す()
        {
            // 試験用のカタログはどの品目も解放していない
            // The fixture catalog unlocks no items
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner.edit"));
            _commands.AddTarget(ProductionCatalogFixture.Dust.Guid);
            Assert.AreEqual(0, _sender.Upserts.Count);
            Assert.AreEqual(1, ShownToasts.Count);
        }

        [Test]
        public void ここで止めると終点が供給になる()
        {
            _commands.SetEndpoint(ProductionCatalogFixture.Dust, ProcessEndpoint.Supply);
            Assert.AreEqual(ProcessEndpoint.Supply, _sender.Upserts.Single().GetProcessSetting(ProductionCatalogFixture.Dust).Endpoint);
        }

        [Test]
        public void 毎分が0以下なら送らずログに出す()
        {
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner.edit"));
            _commands.SetTargetPerMinute(ProductionCatalogFixture.Ingot.Guid, 0);
            Assert.AreEqual(0, _sender.Upserts.Count);
        }

        [Test]
        public void 送信に失敗したらトーストを出す()
        {
            _sender.SetNextOutcome(ProductionPlanEditOutcome.Invalid);
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("productionPlanner.edit"));
            _commands.RemoveTarget(ProductionCatalogFixture.Ingot.Guid);
            Assert.AreEqual(1, ShownToasts.Count);
        }

        private sealed class FixedCatalogLookup : Client.Ui.State.ProductionPlanner.Catalog.IProductionCatalogLookup
        {
            private readonly Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog _catalog;

            public FixedCatalogLookup(Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog catalog)
            {
                _catalog = catalog;
            }

            public Client.Ui.State.ProductionPlanner.Catalog.ProductionCatalog GetCurrent() => _catalog;
        }
    }
}
```

この経路は `ProductionPlannerPlanListCommands` を通らないので、ctor の該当引数は null を渡す（テストが触らない依存だけ）。`ClientProductionPlanStore` は引数なしの ctor（Task 4）。

`ProductionPlannerSideColumnTest.cs`（L1。目標の行・入力・×・＋目標を追加・ベルトの選択・工程を押すと候補が出て選べる・ここで止める）:

```csharp
using System.Linq;
using Client.Tests.Ui.TestDoubles;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Side;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.ViewModel;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Kit = Client.Tests.Ui.Screens.ProductionPlanner.ProductionPlannerScreenTestKit;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    public class ProductionPlannerSideColumnTest : ScreenTestHost
    {
        private Texture2D _texture;
        private RecordingProductionPlannerCommands _commands;
        private ProductionPlannerView _view;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            var materials = new ProductionMaterialPresenter(Kit.LoadMasterAndContent(_texture));
            var cursor = new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f));
            _commands = new RecordingProductionPlannerCommands();
            _view = new ProductionPlannerView(_commands, materials, cursor);
            _view.AddSection(new TargetListSection(_view.SideColumn, _commands, materials, cursor));
            _view.AddSection(new BeltChoiceSection(_view.SideColumn, _commands, materials));
            _view.AddSection(new ProcessSettingsSection(_view.SideColumn, _commands, materials, cursor));
            _view.SetShown(true);
            UiLayerStack.Build(rootVisualElement).GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(_view);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_texture);
        }

        [Test]
        public void 目標の行に入力と外すボタンがあり追加は画面の中の一覧から選ぶ()
        {
            Render(Kit.OreChainPlan(ProductionPlannerTab.Graph, false));
            Assert.AreEqual(1, _view.Query(className: "plan-side__target-row").ToList().Count);
            Assert.AreEqual(DisplayStyle.None, _view.Q("production-planner-target-picker").resolvedStyle.display, "一覧は「＋目標を追加」を押すまで閉じている");

            // 「＋目標を追加」で一覧が開き、行を押すとその品目を足して閉じる
            // "+ Add target" opens the list; pressing a row adds that item and closes it
            Submit("production-planner-target-add");
            Assert.AreEqual(DisplayStyle.Flex, _view.Q("production-planner-target-picker").resolvedStyle.display);
            var row = _view.Q(className: "plan-side__picker-row");
            Assert.IsNotNull(row, "Kit の解放済みで機械で作れる品目が並ぶ");
            Submit(row.name);
            Assert.IsTrue(_commands.Issued.Any(c => c.StartsWith("addTarget:")));
            Assert.AreEqual(DisplayStyle.None, _view.Q("production-planner-target-picker").resolvedStyle.display);

            Submit(_view.Q(className: "plan-side__target-remove").name);
            Assert.IsTrue(_commands.Issued.Any(c => c.StartsWith("removeTarget:")));
        }

        [Test]
        public void 工程を押していなければ設定は出ず押すと候補と止める切り替えが出る()
        {
            Render(Kit.OreChainPlan(ProductionPlannerTab.Graph, false));
            Assert.AreEqual(DisplayStyle.None, _view.Q("production-planner-process").resolvedStyle.display);

            Render(Kit.OreChainPlanWithSelectedTarget());
            Assert.AreEqual(DisplayStyle.Flex, _view.Q("production-planner-process").resolvedStyle.display);
            // Kit の炉は 1 種なので「自動」の行＋候補 1 つ
            // The kit has one furnace, so the "Auto" row plus one candidate
            var candidates = _view.Query(className: "plan-side__candidate").ToList();
            Assert.AreEqual(2, candidates.Count);
            Assert.AreEqual("production-planner-candidate-auto", candidates[0].name);
            Assert.IsNotNull(candidates[1].Q(className: "plan-side__candidate-icon"), "候補に機械のアイコン");
            Submit("production-planner-candidate-0");
            Assert.IsTrue(_commands.Issued.Any(c => c.StartsWith("choose:") && c.EndsWith(":RecipeProcess")), "先頭の候補も手動で固定できる");
            Submit("production-planner-stop-here");
            Assert.IsTrue(_commands.Issued.Any(c => c.StartsWith("endpoint:") && c.EndsWith(":Supply")));
        }

        private void Render(ProductionPlannerViewModel vm)
        {
            _view.Render(vm);
            simulate.FrameUpdate();
            simulate.FrameUpdate();
        }

        // 押し方は FormButtonTest と同じ（中心をクリック）
        // Pressed the same way as FormButtonTest (click the center)
        private void Submit(string testid)
        {
            simulate.Click(_view.Q(testid).worldBound.center);
            simulate.FrameUpdate();
        }
    }
}
```

`Kit.OreChainPlanWithSelectedTarget()` は Task 5 の `ProductionPlannerScreenTestKit` にある。Kit のカタログは鉱石・粉・インゴットを解放済みにしてある（Task 5 の `ProductionPlannerScreenTestKit`）ので、一覧には粉・鉱石が並び、目標のインゴットは外れる。

`TargetPickerRowsBuilderTest.cs`（並び・絞り込み・目標の除外）:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Core.Master;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    public class TargetPickerRowsBuilderTest
    {
        [SetUp]
        public void LoadMaster()
        {
            // 品目の並びと名前は forUnitTest のマスタから取る
            // Item order and names come from the forUnitTest master
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [Test]
        public void 目標にできる品目だけをマスタの順に並べ既にある目標と検索に合わないものを外す()
        {
            // マスタの最初の 2 品目を、解放済みで採掘機が掘る品目にする
            // Make the first two master items unlocked and mined
            var items = MasterHolder.ItemMaster.GetItemAllIds().Take(2).Select(id => MasterHolder.ItemMaster.GetItemMaster(id).ItemGuid).ToArray();
            var first = Client.Game.InGame.ProductionPlan.Model.MaterialKey.Item(items[0]);
            var second = Client.Game.InGame.ProductionPlan.Model.MaterialKey.Item(items[1]);
            var catalog = new ProductionCatalog(Array.Empty<ProductionRecipe>(), new[] { new ProductionSource(Miner, first, 60), new ProductionSource(Miner, second, 60) }, Array.Empty<ProductionBelt>(), Array.Empty<ProductionModule>(), 1, new HashSet<Guid>(items));
            var plan = Plan(new[] { Target(first, 10) }, Array.Empty<Client.Game.InGame.ProductionPlan.Model.PlanProcessSetting>());
            var context = new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, false, first, false);

            CollectionAssert.AreEqual(new[] { items[1] }, TargetPickerRowsBuilder.Build(context, string.Empty).Select(r => r.ItemGuid).ToArray(), "既にある目標は出ない");
            CollectionAssert.IsEmpty(TargetPickerRowsBuilder.Build(context, "zz-no-such-item-zz"), "検索に合わない品目は出ない");
        }
    }
}
```

- [x] **Step 2: テストが失敗することを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `ProcessSettingsBuilder`・`TargetListSection` などが無いコンパイルエラー

- [x] **Step 3: 右の列の VM を書く**

`ProcessSettingsViewModel.cs`:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    public sealed class ProcessCandidateRow
    {
        public ResolvedProcess Candidate { get; }
        public bool IsSelected { get; }
        public bool IsAutoPick { get; }
        public double MachineCount { get; }

        public IReadOnlyList<Guid> FittedModules { get; }

        public ProcessCandidateRow(ResolvedProcess candidate, bool isSelected, bool isAutoPick, double machineCount, IReadOnlyList<Guid> fittedModules)
        {
            Candidate = candidate;
            IsSelected = isSelected;
            IsAutoPick = isAutoPick;
            MachineCount = machineCount;
            FittedModules = fittedModules;
        }
    }

    /// <summary>
    /// 押した工程の設定（候補・自動か・終点・モジュールの枠）
    /// Settings of the selected process (candidates, auto or not, endpoint, module slots)
    /// </summary>
    public sealed class ProcessSettingsViewModel
    {
        public MaterialKey Material { get; }
        public ProcessResult Current { get; }
        public bool IsAuto { get; }
        public IReadOnlyList<ProcessCandidateRow> Candidates { get; }
        public ProcessEndpoint Endpoint { get; }
        public int ModuleSlotCount { get; }
        public bool AllowQualityModule { get; }
        public IReadOnlyList<Guid> ModuleItemGuids { get; }
        public IReadOnlyList<Guid> AutoFittedModules { get; }

        public ProcessSettingsViewModel(MaterialKey material, ProcessResult current, bool isAuto, IReadOnlyList<ProcessCandidateRow> candidates, ProcessEndpoint endpoint, int moduleSlotCount, bool allowQualityModule, IReadOnlyList<Guid> moduleItemGuids, IReadOnlyList<Guid> autoFittedModules)
        {
            Material = material;
            Current = current;
            IsAuto = isAuto;
            Candidates = candidates;
            Endpoint = endpoint;
            ModuleSlotCount = moduleSlotCount;
            AllowQualityModule = allowQualityModule;
            ModuleItemGuids = moduleItemGuids;
            AutoFittedModules = autoFittedModules;
        }
    }
}
```

`ProcessSettingsBuilder.cs`（候補ごとの台数は、その候補の機械に収めたモジュールを掛けて、グラフの箱と同じ `ProcessMachineMath` の式で出す。裁定「5件とも直す」の⑤）:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Game.ProductionPlan;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    /// <summary>
    /// 押した工程の設定の VM を組む
    /// Builds the VM for the selected process's settings
    /// </summary>
    public static class ProcessSettingsBuilder
    {
        public static bool TryBuild(PlanContext context, out ProcessSettingsViewModel settings)
        {
            settings = null;
            // silent-ok: 工程を押していない・計画の再計算で消えた / 右の列は設定の区画を隠すだけ
            if (!context.TryGetSelectedProcess(out var material) || !context.Result.TryGetProcess(material, out var current)) return false;

            // 自動の印は ResolveAuto と同じ選択に付ける（循環する候補は先頭でも付かない）
            // The auto mark goes to the same choice as ResolveAuto (a looping candidate never gets it, even when first)
            var setting = context.Plan.GetProcessSetting(material);
            var isAuto = setting.Machine is AutoMachineChoice;
            var autoPick = ProcessResolver.ResolveAuto(context.Catalog, material);
            var candidates = ProcessResolver.ListCandidates(context.Catalog, material);
            var rows = new List<ProcessCandidateRow>();
            foreach (var candidate in candidates)
            {
                // 手動のときだけ同じ選択の候補に印（自動のときは「自動」の行に印が付く）
                // Mark the candidate with the same choice only when manual (auto marks the "Auto" row)
                var isSelected = !isAuto && candidate.SameChoiceAs(current.Process);
                var fitted = Fit(candidate);
                rows.Add(new ProcessCandidateRow(candidate, isSelected, candidate.SameChoiceAs(autoPick), CountFor(candidate, fitted), fitted));
            }

            // 表示する枠の数も、候補へ収める枠の数も同じ頭打ちの数（送った列がサーバーで拒否されない）
            // The displayed slot count and the count candidates are fitted to share one cap (the sent list is never rejected by the server)
            var hasMachine = ProcessMachineMath.TryGetMachine(current.Process, out var machine);
            var slots = hasMachine ? CappedSlots(machine) : 0;
            var allowQuality = hasMachine && machine.AllowQualityModule;
            settings = new ProcessSettingsViewModel(material, current, isAuto, rows, setting.Endpoint, slots, allowQuality, setting.ModuleItemGuids, Fit(autoPick));
            return true;

            #region Internal

            IReadOnlyList<Guid> Fit(ResolvedProcess candidate)
            {
                // その候補の機械の枠に今のモジュールを収める（機械が無い候補はモジュールを持たない）
                // Fit the current modules to the candidate's machine (a candidate without a machine holds none)
                return ProcessMachineMath.TryGetMachine(candidate, out var target) ? ProcessMachineMath.FitModules(setting.ModuleItemGuids, CappedSlots(target), target.AllowQualityModule, context.Catalog) : Array.Empty<Guid>();
            }

            int CappedSlots(ProductionMachine target)
            {
                // 枠の数はサーバーの上限で頭打ち（超える機械はマスタ側の問題なのでログへ）
                // Cap the slot count at the server limit (a machine above it is a master issue, so log it)
                if (target.ModuleSlotCount <= ProductionPlanValidator.MaxModulesPerProcess) return target.ModuleSlotCount;
                Debug.LogWarning($"[ProcessSettingsBuilder] machine {target.BlockGuid} has {target.ModuleSlotCount} module slots; capped at {ProductionPlanValidator.MaxModulesPerProcess} (server limit)");
                return ProductionPlanValidator.MaxModulesPerProcess;
            }

            double CountFor(ResolvedProcess candidate, IReadOnlyList<Guid> fitted)
            {
                // 今の工程が出している毎分を、その候補で出すときの台数（グラフの箱と同じ式）
                // Machines this candidate needs for the current per-minute output (same rule as the graph box)
                if (!ProcessMachineMath.TryGetMachine(candidate, out var target)) return 0d;
                var modifiers = ProcessModifiers.From(context.Catalog, target, fitted);
                return ProcessMachineMath.MachineCount(candidate, ProcessMachineMath.RunRateFor(candidate, current.ProducedPerMinute, modifiers), modifiers);
            }

            #endregion
        }
    }
}
```

今の候補（手動で固定した候補・自動が選ぶ候補）は計算と同じ機械・同じモジュール・同じ毎分なので、台数はグラフの箱と一致する（`ProcessSettingsBuilderTest.今の候補の台数はグラフの箱の台数と同じ`）。同じレシピの副産物で賄われる工程（判断記録 D21）は `ProducedPerMinute` が 0 なので候補の台数も 0 と出る。

「供給」の工程も `ProducedPerMinute` は必要量（Task 2 の計算は供給の毎分を必要量そのものにする）なので、候補の台数は「作る側へ戻したときの台数」として出る。供給に切り替えた工程では候補の一覧を薄く出す（View 側。Step 4）。

`BeltChoiceRowsBuilder.cs`（裁定「5件とも直す」の①。選ばれた印は計算の結果でなく計画の記録から付け、固定したベルトが未解放に戻ったら、その行を「未解放のため自動で計算中」として選ばれた印つきで残す）:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    public enum BeltChoiceKind
    {
        Auto,
        AutoNoBelt,
        Unlocked,
        LockedFixed,
    }

    public sealed class BeltChoiceRow
    {
        public BeltChoiceKind Kind { get; }
        public Guid BlockGuid { get; }
        public bool IsSelected { get; }

        public BeltChoiceRow(BeltChoiceKind kind, Guid blockGuid, bool isSelected)
        {
            Kind = kind;
            BlockGuid = blockGuid;
            IsSelected = isSelected;
        }
    }

    /// <summary>
    /// ベルトの種類の選択肢（先頭が自動〈解放済み最新〉、続いて解放済みのベルト、未解放に戻った固定ベルト）
    /// Belt choices (auto = newest unlocked first, then each unlocked belt, then a fixed belt that became locked)
    /// </summary>
    public static class BeltChoiceRowsBuilder
    {
        public static IReadOnlyList<BeltChoiceRow> Build(PlanContext context)
        {
            // 自動の行には計算が今使っているベルトを載せ、名前を出せるようにする。ベルトが 1 種も無ければ種別で分ける
            // The auto row carries the belt the calculation uses now so its name can be shown; with no belt at all it is a separate kind
            var summary = context.Result.Belt;
            var fixedGuid = context.Plan.Belt is FixedBeltChoice fixedBelt ? fixedBelt.BlockGuid : Guid.Empty;
            var isAuto = context.Plan.Belt is AutoBeltChoice;
            var autoRow = summary.HasBelt ? new BeltChoiceRow(BeltChoiceKind.Auto, summary.Belt.BlockGuid, isAuto) : new BeltChoiceRow(BeltChoiceKind.AutoNoBelt, Guid.Empty, isAuto);
            var rows = new List<BeltChoiceRow> { autoRow };
            var fixedIsUnlocked = false;
            foreach (var belt in context.Catalog.Belts)
            {
                var isFixed = belt.BlockGuid == fixedGuid;
                fixedIsUnlocked |= isFixed;
                rows.Add(new BeltChoiceRow(BeltChoiceKind.Unlocked, belt.BlockGuid, isFixed));
            }

            // 計画に固定が残っているのに解放から外れた: 記録を見せ、計算は自動へ落ちていることを行の文で示す
            // Fixed in the plan but no longer unlocked: show the record, and the row text says the calculation fell back to auto
            if (fixedGuid != Guid.Empty && !fixedIsUnlocked) rows.Add(new BeltChoiceRow(BeltChoiceKind.LockedFixed, fixedGuid, true));
            return rows;
        }
    }
}
```

（計算側は Task 2 の `ProcessTable.TryGetBelt` が既定へ落とし、そのときログを出す。`summary.IsAuto` は計算が自動のベルトを使っているかで、選ばれた印には使わない。再び解放されると、同じ固定の行が解放済みの行として選ばれた印のまま出て、計算も固定へ戻る＝表示と計算が黙ってずれる時間が無い。）

`ModuleSlotCycle.cs`:

```csharp
using System;
using System.Collections.Generic;
using Client.Ui.State.ProductionPlanner.Catalog;
using Mooresmaster.Model.ItemsModule;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    /// <summary>
    /// モジュールの枠を 1 つ送る（空→挿せるモジュールの順→空）
    /// Advances one module slot (empty → each insertable module → empty)
    /// </summary>
    public static class ModuleSlotCycle
    {
        public static IReadOnlyList<Guid> Next(IReadOnlyList<Guid> current, int slotIndex, int slotCount, bool allowQualityModule, IReadOnlyList<ProductionModule> modules)
        {
            // 枠の数に揃え、足りない枠は空。品質を受けない機械では品質モジュールを候補から外す（ゲームでも効かない）
            // Pad to the slot count; missing slots are empty. Machines refusing quality skip quality modules (they have no effect in game)
            var slots = new Guid[slotCount];
            for (var i = 0; i < slotCount; i++) slots[i] = i < current.Count ? current[i] : Guid.Empty;
            var insertable = new List<ProductionModule>();
            foreach (var module in modules)
            {
                if (module.WorksOn(allowQualityModule)) insertable.Add(module);
            }

            var index = insertable.FindIndex(m => m.ItemGuid == slots[slotIndex]);
            slots[slotIndex] = index + 1 < insertable.Count ? insertable[index + 1].ItemGuid : Guid.Empty;

            // 全部空に戻ったら既定（空の列）にして、工程の設定を計画から消せるようにする
            // When every slot is empty again, return the default (empty list) so the setting can drop out of the plan
            foreach (var slot in slots) if (slot != Guid.Empty) return slots;
            return Array.Empty<Guid>();
        }
    }
}
```

- [x] **Step 4: 右の列を描く**

`TargetListSection.cs`（目標の行: アイテムのアイコンと名前・毎分の入力・×。下に「＋目標を追加」。毎分は欄を離れたときと Enter で送る〈判断記録 D15〉。目標の並びが変わらなければ行を作り直さず、入力中でない欄の値だけ合わせる）:

```csharp
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UniRx;
using UnityEngine;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Side
{
    /// <summary>
    /// 右の列の「目標（毎分）」
    /// Side column "targets (per minute)"
    /// </summary>
    public sealed class TargetListSection : IProductionPlannerSection
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly IUiOsCursor _osCursor;
        private readonly VisualElement _rows;
        private readonly TargetPickerPanel _picker;
        private readonly CompositeDisposable _rowSubscriptions = new();
        private readonly Dictionary<Guid, GameTextField> _fields = new();
        private Guid[] _lastTargetGuids = Array.Empty<Guid>();

        public TargetListSection(VisualElement side, IProductionPlannerCommands commands, ProductionMaterialPresenter materials, IUiOsCursor osCursor)
        {
            _commands = commands;
            _materials = materials;
            _osCursor = osCursor;
            side.Add(Heading(LocalizationKeys.Ui.ProductionPlanner.Targets));
            _rows = new VisualElement { name = "production-planner-targets" };
            side.Add(_rows);
            // 「＋目標を追加」は画面の中の品目一覧を開け閉めする（裁定「画面の中で品目を選ぶ」）
            // "+ Add target" toggles the in-screen item list (ruling "pick items inside the screen")
            var add = new FormButton("production-planner-target-add", new UiText(LocalizationKeys.Ui.ProductionPlanner.AddTarget), FormButtonVariant.Subtle);
            _picker = new TargetPickerPanel(commands, materials);
            add.OnClicked.Subscribe(_ => _picker.Toggle());
            side.Add(add);
            side.Add(_picker);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            _picker.Render(context);
            // 並びが同じなら作り直さず、入力中でない欄の値だけ合わせる（エコーで入力中の欄を壊さない）
            // Same order: keep rows and only sync fields not being edited (the echo must not destroy a field in use)
            var guids = context.Plan.Targets.Select(t => t.ItemGuid).ToArray();
            if (guids.SequenceEqual(_lastTargetGuids))
            {
                foreach (var target in context.Plan.Targets) SyncField(_fields[target.ItemGuid], target.PerMinute);
                return;
            }
            _lastTargetGuids = guids;
            _rowSubscriptions.Clear();
            _fields.Clear();
            _rows.Clear();
            foreach (var target in context.Plan.Targets) _rows.Add(CreateRow(target));
        }

        private VisualElement CreateRow(PlanTarget target)
        {
            var row = new VisualElement();
            row.AddToClassList("plan-side__target-row");
            var display = MaterialRefResolver.Resolve(MaterialKey.Item(target.ItemGuid));
            if (_materials.TryIcon(display, out var icon))
            {
                var iconElement = new GameIcon();
                iconElement.AddToClassList("plan-side__icon");
                iconElement.SetIcon(icon, GameIconFallback.IdText);
                row.Add(iconElement);
            }
            var name = new LocalizedLabel(_materials.Name(display));
            name.AddToClassList("plan-side__target-name");
            row.Add(name);

            // 毎分の入力。欄を離れたときと Enter で送る
            // Per-minute field; sent on focus-out and on Enter
            var itemGuid = target.ItemGuid;
            var field = new GameTextField($"production-planner-target-{itemGuid}", false, GameTextFieldLook.MantineInput);
            field.AddToClassList("plan-side__target-field");
            field.SetValueWithoutNotify(ProductionNumberText.Decimal(target.PerMinute));
            field.Field.RegisterCallback<FocusOutEvent>(_ => Commit(itemGuid, field.Field.value));
            field.Field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Commit(itemGuid, field.Field.value);
            });
            _fields[itemGuid] = field;
            row.Add(field);

            var remove = new IconButton($"production-planner-target-remove-{itemGuid}", new IconButtonCloseGlyph(), _osCursor);
            remove.AddToClassList("plan-side__target-remove");
            _rowSubscriptions.Add(remove.OnClicked.Subscribe(_ => _commands.RemoveTarget(itemGuid)));
            row.Add(remove);
            return row;
        }

        private void Commit(Guid itemGuid, string text)
        {
            // 数として読めない値は送らずログへ（0 以下はコマンドが弾いてログへ出す）
            // Unparsable text is not sent and is logged (the command refuses and logs non-positive values)
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                _commands.SetTargetPerMinute(itemGuid, value);
                return;
            }
            Debug.LogWarning($"[productionPlanner.edit] '{text}' for {itemGuid} is not a number; not sent");
        }

        private static void SyncField(GameTextField field, double perMinute)
        {
            // silent-ok: 入力中の欄（GameTextField がフォーカス中の印を付けている）は上書きしない / 欄を離れた時点で利用者の値が送られる
            if (field.ClassListContains(GameTextField.FocusedUssClassName)) return;
            field.SetValueWithoutNotify(ProductionNumberText.Decimal(perMinute));
        }

        public static LocalizedLabel Heading(LocalizationKey key)
        {
            var heading = new LocalizedLabel(new UiText(key));
            heading.AddToClassList(UiTypographyClass.TextSm);
            heading.AddToClassList(UiTypographyClass.TextBold);
            heading.AddToClassList("plan-side__heading");
            return heading;
        }
    }
}
```

`TargetListSection.cs` は 155 行前後。打鍵ごとに送らない理由は、1 秒に何回も計画全体を送り、全員へ放送するため（判断記録 D15）。

`TargetPickerRowsBuilder.cs`（State。品目の名前は今の言語の文字列で比べる）:

```csharp
using System;
using System.Collections.Generic;
using Client.Localization;
using Core.Master;
using Mooresmaster.Localization.Generated;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    public sealed class TargetPickerRow
    {
        public Guid ItemGuid { get; }
        public ItemId ItemId { get; }

        public TargetPickerRow(Guid itemGuid, ItemId itemId)
        {
            ItemGuid = itemGuid;
            ItemId = itemId;
        }
    }

    /// <summary>
    /// 目標に足せる品目の一覧（解放済みで機械か採掘で作れ、まだ目標でなく、名前が検索語を含む）
    /// Items that can be added as targets (unlocked, machine- or miner-made, not yet a target, name contains the query)
    /// </summary>
    public static class TargetPickerRowsBuilder
    {
        public static IReadOnlyList<TargetPickerRow> Build(PlanContext context, string query)
        {
            // 既にある目標は外す。判定は ProductionPlanEditGuard と同じ CanBeTarget（押して拒否される品目を並べない）
            // Exclude existing targets; eligibility is the same CanBeTarget as ProductionPlanEditGuard (never list an item that would be refused)
            var existing = new HashSet<Guid>();
            foreach (var target in context.Plan.Targets) existing.Add(target.ItemGuid);
            var rows = new List<TargetPickerRow>();
            foreach (var itemId in MasterHolder.ItemMaster.GetItemAllIds())
            {
                var itemGuid = MasterHolder.ItemMaster.GetItemMaster(itemId).ItemGuid;
                if (existing.Contains(itemGuid) || !context.Catalog.CanBeTarget(itemGuid)) continue;
                if (!string.IsNullOrEmpty(query) && Localize.GetContent(ContentLocalizationKeys.ItemName(itemGuid)).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                rows.Add(new TargetPickerRow(itemGuid, itemId));
            }
            return rows;
        }
    }
}
```

`TargetPickerPanel.cs`（View。検索欄・一覧・該当なしの文。検索語は View の中だけで持ち、計画には入れない。前例は `GameTextField.OnValueChanged` の購読。建築メニュー〈`BuildMenuView`〉は検索語をセッションへ書いて開くたびに戻し、絞り込みも State 側〈`BuildMenuShownListComposer`〉で行うが、この一覧は開くたびに検索語を空にする仕様なので検索語を State に持たない）:

```csharp
using Client.Ui.Components.Controls;
using Client.Ui.Components.Layout;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UniRx;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Side
{
    /// <summary>
    /// 「＋目標を追加」で開く、検索つきの品目一覧（解放済みで機械か採掘で作れる品目だけ）
    /// Searchable item list opened by "+ Add target" (only unlocked, machine- or miner-made items)
    /// </summary>
    public sealed class TargetPickerPanel : VisualElement
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly GameTextField _search;
        private readonly GameScrollView _list;
        private readonly LocalizedLabel _empty;
        private readonly CompositeDisposable _rowSubscriptions = new();
        private PlanContext _context;
        private string _query = string.Empty;
        private bool _open;

        public TargetPickerPanel(IProductionPlannerCommands commands, ProductionMaterialPresenter materials)
        {
            _commands = commands;
            _materials = materials;
            name = "production-planner-target-picker";
            AddToClassList("plan-side__picker");

            // 打鍵ごとに一覧を絞り直す（送信はしないので打鍵ごとでよい）
            // Re-filter the list on every keystroke (nothing is sent, so per-keystroke is fine)
            _search = new GameTextField("production-planner-target-search", false, GameTextFieldLook.MantineInput);
            _search.SetPlaceholder(new UiText(LocalizationKeys.Ui.ProductionPlanner.TargetSearchPlaceholder));
            _search.OnValueChanged.Subscribe(text =>
            {
                _query = text.Trim();
                RebuildRows();
            });
            Add(_search);
            _list = new GameScrollView("production-planner-target-picker-list", GameScrollAxis.Vertical);
            _list.AddToClassList("plan-side__picker-list");
            Add(_list);
            _empty = new LocalizedLabel(new UiText(LocalizationKeys.Ui.ProductionPlanner.TargetPickerEmpty));
            _empty.AddToClassList(UiTypographyClass.TextDimmed);
            Add(_empty);
            UiDisplay.SetShown(this, false);
        }

        public void Toggle()
        {
            // 開くたびに検索語を空にして全件から始める
            // Each open starts from the full list with an empty query
            _open = !_open;
            UiDisplay.SetShown(this, _open);
            // silent-ok: 閉じた / 一覧が消えたのが見えている
            if (!_open) return;
            _query = string.Empty;
            _search.SetValueWithoutNotify(string.Empty);
            RebuildRows();
        }

        public void Render(PlanContext context)
        {
            // 計画が変わったら（足した目標が消える等）開いている一覧を合わせる
            // When the plan changes (e.g. the added target leaves the list), sync the open list
            _context = context;
            if (_open) RebuildRows();
        }

        private void RebuildRows()
        {
            _rowSubscriptions.Clear();
            _list.Clear();
            // silent-ok: 計画がまだ描かれていない / 計画なしの案内が見えている
            if (_context == null) return;
            var rows = TargetPickerRowsBuilder.Build(_context, _query);
            UiDisplay.SetShown(_empty, rows.Count == 0);
            foreach (var row in rows) _list.Add(CreateRow(row));
        }

        private VisualElement CreateRow(TargetPickerRow row)
        {
            // 行はアイコンと名前。押すと目標に足して一覧を閉じる（重複・上限はコマンドがトーストで止める）
            // A row is icon and name; pressing adds the target and closes the list (duplicates and limits are refused by the command with a toast)
            var button = new FormButton($"production-planner-target-pick-{row.ItemGuid}", UiText.Empty, FormButtonVariant.Subtle);
            button.AddToClassList("plan-side__picker-row");
            var icon = new GameIcon { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("plan-side__icon");
            icon.SetIcon(_materials.ItemIcon(row.ItemId), GameIconFallback.IdText);
            button.Add(icon);
            var label = new LocalizedLabel(_materials.Name(MaterialRefResolver.Resolve(Client.Game.InGame.ProductionPlan.Model.MaterialKey.Item(row.ItemGuid)))) { pickingMode = PickingMode.Ignore };
            button.Add(label);
            var itemGuid = row.ItemGuid;
            _rowSubscriptions.Add(button.OnClicked.Subscribe(_ =>
            {
                _commands.AddTarget(itemGuid);
                _open = false;
                UiDisplay.SetShown(this, false);
            }));
            return button;
        }
    }
}
```

`GameScrollView`・`UiDisplay` の名前空間は Task 5 の `ProductionPlannerView` と同じ書き方に合わせる（上の using は Task 5 の View で使っているものと同じ）。`TargetPickerPanel.cs` は 120 行前後。

`BeltChoiceSection.cs`（自動＋解放済みのベルト。ベルトのアイコンと名前）:

```csharp
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.Controls;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UniRx;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Side
{
    /// <summary>
    /// 右の列の「ベルトの種類」（計画ごとに 1 種）
    /// Side column "belt type" (one per plan)
    /// </summary>
    public sealed class BeltChoiceSection : IProductionPlannerSection
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly VisualElement _choices;
        private readonly CompositeDisposable _subscriptions = new();

        public BeltChoiceSection(VisualElement side, IProductionPlannerCommands commands, ProductionMaterialPresenter materials)
        {
            _commands = commands;
            _materials = materials;
            side.Add(TargetListSection.Heading(LocalizationKeys.Ui.ProductionPlanner.BeltType));
            _choices = new VisualElement { name = "production-planner-belts" };
            _choices.AddToClassList("plan-side__belts");
            side.Add(_choices);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            _subscriptions.Clear();
            _choices.Clear();
            foreach (var row in BeltChoiceRowsBuilder.Build(context))
            {
                // 自動は「自動（いま使っているベルト名）」、解放済みはベルト名、未解放に戻った固定は「名前（未解放・自動で計算中）」
                // Auto shows "Auto (belt in use)", unlocked shows the name, a fixed belt that became locked shows "name (locked; calculating with auto)"
                var isAutoRow = row.Kind is BeltChoiceKind.Auto or BeltChoiceKind.AutoNoBelt;
                var testid = isAutoRow ? "production-planner-belt-auto" : $"production-planner-belt-{row.BlockGuid}";
                var button = new FormButton(testid, Label(row), row.IsSelected ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
                PlanBeltChoice choice = isAutoRow ? AutoBeltChoice.Instance : new FixedBeltChoice(row.BlockGuid);
                // 未解放の固定を押し直しても同じ記録なので、押下は受けない（押せない見た目にする）
                // Re-pressing the locked fixed belt changes nothing, so it takes no press (shown as disabled)
                if (row.Kind == BeltChoiceKind.LockedFixed) button.SetEnabled(false);
                else _subscriptions.Add(button.OnClicked.Subscribe(_ => _commands.SetBelt(choice)));
                _choices.Add(button);
            }

            #region Internal

            UiText Label(BeltChoiceRow row)
            {
                // ベルト名は名前を出す種別でだけ引く（ベルト無しの行は Guid を持たない）
                // Look up the belt name only for kinds that show it (the no-belt row has no Guid)
                return row.Kind switch
                {
                    BeltChoiceKind.AutoNoBelt => new UiText(LocalizationKeys.Ui.ProductionPlanner.NoBelt),
                    BeltChoiceKind.Auto => new UiText(LocalizationKeys.Ui.ProductionPlanner.BeltAuto, NameParam(row)),
                    BeltChoiceKind.LockedFixed => new UiText(LocalizationKeys.Ui.ProductionPlanner.BeltLockedFixed, NameParam(row)),
                    _ => _materials.BlockName(row.BlockGuid),
                };
            }

            Client.Localization.LocalizationTextParam[] NameParam(BeltChoiceRow row)
            {
                return new[] { new Client.Localization.LocalizationTextParam("name", _materials.BlockName(row.BlockGuid).Resolve()) };
            }

            #endregion
        }
    }
}
```

`ProductionMaterialPresenter.BlockName` は Task 5 で足してある（マスタから引くので未解放のベルトでも名前が出る）。ベルト名は `Resolve()` で今の言語の文字列にして引数へ入れる。`FormButton.SetEnabled(false)` が押せない見た目にならなければ、`ref-uitk-design` の部品カタログで FormButton の無効の書き方を確かめて合わせる。言語を切り替えると `ProductionPlannerModel` が組み直して `Render` が走るので、名前も追従する。

`ProcessCandidateButton.cs`（候補 1 つ: 機械のアイコン・機械名・その候補での台数・「自動」の印）:

```csharp
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Side
{
    /// <summary>
    /// 工程の候補 1 つの見た目（押下は ProcessSettingsSection が FormButton で受ける）
    /// Look of one process candidate (presses are taken by the FormButton in ProcessSettingsSection)
    /// </summary>
    public static class ProcessCandidateButton
    {
        public static VisualElement Content(ProcessCandidateRow row, ProductionMaterialPresenter materials)
        {
            var content = new VisualElement { pickingMode = PickingMode.Ignore };
            content.AddToClassList("plan-side__candidate-content");
            if (ProcessMachineMath.TryGetMachine(row.Candidate, out var machine))
            {
                var icon = new GameIcon { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("plan-side__candidate-icon");
                icon.SetIcon(materials.MachineIcon(machine), GameIconFallback.IdText);
                content.Add(icon);
                content.Add(Text(materials.MachineName(machine), "plan-side__candidate-name"));
            }
            content.Add(Text(ProductionNumberText.MachineCount(row.MachineCount, ProcessMachineMath.Ceiling(row.MachineCount)), "plan-side__candidate-count"));
            if (row.IsAutoPick) content.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.AutoBadge), "plan-side__auto-badge"));
            return content;
        }

        private static LocalizedLabel Text(UiText text, string className)
        {
            var label = new LocalizedLabel(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(className);
            return label;
        }
    }
}
```

`ProcessSettingsSection.cs`（押した工程の題・「自動に戻す」・候補・モジュールの枠・「ここで止める」）:

```csharp
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layout;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Side;
using Client.Ui.State.Text;
using Mooresmaster.Localization.Generated;
using UniRx;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Side
{
    /// <summary>
    /// 右の列の「押した工程の設定」
    /// Side column "settings of the selected process"
    /// </summary>
    public sealed class ProcessSettingsSection : IProductionPlannerSection
    {
        private readonly IProductionPlannerCommands _commands;
        private readonly ProductionMaterialPresenter _materials;
        private readonly IUiOsCursor _osCursor;
        private readonly VisualElement _root;
        private readonly VisualElement _body;
        private readonly CompositeDisposable _subscriptions = new();

        public ProcessSettingsSection(VisualElement side, IProductionPlannerCommands commands, ProductionMaterialPresenter materials, IUiOsCursor osCursor)
        {
            _commands = commands;
            _materials = materials;
            _osCursor = osCursor;
            _root = new VisualElement { name = "production-planner-process" };
            _root.AddToClassList("plan-side__process");
            _body = new GameScrollView("production-planner-process-scroll", GameScrollAxis.Vertical);
            _root.Add(TargetListSection.Heading(LocalizationKeys.Ui.ProductionPlanner.ProcessSettings));
            _root.Add(_body);
            side.Add(_root);
        }

        public void Render(PlanContext context, ProductionPlannerTab tab)
        {
            _subscriptions.Clear();
            _body.Clear();
            var shown = ProcessSettingsBuilder.TryBuild(context, out var settings);
            UiDisplay.SetShown(_root, shown);
            // silent-ok: 工程を押していない / 区画を隠したのが見えている
            if (!shown) return;

            // 素材の名前と、ここで止める（別ラインから供給）の切り替え
            // Material name and the "stop here (supplied by another line)" toggle
            var material = settings.Material;
            _body.Add(Label(_materials.Name(MaterialRefResolver.Resolve(material)), "plan-side__process-title"));
            var supplied = settings.Endpoint == ProcessEndpoint.Supply;
            var stopHere = new FormButton("production-planner-stop-here", new UiText(LocalizationKeys.Ui.ProductionPlanner.StopHere), supplied ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
            _subscriptions.Add(stopHere.OnClicked.Subscribe(_ => _commands.SetEndpoint(material, supplied ? ProcessEndpoint.Produce : ProcessEndpoint.Supply)));
            _body.Add(stopHere);

            // 候補（供給にしている間は薄く出し、押せば作る側へ戻して選ぶ）
            // Candidates (dimmed while supplied; picking one switches back to producing)
            var candidates = new VisualElement();
            candidates.AddToClassList("plan-side__candidates");
            candidates.EnableInClassList("plan-side__candidates--dimmed", supplied);
            // 先頭は「自動」の行（解放が進むと付け替わる）。候補を押すとその候補に手動で固定する
            // The first row is "Auto" (follows new unlocks); pressing a candidate pins it manually
            var auto = new FormButton("production-planner-candidate-auto", new UiText(LocalizationKeys.Ui.ProductionPlanner.AutoChoice), settings.IsAuto && !supplied ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
            auto.AddToClassList("plan-side__candidate");
            _subscriptions.Add(auto.OnClicked.Subscribe(_ => _commands.ChooseAuto(material, settings.AutoFittedModules)));
            candidates.Add(auto);
            for (var i = 0; i < settings.Candidates.Count; i++)
            {
                var row = settings.Candidates[i];
                var button = new FormButton($"production-planner-candidate-{i}", UiText.Empty, row.IsSelected && !supplied ? FormButtonVariant.Filled : FormButtonVariant.Subtle);
                button.AddToClassList("plan-side__candidate");
                button.Add(ProcessCandidateButton.Content(row, _materials));
                // 替えた先の機械の枠に収めたモジュールの列を一緒に送る（枠の少ない機械へ替えたら切り詰める。裁定「5件とも直す」の③）
                // Send the module list fitted to the new machine (trimmed for fewer slots; ruling item 3)
                var candidate = row.Candidate;
                var fitted = row.FittedModules;
                _subscriptions.Add(button.OnClicked.Subscribe(_ => _commands.ChooseCandidate(material, candidate, fitted)));
                candidates.Add(button);
            }
            _body.Add(candidates);

            // モジュールの枠（押すたびに 空→モジュール→…→空）
            // Module slots (each press cycles empty → modules → empty)
            if (0 < settings.ModuleSlotCount) _body.Add(ModuleSlots());

            #region Internal

            VisualElement ModuleSlots()
            {
                var slots = new VisualElement();
                slots.AddToClassList("plan-side__module-slots");
                for (var slot = 0; slot < settings.ModuleSlotCount; slot++)
                {
                    var guid = slot < settings.ModuleItemGuids.Count ? settings.ModuleItemGuids[slot] : System.Guid.Empty;
                    var button = new FormButton($"production-planner-module-{slot}", UiText.Empty, FormButtonVariant.Subtle);
                    button.AddToClassList("plan-side__module-slot");
                    if (context.Catalog.TryGetModule(guid, out var module))
                    {
                        var icon = new GameIcon { pickingMode = PickingMode.Ignore };
                        icon.AddToClassList("plan-side__icon");
                        icon.SetIcon(_materials.ItemIcon(module.ItemId), GameIconFallback.IdText);
                        button.Add(icon);
                    }
                    var index = slot;
                    _subscriptions.Add(button.OnClicked.Subscribe(_ => _commands.SetModules(material, ModuleSlotCycle.Next(settings.ModuleItemGuids, index, settings.ModuleSlotCount, settings.AllowQualityModule, context.Catalog.Modules).ToArray())));
                    slots.Add(button);
                }
                return slots;
            }

            #endregion
        }

        private static LocalizedLabel Label(UiText text, string className)
        {
            var label = new LocalizedLabel(text);
            label.AddToClassList(className);
            return label;
        }
    }
}
```

`ProductionMaterialPresenter.ItemIcon` は Task 5 で足してある。`ProcessSettingsSection.cs` は 165 行前後（`ToArray()` のため `using System.Linq;` は既にある）。供給の工程で候補を押したら、`ChooseCandidate`／`ChooseAuto` は終点を `Produce` に戻す（Task 5 の `ProductionPlannerCommands.ChooseCandidate`・`ChooseAuto` が `ProcessEndpoint.Produce` を入れている）。

`PlanSide.uss`:

```css
/* 右の列: 見出し・目標の行・ベルト・工程の設定 */
/* Side column: headings, target rows, belts, process settings */
.plan-side__heading {
    margin-top: var(--mantine-spacing-sm);
    margin-bottom: var(--mantine-spacing-xs);
}

.plan-side__target-row,
.plan-side__candidate-content,
.plan-side__module-slots {
    flex-direction: row;
    align-items: center;
}

.plan-side__target-row {
    margin-bottom: var(--mantine-spacing-xs);
}

.plan-side__icon,
.plan-side__candidate-icon {
    width: 24px;
    height: 24px;
    margin-right: var(--mantine-spacing-xs);
}

.plan-side__target-name {
    flex-grow: 1;
    flex-shrink: 1;
    overflow: hidden;
}

.plan-side__target-field {
    width: 72px;
}

.plan-side__belts {
    flex-direction: row;
    flex-wrap: wrap;
}

.plan-side__process {
    flex-grow: 1;
    min-height: 0;
}

.plan-side__process-title {
    font-size: var(--mantine-font-size-lg);
    -unity-font-style: bold;
}

.plan-side__candidate {
    margin-top: var(--mantine-spacing-xs);
}

.plan-side__candidates--dimmed {
    opacity: 0.5;
}

.plan-side__candidate-name {
    flex-grow: 1;
}

.plan-side__candidate-count {
    -unity-font-style: bold;
}

.plan-side__auto-badge {
    margin-left: var(--mantine-spacing-xs);
    font-size: var(--mantine-font-size-xs);
    color: var(--mantine-color-dimmed);
}

.plan-side__module-slot {
    width: 40px;
    height: 40px;
    margin-right: var(--mantine-spacing-xs);
}

/* 「＋目標を追加」で開く品目一覧。右の列の中で高さを抑えてスクロールさせる */
/* Item list opened by "+ Add target"; height-capped inside the side column and scrollable */
.plan-side__picker {
    margin-top: var(--mantine-spacing-xs);
}

.plan-side__picker-list {
    max-height: 240px;
    margin-top: var(--mantine-spacing-xs);
}

.plan-side__picker-row {
    margin-bottom: 2px;
}
```

`ProductionPlannerPresenter.Initialize` に 3 行:

```csharp
            view.AddSection(new Side.TargetListSection(view.SideColumn, _commands, materials, _osCursor));
            view.AddSection(new Side.BeltChoiceSection(view.SideColumn, _commands, materials));
            view.AddSection(new Side.ProcessSettingsSection(view.SideColumn, _commands, materials, _osCursor));
```

文言（CSV の末尾。`stopHere` は仮の文言。最終の文言は未決で、この 1 行の差し替えで済む。判断記録 D1）:

```csv
ui.productionPlanner.targets,Targets (per minute),Targets (per minute),目標（毎分）,Ziele (pro Minute),목표(분당)
ui.productionPlanner.addTarget,+ Add target,+ Add target,＋目標を追加,+ Ziel hinzufügen,+ 목표 추가
ui.productionPlanner.beltType,Belt type,Belt type,ベルトの種類,Bandtyp,벨트 종류
ui.productionPlanner.beltAuto,Auto ({name}),Auto ({name}),自動（{name}）,Automatisch ({name}),자동({name})
ui.productionPlanner.processSettings,Selected process,Selected process,押した工程の設定,Ausgewählter Prozess,선택한 공정
ui.productionPlanner.stopHere,Stop here (supplied by another line),Stop here (supplied by another line),ここで止める（別ラインから供給）,Hier stoppen (von anderer Linie geliefert),여기서 멈춤(다른 라인에서 공급)
ui.productionPlanner.autoBadge,Auto pick,Auto pick,自動で選ばれる,Automatische Wahl,자동 선택
ui.productionPlanner.autoChoice,Auto (newest unlocked),Auto (newest unlocked),自動（解放済みで最新）,Automatisch (neueste freigeschaltete),자동(해금된 최신)
ui.productionPlanner.targetSearchPlaceholder,Search items,Search items,品目を検索,Gegenstände suchen,아이템 검색
ui.productionPlanner.targetPickerEmpty,No items can be added,No items can be added,追加できる品目はありません,Keine Gegenstände hinzufügbar,추가할 수 있는 아이템이 없습니다
ui.productionPlanner.beltLockedFixed,{name} (locked; calculating with auto),{name} (locked; calculating with auto),{name}（未解放・自動で計算中）,{name} (gesperrt; automatisch berechnet),{name}(미해금·자동으로 계산 중)
```

`_CompileRequester.cs` の `dummyText` を `PP-2026-12-02-8` に。

- [x] **Step 5: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^(?!.*\.Calculation\.V8).*(?:ProcessSettingsBuilder|ModuleSlotCycle|TargetPickerRowsBuilder|ProductionPlannerCommands|ProductionPlannerSideColumn|ProductionPlanModule|ProductionPlanner|UiThemeImportBundle)"`
Expected: ErrorCount 0 / 全 PASS

- [x] **Step 6: コミットする**

```bash
git add moorestech_client "Localization/localization.csv"
git commit -m "生産計画の右の列（目標・ベルトの種類・工程の候補とモジュールとここで止める）を足す"
```

### Task 9: unityプレイ録画テスト（レシピビューアから開く・箱を動かす・ここで止める・4 つのタブ・Esc と右短押しで閉じる）

L1・L3 では実入力（Tab・クリック・左ドラッグ・右短押し・右ドラッグ・Esc）と、全員へ放送が戻って画面に出るまでの通しが確かめられない。プレイテスト DSL で通す。

**Files:**
- Create: `.agents/skills/unity-playmode-recorded-playtest/scenarios/uitk/production-planner/uitk-production-planner.cs`

**Interfaces:**
- Consumes: `PlaytestRunner.Run`・`PlaytestDriver`（`PressKey`・`ClickUi`・`HoverUi`・`UntilUiElement`・`WaitUiState`・`Until`・`Screenshot`・`RightShortClick`・`RightDrag`・`Note`・`Assert`・`UnlockBlock`・`RunOnServer`）、`SemanticInput.MouseButtonDown/MouseGlideTo/MouseButtonUp/CurrentMousePosition`、`PlaytestItemOps.ResolveItemId(string)`、`PlaytestUiElementOps.FindUi(string)`、Task 4 の `ClientProductionPlanStore`、Task 5〜8 の testid
- Produces: 録画・スクショ 8 枚・`result.json`

- [ ] **Step 1: シナリオを書く**

```csharp
// 生産計画: レシピビューアから開く→箱を動かす→ここで止める→4つのタブ→右ドラッグは閉じない→右短押しとEscでインベントリへ
// Production planner: open from the recipe viewer -> move a box -> stop here -> four tabs -> right drag keeps it open -> right short press and Esc return to the inventory
// run-scenario.sh ./moorestech_client <このファイル> で流す
// Run with run-scenario.sh ./moorestech_client <this file>
using System.Linq;
using Client.Game.InGame.Context;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Game.InGame.UI.UIState;
using Client.Playtest;
using Client.Playtest.Input;
using Client.Playtest.Operations;
using Client.Playtest.Operations.Ui;
using Game.Context;
using Game.UnlockState;
using UnityEngine;
using UnityEngine.InputSystem;
using VContainer;

// 計画の目標にする品目（開始時に解放済み）と、それを作る機械・レシピ（ピン 09e983db のマスタでは開始時に未解放なのでサーバーで解放する）
// Target item (unlocked at start) and the machine and recipe that make it (locked at start in the 09e983db master, so unlock them server-side)
const string TargetItemName = "砕いた石材";
const string CrusherBlockName = "原始的な粉砕機";
var crushRecipeGuid = System.Guid.Parse("38a31836-436b-4b09-9c36-912eff32d861");

var options = new PlaytestRunOptions { Record = true };
return PlaytestRunner.Run("uitk-production-planner", options, async p =>
{
    // 背景Editorでも注入入力が届くよう焦点無視へ切り替える（前例 uitk-research-train）
    // Ignore focus so injected input reaches a background Editor (precedent uitk-research-train)
    InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
    InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
    SemanticInput.EnsureDevices();
    InputSystem.EnableDevice(Keyboard.current);
    InputSystem.EnableDevice(Mouse.current);
    PlaytestGameViewOps.BringToFront();
    await p.Until(() => 0f < Time.timeScale, 10f, "Recorderの初回フレーム取得でtimeScaleが戻る");
    await p.SetupDebugEnvironment(new PlaytestEnvironmentConfig());
    await p.SkipOpeningSkitUntilLeftStory();
    await p.ExitToGameScreen();
    var store = ClientDIContext.DIContainer.DIContainerResolver.Resolve<ClientProductionPlanStore>();

    // 粉砕機と、石→砕いた石材のレシピを解放する（解放はクライアントへイベントで届く）
    // Unlock the crusher and the stone -> crushed stone recipe (the unlock reaches the client as an event)
    await p.UnlockBlock(CrusherBlockName);
    await p.RunOnServer("粉砕のレシピを解放する", () => ServerContext.GetService<IGameUnlockStateDataController>().UnlockMachineRecipe(crushRecipeGuid));
    var clientUnlock = ClientDIContext.DIContainer.DIContainerResolver.Resolve<IGameUnlockStateData>();
    await p.Until(() => clientUnlock.MachineRecipeUnlockStateInfos.TryGetValue(crushRecipeGuid, out var info) && info.IsUnlocked, 10f, "粉砕のレシピの解放がクライアントへ届く");

    // 1. インベントリ→レシピビューアで品目を選び「生産計画に追加」
    // 1. Inventory -> pick the item in the recipe viewer -> "Add to production plan"
    p.Note("レシピビューアから生産計画を開く");
    var itemId = PlaytestItemOps.ResolveItemId(TargetItemName);
    await p.PressKey(Key.Tab);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 15f);
    await p.ClickUi($"item-list-cell-{itemId.AsPrimitive()}");
    await p.ClickUi("recipe-viewer-add-to-plan");
    await p.WaitUiState(UIStateEnum.ProductionPlanner, 10f);
    await p.Until(() => store.Plans.Value.Count == 1 && store.Plans.Value[0].Targets.Count == 1, 10f, "サーバーから計画が 1 件戻る");
    var plan = store.Plans.Value[0];
    var target = MaterialKey.Item(plan.Targets[0].ItemGuid);
    await p.UntilUiElement($"plan-node-{target.ToNodeKey()}", 10f);
    p.Assert(!(await PlaytestUiElementOps.FindUi("inventory-panel")).Visible, "持ち物パネルは出ない");
    p.Assert(1 < NodeCards().Count, "目標の箱と、その材料の箱が出る（機械のレシピで作れる品目）");
    await p.Screenshot("01-graph");

    // 2. 目標の箱を左ドラッグで右へ動かす → 位置がサーバーへ保存される
    // 2. Left-drag the target box to the right -> the position is saved on the server
    p.Note("箱をドラッグで動かす");
    await p.HoverUi($"plan-node-{target.ToNodeKey()}");
    SemanticInput.MouseButtonDown(0);
    await SemanticInput.MouseGlideTo(SemanticInput.CurrentMousePosition() + new Vector2(160f, 0f), 0.5f);
    SemanticInput.MouseButtonUp(0);
    await p.Until(() => store.Plans.Value[0].TryGetNodePosition(target, out _), 10f, "箱の位置が計画に保存される");
    await p.Screenshot("02-moved");

    // 3. 材料の箱を押して設定を開き「ここで止める」
    // 3. Tap an input box to open its settings and press "stop here"
    p.Note("材料の工程をここで止める");
    var input = FirstInputKey();
    p.Assert(input != null, "目標の材料の箱がある");
    await p.ClickUi($"plan-node-{input}");
    await p.UntilUiElement("production-planner-stop-here", 10f);
    await p.Screenshot("03-process-settings");
    await p.ClickUi("production-planner-stop-here");
    await p.Until(() => store.Plans.Value[0].Processes.Any(s => s.Endpoint == ProcessEndpoint.Supply), 10f, "工程が供給になる");
    await p.Screenshot("04-stopped");

    // 3b. 「＋目標を追加」で画面の中の品目一覧を開き、先頭の品目を目標に足す
    // 3b. Open the in-screen item list with "+ Add target" and add the first item as a target
    p.Note("画面の中の一覧から目標を足す");
    await p.ClickUi("production-planner-target-add");
    await p.UntilUiElement("production-planner-target-picker", 5f);
    var pickRow = UnityEngine.UIElements.UQueryExtensions.Q(Client.Ui.Foundation.Root.GameUiRoot.Instance.GetRootElement(), className: "plan-side__picker-row");
    p.Assert(pickRow != null, "解放済みで機械か採掘で作れる品目が一覧に並ぶ");
    await p.Screenshot("04b-target-picker");
    await p.ClickUi(pickRow.name);
    await p.Until(() => store.Plans.Value[0].Targets.Count == 2, 10f, "選んだ品目が目標に加わる");

    // 4. 合算一覧（電力も表示）・ツリー・原料表
    // 4. Merged list (with power), tree and raw-material tabs
    p.Note("4 つのタブ");
    await p.ClickUi("production-planner-tab-merged");
    await p.UntilUiElement("production-planner-merged-total", 5f);
    await p.ClickUi("production-planner-show-power");
    await p.Screenshot("05-merged-with-power");
    await p.ClickUi("production-planner-tab-tree");
    await p.UntilUiElement("production-planner-tree-rows", 5f);
    await p.Screenshot("06-tree");
    await p.ClickUi("production-planner-tab-raw");
    await p.UntilUiElement("production-planner-raw-rows", 5f);
    await p.Screenshot("07-raw");

    // 5. グラフで右ドラッグしても閉じない／右短押しでインベントリへ
    // 5. A right drag on the graph does not close it; a right short press returns to the inventory
    p.Note("右ドラッグは閉じず、右短押しで閉じる");
    await p.ClickUi("production-planner-tab-graph");
    await p.HoverUi("production-planner-viewport");
    await p.RightDrag(new Vector2(80f, 0f));
    await p.WaitSeconds(0.5f);
    p.Assert(ClientDIContext.DIContainer.DIContainerResolver.Resolve<UIStateControl>().CurrentState == UIStateEnum.ProductionPlanner, "右ドラッグでは閉じない");
    await p.RightShortClick();
    await p.WaitUiState(UIStateEnum.PlayerInventory, 10f);

    // 6. もう一度開き、Esc でインベントリへ（同じ品目は目標を増やさない）
    // 6. Open again and press Esc (the same item does not add another target)
    p.Note("Esc で閉じる");
    await p.ClickUi($"item-list-cell-{itemId.AsPrimitive()}");
    await p.ClickUi("recipe-viewer-add-to-plan");
    await p.WaitUiState(UIStateEnum.ProductionPlanner, 10f);
    p.Assert(store.Plans.Value[0].Targets.Count == 2, "同じ品目は目標を増やさない（3b で足した 1 件と合わせて 2 件のまま）");
    await p.PressKey(Key.Escape);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 10f);

    #region Internal

    // 目標の箱へ入る矢印の出どころ（材料）のキー
    // Key of the source (input) of an arrow entering the target box
    string FirstInputKey() => NodeCards().Select(c => c.name.Substring("plan-node-".Length)).FirstOrDefault(key => key != target.ToNodeKey());

    // 画面に出ている工程の箱
    // Process boxes currently on screen
    System.Collections.Generic.List<UnityEngine.UIElements.VisualElement> NodeCards() => UnityEngine.UIElements.UQueryExtensions.Query(Client.Ui.Foundation.Root.GameUiRoot.Instance.GetRootElement(), className: "plan-node-card").ToList();

    #endregion
});
```

`RightDrag` が押す位置はその時のマウス位置なので、直前の `HoverUi("production-planner-viewport")` で グラフの上に置く（`NodeGraphView` の根の `name` は `<prefix>-viewport`）。品目と機械はピン 09e983db の `moorestechAlphaMod_8` で確かめた（`砕いた石材` は `initialUnlocked: true`、作るレシピ 2 つは開始時に未解放で、`原始的な粉砕機` のレシピ `38a31836-…` を解放する）。

- [ ] **Step 2: マスタのピン worktree を用意して流す**

Run:

```bash
git -C /Users/sakastudio/hermes-agent/data/repos/moorestech_master worktree add /Users/sakastudio/hermes-agent/data/worktrees/moorestech_master/pin-09e983db 09e983dbbef429db7a35765fa11b2bdf9b317baa
SKILL=.agents/skills/unity-playmode-recorded-playtest
SCRATCH="$PWD/moorestech_client/PlaytestResults/scratch"
mkdir -p "$SCRATCH" && cp "$SKILL/scenarios/uitk/production-planner/uitk-production-planner.cs" "$SCRATCH/"
uloop control-play-mode --project-path ./moorestech_client --action stop
"$SKILL/scripts/run-scenario.sh" ./moorestech_client "$SCRATCH/uitk-production-planner.cs"
```

Expected: `result.json` が成功、スクショ 8 枚と録画ができる。録画を見て、⑦「＋目標を追加」で右の列に検索つきの品目一覧が開く、①持ち物・ホットバーが出ていない、②箱は機械のアイコン・台数と素材名が大きく毎分が小さい、③矢印に「N/分」と「ベルト N本」、④合算一覧で機械がアイコンだけ・電力の列は「電力も表示」の後だけ、⑤ツリーが L 字と字下げ、⑥ドラッグした箱が離した位置に残る、を目で確かめる。mac mini の Editor が埋まっていれば `~/bin/winunity play feat/production-planner .agents/skills/unity-playmode-recorded-playtest/scenarios/uitk/production-planner/uitk-production-planner.cs`（push 済みであること）。作ったワールドは作業の終わりに `list-work-saves.sh` で探して消す。

- [ ] **Step 3: コミットする**

```bash
git add .agents/skills/unity-playmode-recorded-playtest/scenarios/uitk/production-planner/uitk-production-planner.cs
git commit -m "生産計画画面のunityプレイ録画テストのシナリオを足す"
```

### Task 10: 全ブランチレビュー

- [ ] 必ずmoores-code-reviewスキルで全ブランチレビューを実行すること（自動実行・ゴール文言による省略不可）
- [ ] レビュー指摘の反映がソースの判定経路・条件式・その評価時点に触れたら、Task 9 の unityプレイ録画テストを反映後のバイナリで再実施してから完了とする（ユニットテスト通過・ログ無音は代替にならない）

### Task 11: PR 作成

- [ ] セッション終了可能状態にすること: pr-createスキルでPRを作成し、masterとのコンフリクトがあればmasterをマージして解消・コンパイル確認のうえpushする（解消の実作業はpr-create経由でopus subagentに委譲される）。全作業がコミット・push済みで、このセッションをそのまま閉じてもPRがマージ可能な状態になっていることを確認して終える。全実装タスク完了＝完了ではない。PR未作成のまま終わるのはplan未完了である。
- [ ] PR 本文の先頭行は報告ページ `https://review.moores.tech/pr/<PR番号>/report/` の h1 見出しだけにし、Task 9 の録画とスクショは `~/hermes-agent/data/services/pr-review/publish/README.md` の手順でそこへ載せる（この環境の pr-create の規約。委譲プロンプトにも引き継ぐ）

---

## 判断記録（ADR）

ユーザーの裁定は `docs/adr/0108-production-planner-screen.md` と `.decisions/2026-12-02-生産計画*` が正本。ここに書くのは、それを実装へ落とすときに plan 側で決めたこと。

ユーザーの原文（依頼）:
- 「recipe-chain-machine-count やhttps://satisfactory-calculator.com/ja/planners/productionこういうのをゲーム内で行える画面が欲しい。使用する機械はデフォルトでは解禁されてる中で最も新しい機会を自動で選定してつかう」
- 「あそれと、ベルト/コンベア律速も表示したい」
- 画面案への赤入れ: 「タブでいろんなビューで見れるようにして」「これいらない」「機械にもアイコンを出して、機械の方はアイコンのみ」「電力は表示するときだけ表示」「毎分は小さく」「台数とアイテム名が大事だからそこを大きくして」「L + インデントビューも欲しい」「ここで止める　以外の文言を考えたい / 意味分からん」
- 画面案 第3版に: 「いったんそれでok」

- **D1 「ここで止める」の文言は未決のまま仮の文言で出す（未決事項。ユーザーが文言を決める。実装の分岐ではないので分岐の数には数えない）。** 原文「ここで止める　以外の文言を考えたい / 意味分からん」に対し最終の文言は決まっていない。仮に「ここで止める（別ラインから供給）」で実装し、`Localization/localization.csv` の `ui.productionPlanner.stopHere` の 1 行（日英独韓）だけで差し替えられるようにした。工程の箱に出る「供給 N/分」（`ui.productionPlanner.supplied`）と合算一覧の「供給」（`suppliedShort`）も同じ言い方に揃える必要があるため、差し替えのときはこの 3 行を一緒に見る。PR 本文の「決めてほしいこと」に載せる。
- **D2 目標は画面の中の検索つき品目一覧から選んで足す（ユーザー裁定）。** 出所: ユーザー 2026-12-02 選択「画面の中で品目を選ぶ」（推奨の「レシピビューアからだけ」は却下された。`.decisions/2026-12-02-生産計画の目標は画面の中の品目一覧から選んで足す.md`）。「＋目標を追加」は右の列に `TargetPickerPanel`（検索欄・品目の行・該当なしの文）を開け閉めし、行を押すと `IProductionPlannerCommands.AddTarget(itemGuid)` で足して閉じる。並べるのは解放済みで、解放済みの機械のレシピか採掘機・ポンプで作れる品目（`ProductionCatalog.CanBeTarget`）のうち、まだ目標でないもの。足せるかの判定は一覧（`TargetPickerRowsBuilder`）とコマンド（`ProductionPlanEditGuard.TryAcceptTarget`）が同じ `CanBeTarget` を使い、一覧に出た品目が押して拒否されることはない（拒否されるのは上限だけ）。検索語は View の中だけで持ち、計画にもセッションにも入れない。却下: 「＋目標を追加」でインベントリへ戻る形（ユーザーが却下）。
- **D3 持ち物を出さず舞台いっぱいにする（ユーザー裁定。visual-vocabulary §1 の例外）。** 出所: ユーザー 2026-12-02 選択「出さない・画面いっぱい」（`.decisions/2026-12-02-生産計画の目標は画面の中の品目一覧から選んで足す.md`）。画面案 第3版（「いったんそれでok」）は舞台いっぱいの 1 枚で、グラフと右の列を同時に見るために持ち物の列を置かない。全画面の UI は研究だけという §1 の規則に対する例外として `visual-vocabulary.md` に 1 行記帳する。却下: 研究と同じく持ち物を出す（グラフの幅が半分になる）。
- **D4 グラフは共有部品 `NodeGraphView` に opt-in で足す。** 箱のドラッグ（`EnableNodeDrag()`・`OnNodeMoved`）と矢印の中点のラベル（`NodeGraphEdgeLabel`）は、呼んだ View だけが使う。研究・チャレンジは呼ばないので振る舞いは変わらず、既存の L1 が通ることで確かめる。却下: 生産計画専用のグラフ部品（パン・ズーム・慣性を複製することになる）。矢じりは描かない（既存の線の描き方を変えず、向きは「左が材料・右が使う側」の配置で読む）。
- **D5 自動選定は保存しない。** 原文「デフォルトでは解禁されてる中で最も新しい機会を自動で選定」。自動の工程は計画に何も書かず、開くたびに今の解放状態で選び直す。手動で選んだ工程だけ `ManualRecipeChoice`／`ManualSourceChoice` として保存する。自動へ戻すのは候補とは別の「自動」の行で、候補を押すと（自動が選ぶものと同じ候補でも）その候補に手動で固定する（D20）。
- **D6 電力は切り上げた台数 × 定格で出す（ユーザー裁定）。** 出所: ユーザー 2026-12-02 選択「切り上げた台数で数える」（`.decisions/2026-12-02-生産計画の目標は画面の中の品目一覧から選んで足す.md`）。2.4 台の工程は 3 台置くので、電力・トルクは 3 台分（`ceil(count) × 定格 × モジュールの倍率`）。却下: 小数の台数 × 定格（実際に置く台数とずれる）。実機の稼働率（端数の台が止まっている時間）は計算しない。
- **D7 ベルトは「直進・出口 1 つ」のうち `sortPriority` 最大を既定、計画ごとに 1 種で固定できる。** 固定したベルトが未解放に戻ったら、計算は既定へ落としてログを出し、右の列は計画の記録どおりその固定の行を「名前（未解放・自動で計算中）」として選ばれた印つきで出す（「自動」の行には印を付けない。裁定「5件とも直す」の①。選ばれた印は計算の結果でなく計画の記録から付けるので、表示と計画が食い違わない）。歯車ベルトは定格回転を仮定。
- **D8 編集の応答は成否だけ、一覧は放送で届ける。** 拒否（名前が長い・計画が多すぎる・消された計画）をトーストに出すため、編集プロトコルは結果コードを返す。変更後の一覧は送り手を含む全員へ放送し、クライアントの写しはエコーだけが書く（楽観更新しない）。
- **D9 サーバーはマスタの Guid を検証しない。** 計画に入る Guid がマスタから消えても計画は残し、クライアントが「解決できない素材」と出してログに残す。ステップ・検証で `MasterHolder` を引かない（セーブ移行の規約と同じ理由）。
- **D10 同時編集は後勝ち。** 2 人が同じ計画を同時に編集したら、後に届いた計画全体で上書きする。版の番号による衝突検知はしない（計画は数件・編集は手で行う頻度のため）。
- **D11 編集は各メソッドが直に書き、編集関数を委譲で渡さない。** `ProductionPlannerCommands` の各操作は「選択中の計画を取る→`ProductionPlanEditing` で編集した計画を作る→`Send`」を自分で書く。AGENTS.md の `Func<>` 禁止は `Action` やカスタム delegate への置き換えも逃げとして禁じているため、共通化は `TryGetSelected` と `Send` の 2 つの private メソッドに留めた。上の帯のボタンも `Action` を受ける組み立て関数を作らず、ボタンごとに購読する。
- **D12 入口のボタンはアイテムを選んでいれば常に出し、目標にできない品目はコマンドが理由のトーストで止める。** レシピビューアの品目一覧は解放済みだけを並べるが、手作りだけの品目（v8 では石器・石の斧）も並ぶ。View で判定して出し分けると、解放状態の購読を View に持ち込むことになるため、判定は `ProductionPlanEditGuard.TryAcceptTarget`（画面の中の一覧と共用）の 1 か所に置いた。入口コマンドは `IGameUnlockStateData` を直に見ず、`IProductionCatalogLookup` から今のカタログを引く。
- **D13 グラフの VM（State）は素材をマスタで引かない。** `PlanGraphBuilder` は `MaterialKey` だけを持ち、画像と名前の引き当て（`MaterialRefResolver`）は View で行う。L0 のテストをマスタから切り離すため。
- **D14 同じ 2 つの箱の間に入力と副産物の矢印が両方あるとき、線は 1 本でラベルは重なる。** v8 マスタにその形は無い。出てきたらラベルをずらす。
- **D15 目標の毎分は入力欄を離れたとき・Enter で送る。** 打鍵ごとに送ると計画全体を何度も全員へ放送し、エコーで欄が作り直されて入力中のカーソルが飛ぶため。
- **D16 「電力も表示」は保存しない画面の選択。** タブ・選んだ計画・押した工程・電力の表示は `ProductionPlannerSession` だけが持ち、セーブにもサーバーにも載せない（全員で共有するのは計画の中身だけ）。
- **D17 モジュールは枠を押すたびに「空→解放済みモジュール→…→空」と送る。** 1 枠に積める数はスタック上限いっぱいとして計算する（Task 2）。保存は枠の数だけの Guid の列で、空の枠は `Guid.Empty`、全部空に戻ったら空の列（既定）。サーバーの検証はモジュールに限り `Guid.Empty` を通す（`IsGuidOrEmptySlot`）。品質を受けない機械（`AllowQualityModule` が偽）では品質モジュールを送りの候補から外し、計算でも効かせない（ゲームの `VanillaMachineModuleInventory.IsModuleEffective` と同じ）。却下: 枠ごとのドロップダウン（共有部品に無く、v8 のモジュールは数種のため送りで足りる）。
- **D18 ツリーの台数は使い先の取り分。** 同じ素材を 2 か所で使えば行を分け、行の台数は「その使い先へ流れる毎分 ÷ その工程の総生産 × 工程の台数」。循環はたどりかけた素材で止めて「（循環）」と出し、400 行で打ち切ってログを出す。
- **D19 閉じ方は研究と同じ形、閉じ先はインベントリ。** Esc と右短押し（画面全体が UI なので UI の上でも閉じる）。右ドラッグは閉じない（右短押しの判定から外れる。`UiPressGesture` は左ボタンしか受けないので、右ドラッグでパンはしない）。左ドラッグはグラフのパン・箱の移動に使う（Task 9 で確かめる）。
- **D20 「自動」は候補とは別の行にする。** R7「「自動」の候補を選ぶと自動へ戻る」に合わせ、候補の一覧の先頭に「自動（解放済みで最新）」の行を置き、その下の候補はどれを押しても（自動が選ぶものと同じ先頭の候補でも）手動で固定する。自動が今選んでいる候補には「自動で選ばれる」の印を付ける。却下: 先頭の候補を押すと自動へ戻る形（今の最新を手動で固定できない）。

- **D21 同じレシピに解決された素材どうしは稼働量を共有する（反証 C2）。** 1 回で 2 つ出すレシピ（v8 の精密切断機・シリコンダイ Lv1/Lv2 の組）の両方の出力が需要に乗ると、素材ごとに稼働量を持つ形では互いの副産物を充当し合い、必ず未収束になる。`DemandSolver` は、同じレシピ Guid に解決された素材を「先に需要が見つかった素材（持ち主）」の稼働量 1 本にまとめ、各素材の必要回数の最大を採る。自分と同じレシピからの副産物（`ownRecipeCredit`）は需要から引かない。箱は素材ごとに 1 つのまま（R15）で、機械と電力は持ち主の箱だけが数え、もう一方の箱は副産物の矢印で賄われる（二重に数えない）。却下: 素材ごとの稼働量のまま副産物の充当を後回しにする（循環の一種として未収束が残る）。Python への逐語移植で v8 の 2 組が収束することを確かめた。
- **D22 自動選定は採ると循環する再生レシピを飛ばす（ユーザー裁定。反証 J1）。** 出所: ユーザー 2026-12-02 自由記述「再生レシピかどうか自動チェックし、ループに陥るなら採用しない」（`.decisions/2026-12-02-生産計画の自動選定は採ると循環するレシピを除いて次の候補を選ぶ.md`）。`RecyclingRecipeFilter.FeedsWithoutConsuming` が、候補の入力から遡れる素材のうち「その素材を食わずに得られるもの」を不動点で求め、入力が全部そこに入らない候補は `ProcessResolver.ResolveAuto` が飛ばす。判定は生産カタログだけで決まり（計画に依らない）、マスタに印は足さない。手動では選べる。全候補が循環する素材は先頭を採って `LogWarning` を出し、需要が回り続ければ既存の「レシピが循環して計算が収まりません」の帯で見える（黙らない）。v8 全解放の試算で、判定なしは 69 品目中 13 品目が未収束、判定ありは 0（ピン 09e983db と 4e5f167f の両方）。自動の選択が変わるのは銅板・空気タンク・ゼオライトの 3 品目。実機での確認は `ProductionPlanV8ConvergenceTest`。部分解放でもすり抜けないよう、作り方の無い素材は得られると数えず、入力からその素材へ戻る道が無い候補は判定にかけず順位どおり採る（agent前提。再検査 W1: 作り方の無い素材を得られると数えると、判定は「その素材を経る経路で賄える」とした一方で自動が別の経路を選び、v8 全解放から 電気炉の「砂＋石炭→金属シリコン」と EUV の「1層→2層パターンウェハ」を外すと金属シリコンが判定を通ったまま未収束になった。手で組んだ `PartialRegen` のテストで閉じる）。帰結: 部分解放で、上位の候補がその素材へ戻る道を持ち、それ以外の入力の道が未解放で止まるときは、下位の候補を採ることがある（ランダムな部分解放 300 通りの試算で 1 種〈失敗したパターンウェハ〉。新しい判定で選んだ側を目標にした計算は収束した）。素材へ戻る道の無い候補を順位どおり採る点は `ProcessResolverTest.素材へ戻る道の無い候補は入力に作り方が無くても順位どおり採る` で閉じる（作り方の無い素材を得られないと数えるだけだと、未解放の入力を持つ上位の候補が飛ばされ、試算で未収束が 448→1008 目標に増えた）。反証の報告が勧めた「空タンク＋酸素を目標にすると収束する」テストは書かない（空タンクは満タンを食う工程からしか作れず、外から得る道が無いので正しく未収束になる。試算で確かめた）。
  実装時の確認: 素材 A と B の両方に採取手段があっても、候補を個別に判定するだけでは互いを使う上位レシピを両方採って未収束になった。素材 Guid・種別の安定順で候補を確定し、確定済みの素材は実際に選んだ経路から循環を検査する。需要計算の前に行い、候補表示と計算は同じ選定結果を使う。Unity の回帰テストで修正前は未収束、修正後は採取と変換に分かれ収束。

- **D23 選んでいる計画の導出は `ProductionPlannerSelection.TryResolve` の 1 か所（ユーザー裁定。Phase 2.6 強7）。** 出所: ユーザー 2026-12-02 選択「先頭を選ぶ形に直す」。選択が無い・消えた（他者の削除）ときは先頭の計画を選んだことにする。画面の VM・`ProductionPlannerCommands.TryGetSelected`・`ProductionPlannerPlanListCommands.TrySelected`・`ProductionPlannerEntryCommands.SelectedOrNew` が全部ここを通るので、見えている計画と編集される計画が食い違わない。弱3・弱5・弱10(d) も同じ修正で閉じる。却下: 選択が消えたら空の画面に戻す（ユーザーが却下）。
- **D24 上限と目標の可否は送る前に `ProductionPlanEditGuard` で弾く（ユーザー裁定。Phase 2.6 弱7・反証 W5）。** 出所: ユーザー 2026-12-02 選択「5件とも直す」の②。名前の長さ・計画の数・目標の数・目標にできるか（未解放／機械で作れない）を、作る側（`ProductionPlannerPlanListCommands`・`ProductionPlannerCommands.AddTarget`・`ProductionPlannerEntryCommands`）で理由つきのトーストとログにする。数はサーバーの `ProductionPlanValidator` の定数を読み、写さない（サーバーの検証は最後の砦として残す）。拒否理由を 3 つ足す（`ProductionPlanTargetNotProducible`・`ProductionPlanTargetsFull`・`ProductionPlanNameTooLong`）。モジュールの数はサーバーの上限 16 で枠の数を頭打ちにする（`ProcessSettingsBuilder.CappedSlots`。超える機械はログ）。表示する枠の数と、候補・自動へ送る列を収める枠の数（`FitModules` の `slotCount`）は同じ頭打ちの数を使う（再検査 W4: 表示だけ頭打ちにすると、17 枠以上の機械で送った列がサーバーで拒否される。v8 の最大は 4 枠なので今は起きない）。
- **D25 機械を替えるとモジュールを枠に収める（ユーザー裁定。Phase 2.6 弱8・反証 W1）。** 出所: ユーザー 2026-12-02 選択「5件とも直す」の③。`ProcessMachineMath.FitModules` が、替えた先の機械の枠の数に切り詰め、品質を受けない機械では品質モジュールを空の枠にし、全部空なら空の列（既定）にする。右の列の VM が候補ごとに収めた列を持ち、`ChooseCandidate(material, candidate, fittedModules)`／`ChooseAuto(material, fittedModules)` がそれを送る。自動の機械が解放で替わったときに枠を超えた分は、計算（`ProcessModifiers.From`）が数えず、空でないモジュールを捨てたときだけログを出す（空の枠だけが余った列で計算のたびにログが出ないように。再検査 W5。次に工程を触ったときに収めた列で上書きされる）。
- **D26 ドラッグ中に作り直しが来ても箱は指に付いたまま（ユーザー裁定。Phase 2.6 弱9）。** 出所: ユーザー 2026-12-02 選択「5件とも直す」の④。`NodeGraphNodeDragger` が動かし中の箱のキーを覚え、`SetGraph` の作り直しの直後に `ReapplyAfterRebuild` で動かした分を足し直す。離せば動かした分だけの位置が流れ、取消なら保存位置へ戻る。作り直しで箱が消えたら、離したときに `End` が「消えた」をログに出す（既存どおり）。
- **D27 台数・切り上げ・機械の引き当ては `ProcessMachineMath` の 1 か所（ユーザー裁定。Phase 2.6 弱10(a)(b)(c)(e)）。** 出所: ユーザー 2026-12-02 選択「5件とも直す」の⑤（右の列の候補の台数をグラフと同じ計算に）。グラフの箱・表の欄・右の列の候補・電力・ベルト本数・副産物の毎分が全部ここを通る。`Calculation/` が 10 ファイルで満杯なので `Calculation/Rules/` に置き、名前空間は親と同じにした（`RecyclingRecipeFilter` も同じ）。
- **D28 200 行を超えた既存の登録ファイルには足さない（反証 W0）。** `GameplayServiceRegistration.cs`（202 行）と `MainGameInteractionRegistration.cs`（215 行）は既に 200 行を超えている。データストアの登録は新設 `ProductionPlanServiceRegistration.cs`（前例 `OrbitServiceRegistration.cs`）に置いて `MoorestechServerDIContainerGenerator` から 1 行で呼び、`ProductionPlannerState` の登録は Task 5 の `ProductionPlannerGameUiRegistration.cs` に置く。既存ファイルを割る作業はこの PR では行わない（帰結: 2 ファイルの 200 行超えは残るが、この PR では 1 行も増やさない）。
- **D29 レシピビューアの「生産計画に追加」は残す。** 裁定は画面の中に品目一覧を作ることで、ADR 0108 の「レシピビューアから開く」入口を取り消していない。レシピを見ている最中にそのまま目標へ足す近道として残し、判定は画面の中の一覧と同じ `ProductionPlanEditGuard` を通す。却下: ボタンを消して画面の中の一覧だけにする（ADR の入口が無くなり、画面を開く手段がメニューに無くなる）。
- **D30 カタログの出力はサーバーと同じく count だけを数える（反証 W2）。** サーバーの `MachineOutputFactoryUtil` は出力の `percent` を使わないので、`ProductionCatalogFromMaster` も `percent` を掛けない。
- **D31 マスタ生成物の型は実コードに合わせて書いた（反証 W4）。** 採掘・ポンプは `MineSettings.items`／`GenerateFluid.items` を回し、`SortPriority` の欠損はスキーマの既定 0 に依る（`?? 0` の理由をコメントに書いた）。
- **D32 セーブ移行の実ロード検証を Task 3 Step 8 に入れた（反証 W3）。** `moorestech-save-migration` スキルの `load_test.cs` で版 12 の実セーブが `LOAD OK` になることを確かめる。
- **D33 配置の注目点 1: 右短押しを UI の上でも閉じる。** `ProductionPlannerState` は `TryConsumeShortPressOutsideUi(false)` を渡す唯一の場所になる。R2「画面のどこでも」の裁定に従い、この 1 か所だけの例外にする（`RightShortPressInputService` に入口を足すほどの用途が他に無い）。PR の注目点に載せる。
- **D34 配置の注目点 2: 共有部品 `NodeGraphView` の公開 API が増える（D4）。** 研究・チャレンジは呼ばないので振る舞いは変わらない（死活表で確認）。PR の注目点に載せる。
- **D35 配置の注目点 3: 持ち物を出さない全画面 UI。** D3 のとおりユーザー裁定済み。
- **D36 配置の注目点 4: 生産カタログの組み直しが購読の登録順に頼る。** 前例 `UnlockedMachineRecipeSource.cs` と同じ形で、直すなら `ClientGameUnlockStateDatastore` 側に「反映後」の通知を置く必要があり本 PR の範囲外（帰結: 前例と同じ発火順への依存が 1 か所増える）。
- **D37 配置の注目点 5: 編集の結果コードを `Game.ProductionPlan` に置く。** そのため `Client.Network` が `Game.ProductionPlan` を参照する。前例に挙げた `BlueprintProtocol` は失敗理由を `Server.Protocol` 側に置くが、`Client.Network` は既に `Game.Research`・`Game.Challenge`・`Game.Train` を参照しており、結果コードをサーバーの検証と同じ場所に置く方が、クライアントの送る前の検査（D24）と上限の定数を共有できる。
- **D38 強1・強3（ベルト・工程の JSON の「判別子＋null の Guid」）は直さない。** セーブ（`productionPlans`）とワイヤ（MessagePack）の平らな DTO で、判別 union にするとシリアライザの多態の設定（Newtonsoft の型名・MessagePack の Union）が要る。読む側は `ProductionPlanSnapshotConverter` の 1 か所で判別子を見て型に分けるので、クライアントのモデル（`PlanMachineChoice`・`PlanBeltChoice`）は既に種別ごとの型。
- **D39 強2（ctor に null リテラル）は直さない。** `CreateDelete`・`Auto()` は種別ごとの static factory で、null はその中に閉じている（呼び手は null を書かない）。DTO を種別ごとの型に分けると MessagePack の Union が要る。
- **D40 強4（初期化の順を await の位置で保つ）は直さない。** 前例 `ClientBlueprintLibrary.Refresh` と同じ場所・同じ形。取得の失敗はログを出して空の一覧で続き、次の編集の放送で埋まる（plan に記載済み）。
- **D41 強5（`Client.Network` の API が `*Protocol.*MessagePack` を返す）は直さない。** `Client.Network/API/Requests/` の既存 API（`TrainRequestApi` など）も同じくプロトコルの DTO を返す。封筒の型を API 層で別に作ると、同じ形の型が 2 つになる。
- **D42 強6（クライアントがサーバーの `ProductionPlanValidator`・`ProductionPlanJsonObject` を使う）は直さない。** 検証をサーバーとクライアントで 1 本にするため（受信した計画も同じ規則で弾く。D24 の上限の定数もここから読む）。Interface 層を新設すると型が増えるだけで、参照の向き（Client → Game）は既存と同じ。
- **D43 強7 は D23 で直した。**
- **D44 弱4（`GetAll` が通信失敗で null を返す）は据え置く。** 呼び手（初期データの取得）が null を見てログを出し、空の一覧で続ける（既に plan に書いてある）。帰結: 「未着」と「計画が 0 件」は戻り値の型では区別されないが、ログで区別できる。
- **D45 弱6（`GetSaveJsonObject` が `List` を返す）は据え置く。** 前例 `Game.Blueprint/BlueprintDatastore.cs:34`・`IBlueprintDatastore.cs:19` と同じ署名で、呼び手はセーブの組み立て 1 か所。帰結: 呼び手が書き換えられる型のままだが、呼び手は読むだけ。
- **D46 弱10(f)（データストアの `FindIndex` 3 か所）は据え置く。** 同じクラスの中の 1 行の検索で、private メソッドにしても行数も読みやすさも変わらない。帰結: 検索の条件を変えるときは 3 か所を一緒に直す。
- **D47 弱1（`Guid.Empty` と D5 の文）・弱2（固定ベルトの表示）は D17・D7・D5 の書き換えと D25 で直した。**
- **D48 ベルトの選択肢の「自動でベルト無し」は種別 `BeltChoiceKind.AutoNoBelt` で表す（agent前提。再検査 W2・検査5-A）。** `BeltChoiceRow` は判別子 `Kind` と null の `Belt` を併用していた。`Belt` を読むのは null の判定だけだったので欄ごと消し、行は `Kind`・`BlockGuid`・`IsSelected` だけを持つ。名前は名前を出す種別でだけ引く。プレイヤーに見える差は無い。却下: 種別ごとの型に分ける（前例 `RailConnectionEditRequest`・`BlueprintRequest`。行は 4 種で欄が 2 つしかなく、判別子だけで閉じる）。

改修判断（ledger-gate。moores-* レビュアーの対象パスに当たるファイル）:
- **L1 `ProductionPlanDatastore.cs`（`moorestech_server/Assets/Scripts/Game.ProductionPlan/ProductionPlanDatastore.cs`）を新設する。** ワールドで共有する計画の一覧を保持してセーブへ書き、編集を検証して変更を `OnPlansChanged` で知らせる。サーバー可変状態の保持は Game 層のデータストアに置き、読む口（`IProductionPlanLookup`）と書く口（`IProductionPlanMutation`）を分けるため。前例: `moorestech_server/Assets/Scripts/Game.Blueprint/BlueprintDatastore.cs`（名前付きの一覧・`GetSaveJsonObject`）、`moorestech_server/Assets/Scripts/Game.Hotbar/HotbarAssignmentDatastore.cs`（読み書きの口の分離）。
- **L2 `ProductionPlanMessagePack.cs`（`moorestech_server/Assets/Scripts/Server.Event/EventReceive/ProductionPlan/ProductionPlanMessagePack.cs`）を新設する。** 放送イベントと一覧取得の応答が共用する計画 1 件のワイヤ形。プロトコルとイベントの両方から使うので `Server.Event` に置く（`Server.Protocol` は `Server.Event` を参照済み）。前例: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/HotbarUpdateEventPacket.cs`（イベントの MessagePack を同じ層に置く）。
- **L3 `ProductionPlanPartsMessagePack.cs`（`moorestech_server/Assets/Scripts/Server.Event/EventReceive/ProductionPlan/ProductionPlanPartsMessagePack.cs`）を新設する。** 計画の部品 4 つ（目標・工程・ベルト・箱の位置）のワイヤ形。`ProductionPlanMessagePack.cs` を 200 行未満に保つために分けた。前例: 同上 `HotbarUpdateEventPacket.cs`、サブディレクトリは `moorestech_server/Assets/Scripts/Server.Event/EventReceive/MachineUpgrade/`。
- **L4 `ProductionPlanEventPacket.cs`（`moorestech_server/Assets/Scripts/Server.Event/EventReceive/ProductionPlan/ProductionPlanEventPacket.cs`）を新設する。** データストアの変更を購読し、変更後の一覧を全員へ放送する（3 点セットのイベント側。送り手もエコーで受け、楽観更新しない）。前例: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/UnlockedEventPacket.cs`（`AddBroadcastEvent`）・`HotbarUpdateEventPacket.cs`（形）。
- **L5 `ProductionPlanEditProtocol.cs`（`moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/ProductionPlan/ProductionPlanEditProtocol.cs`）を新設する。** 計画の作成・上書き・削除の要求を受けてデータストアへ渡し、結果コードだけを返す（拒否をトーストに出すため。変更後の一覧はイベントで届く。D8）。前例: `moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/HotbarProtocol.cs`（変更はイベントで全員へ）・`moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/BlueprintProtocol.cs`（結果コード）。
- **L6 `ProductionPlanListProtocol.cs`（`moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/ProductionPlan/ProductionPlanListProtocol.cs`）を新設する。** ログイン時の初期データとして計画の一覧を返す（3 点セットの初期データ側）。前例: `moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/BlueprintProtocol.cs`（一覧取得）、サブディレクトリは `moorestech_server/Assets/Scripts/Server.Protocol/PacketResponse/Blueprint/`。
- **L7 `Server.Event.asmdef`（`moorestech_server/Assets/Scripts/Server.Event/Server.Event.asmdef`）の references に `Game.ProductionPlan` を足す。** イベントがデータストアの変更通知を購読し、ワイヤ形が `ProductionPlanJsonObject` との変換を持つため。前例: 同ファイルが既に `Game.Hotbar` を参照している（`HotbarUpdateEventPacket` のため）。
- **L8 `ProductionPlanRequestApi.cs`（`moorestech_client/Assets/Scripts/Client.Network/API/Requests/ProductionPlanRequestApi.cs`）を新設する。** クライアントから編集要求と一覧取得を送り、応答を待つ口。通信失敗は null を返し呼び手がログを出す（D44）。前例: `moorestech_client/Assets/Scripts/Client.Network/API/Requests/TrainRequestApi.cs`・`HotbarCommandApi.cs`。
- **L9 `VanillaApiWithResponse.cs`（`moorestech_client/Assets/Scripts/Client.Network/API/VanillaApiWithResponse.cs`）にプロパティ `ProductionPlan` を足し、ctor で作る。** 応答を待つ API の束ね先がここなので、新しい API もここから引く。前例: 同ファイルの `Train`（`TrainRequestApi`）の行。

## 本PR外のリファクタ提案

この PR のタスクにはしない（Phase 2.6 の第3バケツ）。

- `ProductionModule.WorksOn`（品質を受けない機械では品質モジュールが効かない）とサーバーの `moorestech_server/Assets/Scripts/Game.Block/Blocks/Machine/Inventory/VanillaMachineModuleInventory.cs:80` `IsModuleEffective` が同じ規則を 2 か所で持つ。サーバー側を共有の純粋関数にしてクライアントから呼べば 1 本になる（再検査 W3）。

- `ProductionCatalogFromMaster.Build` と既存 `moorestech_client/Assets/Scripts/Client.Ui.State/Recipe/Source/UnlockedMachineRecipeListBuilder.cs`（と サーバーの `MachineRecipeRefundUtil.cs:31`・`VanillaMachineInputInventory.cs:168` の isRemain を除く式）が、解放済み機械レシピの列挙と入出力の写しを 2 本で持つ。片方を正本にしてもう片方を委譲にすると、機械の解放の扱いと isRemain の扱いが 1 か所になる。
- `ProductionCatalog.IsItemUnlocked`・`RecipesProducing` と既存 `moorestech_client/Assets/Scripts/Client.Game/InGame/UI/Inventory/RecipeViewer/ItemRecipeViewerDataContainer.cs`（`IsItemUnlocked`・出力アイテム→機械レシピ辞書）が同じ判定を 2 か所で持つ。「レシピビューアに出る」と「目標に足せる」の判定を揃えるなら 1 本にする。
- `ProductionRecipe.PerMinutePerMachine`・`ProductionNumberText.Decimal` と既存 `moorestech_client/Assets/Scripts/Client.Ui.State/BlockInventory/Logic/Detail/BlockDetailMath.cs`（毎秒→毎分の換算）・`moorestech_client/Assets/Scripts/Client.Ui.State/Text/UiNumberFormat.cs`（`Fixed`）が、毎分量と小数の丸めを 2 か所で持つ。ブロック詳細と生産計画の数字を揃えるなら 1 本にする。
- `ProcessModifiers.YieldOf`・`ProcessMachineMath.MachineCount`（`Seconds × TimeMultiplier`）とサーバーの `moorestech_server/Assets/Scripts/Game.Block/Blocks/Machine/State/MachineRealization.cs:48`・`Machine/State/Util/MachineOutputFactoryUtil.cs:19` が、モジュール効果の解釈を 2 か所で持つ。サーバーの規則を共有の純粋関数にしてクライアントから呼べば、規則の変更で計画の台数だけが古くなることがなくなる。
