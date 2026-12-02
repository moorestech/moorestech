# 生産計画画面 Implementation Plan

> **For the controller session (実装を担うsubagentはこのブロックを無視してよい):** このplanの実行は moores-subagent-driven-development スキルが担う。実行モード（規模ゲート未満の単一subagent実装モード／閾値超のタスクごと派遣）は同スキルの規模ゲートに従って決める。ステップはチェックボックス（`- [ ]`）記法で書く。

**Goal:** 目標アイテムと毎分量（複数）から、解放済みレシピの連鎖を逆算して工程ごとの機械台数・原料・電力と歯車動力・矢印ごとのベルト本数を出す「生産計画」画面をゲーム内に作り、計画をワールドのセーブに名前付きで複数保存して全員で共有・編集できるようにする。

**Architecture:** 計算はクライアントだけで完結する純粋ロジック（`Client.Ui.State/ProductionPlanner/Calculation`）で、入力はマスタと解放状態から組む「生産カタログ」と、サーバーから届く計画（目標・工程ごとの手動設定・箱の位置・ベルト種別）だけ。サーバーは新設 `Game.ProductionPlan` に計画を保持してセーブへ書き（`worldVersion` 12→13 の移行同梱）、編集要求を受けたら全員へ計画一覧の放送イベントを出す（イベントパケット＋初期データ＋購読の 3 点セット）。画面は UITK の新しい `UIStateEnum.ProductionPlanner`／`UiScreen.ProductionPlanner` で、レシピビューアのボタンから開き、Esc と右短押しでインベントリへ戻る。グラフは共有部品 `NodeGraphView` に箱のドラッグと矢印ラベルを opt-in で足して使う。

**Tech Stack:** Unity 6000.3 / C#、UI Toolkit（C# で組む View・USS・tss）、UniRx、VContainer、MessagePack、Newtonsoft.Json、NUnit（EditMode）、プレイテスト DSL（Client.Playtest）

## Requirements

出所は `docs/adr/0108-production-planner-screen.md`（以下 ADR）・`docs/adr/0108-production-planner-mock.html`（画面案 第3版）・`.decisions/2026-12-02-生産計画*`（9 件）・`CONTEXT.md` の「### 生産計画」節。

- R1 入口: インベントリのレシピビューアで、選んだアイテムが解放済みのとき見出しの下に「生産計画に追加」ボタンが出る。押すと選択中の計画（無ければ新しく作る計画）の目標にそのアイテムを毎分 10 で足し、生産計画画面へ移る。専用キーは足さない。受け入れ: `ProductionPlannerEntryCommandsTest`・L3 `ProductionPlannerScreenOpenCloseTest`・録画テスト。
- R2 閉じ方: 生産計画画面で Esc か右短押し（画面のどこでも）を押すとインベントリへ戻る。受け入れ: `ProductionPlannerStateTest`・L3・録画テスト。
- R3 画面の形: 舞台（1280×720）いっぱいの半透明 `GamePanel`。上の帯に題「生産計画」・計画の選択・タブ「グラフ／合算一覧／ツリー／原料表」・閉じる案内。左の大部分がタブの中身、右の列に「目標（毎分）」の行リスト・「＋目標を追加」・ベルトの種類・押した工程の設定。グラフタブの下の帯は必要電力と歯車動力だけ（採掘量は出さない）。持ち物・ホットバー・装備 HUD は出さない。受け入れ: L1 `ProductionPlannerViewLayoutTest`・録画テストのスクショ。
- R4 目標: 複数品目（アイテム＋毎分量）。毎分量は入力欄で変え、行の × で外す。未解放アイテムは目標に足せない。共通の中間素材は 1 工程に合算する。受け入れ: `ProductionPlanEditingTest`・`ProductionPlanCalculatorTest` の合算ケース。
- R5 単位は毎分（入力・表示とも）。
- R6 自動選定: 工程の機械は、その素材を作れる解放済み機械のうち `sortPriority` 最大。同じ機械に同素材のレシピが複数あれば 1 台あたり毎分出力の多い方。受け入れ: `ProcessResolverTest`。
- R7 差し替え: 工程を押すと右の列に候補が「機械＋レシピ」単位で並び（機械アイコン・名前・その候補での台数）、選ぶと手動選定になる。「自動」の候補を選ぶと自動へ戻る。手動の工程は新しい機械が解放されても維持し、自動の工程は計画を開くたびに最新へ付け替わる（自動は保存せず毎回選び直すことで満たす）。受け入れ: `ProcessResolverTest`・`ProductionPlannerCommandsTest`。
- R8 定格前提: 歯車機械は `baseRpm`・`baseTorque`、電気機械は `requiredPower` の定格稼働。工程ごとに解放済みモジュールをスロットへ指定でき、処理時間・電力（歯車はトルク）にモジュールの倍率を掛ける。受け入れ: `ProductionPlanCalculatorTest` のモジュールケース。
- R9 副産物: 計画内の同素材の需要へ先に充当し、余りを「余剰 N/分」と出す。受け入れ: `DemandSolverTest` の副産物ケース。
- R10 台数: 「3台（2.4）」と切り上げと小数を併記。受け入れ: `MachineCountTextTest`。
- R11 終点: 既定は採掘機・液体源（ポンプ）まで遡る。工程ごとに「ここで止める（別ラインから供給）」に切り替えるとその先を展開せず「供給 N/分」と出す。文言は未決なので仮の文言で実装し、`Localization/localization.csv` の 1 行で差し替えられるようにする。受け入れ: `ProductionPlanCalculatorTest` の供給ケース・CSV のキー `ui.productionPlanner.stopHere`。
- R12 未解放: 解放済みの作り方も取り方も無い素材はそこで止めて「未解放」と出す。受け入れ: `ProcessResolverTest`。
- R13 動力: 電力と歯車動力（回転数ごとのトルクと、トルク×回転数の合計）を工程ごと・計画全体で出す。モジュールの増減を反映する。受け入れ: `ProductionPlanCalculatorTest`・下の帯の L1。
- R14 ベルト: グラフの矢印ごとに必要ベルト本数だけを出す（警告色・上限なし）。計算に使うベルトは解放済み最新（直進の 1 出口ベルトのうち `sortPriority` 最大）を既定に、計画ごとに 1 種へ変えられる。歯車ベルトは定格回転を仮定（`beltSpeedPerSecond` をそのまま使う）。液体の矢印には本数を出さない。受け入れ: `ProductionCatalogFromMasterTest`・`ProductionPlanCalculatorTest`。
- R15 グラフ: 素材ごとに 1 箱（機械アイコン・台数を大きく・機械名・素材名）。自動配置＋パン・ズーム＋箱のドラッグ移動。矢印ラベルは「N/分」と「ベルト N本」。箱を押すとその工程の設定が右の列に開く。工程の追加・削除・接続変更は図ではできない。受け入れ: `NodeGraphViewNodeDragTest`・`NodeGraphViewEdgeLabelTest`・録画テスト。
- R16 合算一覧タブ: 素材名と台数を大きく、毎分は小さく、機械はアイコンだけ。右上の「電力も表示」を入れたときだけ電力の列が出る。末尾に合計台数。受け入れ: L1 `ProductionPlannerTablesTest`。
- R17 ツリータブ: L 字の線と字下げで目標から原料までたどり、同じ素材も使い先ごとに行を分け、その使い先の分の台数を出す。受け入れ: `PlanTreeBuilderTest`・L1。
- R18 原料表タブ: 採掘・液体源・供給・未解放の素材を「原料・毎分・取り方（機械アイコンと台数、または供給／未解放）」で並べる。受け入れ: `RawMaterialRowsTest`・L1。
- R19 保存: 計画は名前付きで複数、ワールドのセーブ（新しい節 `productionPlans`）に保存し、ワールド全員が同じ一覧を見て編集する。他者の編集は放送イベントで届く。新規・名前変更・削除ができる。受け入れ: `ProductionPlanProtocolTest`（2 人に届く）・`ProductionPlanDatastoreTest`・`SaveMigrationStepV12ToV13Test`・セーブ→ロードの往復テスト。
- R20 セーブ移行: `WorldSaveAllInfo.CurrentVersion` を 13 にし、`V12ToV13` で `productionPlans: []` を補う。受け入れ: `SaveMigrationStepV12ToV13Test`・`SaveMigrationChainTest`。
- やらないこと: 発電機・動力源・燃料ライン・パイプ本数の計算／設置済み工場の読み取りや差分／図の上での工程の追加・削除・接続変更／矢印ごとのベルト変更／警告色・上限／毎秒表示や単位切替／「ここで止める」の最終文言の決定（未決。仮の文言で実装）／目標の毎分量をベルト速度で上限にすること／クリーンルーム機械の実際の出来高（ダイ表など実行時に書き換わる出力。マスタの数のまま計算する）／未来の実際の歯車網の回転数での計算。

## Global Constraints

- 作業場所: `/Users/sakastudio/hermes-agent/data/worktrees/moorestech/production-planner`（ブランチ `feat/production-planner`、土台 origin/master `20986134e3` の上に設計記録 1 コミット）。最初に `pwd` を確かめる。
- master ピン: `.moorestech-external-revisions.json` の moorestech_master は `09e983dbbef429db7a35765fa11b2bdf9b317baa`。手元のピン worktree `/Users/sakastudio/hermes-agent/data/worktrees/moorestech_master/pin-4e5f167f` は `4e5f167` で一致しない。録画テストの前に `git -C /Users/sakastudio/hermes-agent/data/repos/moorestech_master worktree add /Users/sakastudio/hermes-agent/data/worktrees/moorestech_master/pin-09e983db 09e983dbbef429db7a35765fa11b2bdf9b317baa` で互換コミットのピンを作る（`run-scenario.sh` が自動解決する）。この plan はマスタ JSON を変えない。
- テストの数値は v8 マスタに依存させない。計算エンジンのテストは手で組んだ生産カタログで、マスタからの組み立てのテストは `forUnitTest` mod（`TestModDirectory.ForUnitTestModDirectory`）で書く。
- Unity: Mac mini で同時に動かす Editor は 1 本まで。`moores-wt status` で自分の Editor を確かめてから使う。足りなければ `~/bin/winunity`（compile/test/play。push 済みブランチを渡す）。
- .cs を変えたら `uloop compile --project-path ./moorestech_client` を通す。テストは `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "<正規表現>"`（サーバーのテストもクライアントの project-path で回る）。EditModeInPlayingTest の後のドメインリロード中は 45 秒待って再試行。
- AGENTS.md の規約: 1 ファイル 200 行未満、1 ディレクトリにコードは 10 ファイルまで、`partial`・`Func<>`・デフォルト引数の禁止、try-catch 禁止（外部境界のみ）、イベントは UniRx（`Action`/`event` で外へ出さない）、初期化は `Initialize`、単純な getter/setter プロパティ禁止（`{ get; private set; }` と MessagePack/JSON の DTO は前例どおり可）、日英 2 行コメント、`.meta` を手で作らない、Prefab/シーン/ScriptableObject を手で書かない。
- UITK の規約は `.agents/skills/ref-uitk-design/SKILL.md` が正本: View は C# で組む（UXML 禁止）、色はトークン（`var(--…)`）だけ、USS は `GameUiTheme.tss` に 1 行 `@import`、部品は `(string testid, …)`・`focusable = false`・描くだけの子は `PickingMode.Ignore`、画面の型（ViewModel/Model/Commands/Presenter/View）、トーストは Commands が `IUiCommandResultToaster.Report` で出す。
- 文言は `Localization/localization.csv`（列 `key,Source,english,japanese,german,korean`）へ足し、同じコミットで `moorestech_client/Assets/Scripts/Client.Localization/_CompileRequester.cs` の `dummyText` を新しい値（例 `PP-2026-12-02-<タスク番号>`）に書き換える（SchemaWatcher の再 compile 印）。キーは `LocalizationKeys.Ui.ProductionPlanner.*` として生成される。
- セーブ形式の変更は `moorestech-save-migration` スキルどおり（版上げ・ステップ・テストを同じ PR）。ステップの中で `MasterHolder` を引かない。
- サーバー可変状態のクライアント同期は「イベントパケット＋初期データ＋購読」。放送は `EventProtocolProvider.AddBroadcastEvent`。
- サーバーのパケットテストは実コードの署名に従う: `packet.GetPacketResponse(payload, Tests.Util.PlayerIdentity.BoundPacketContext.Bind(playerId))`（`creating-server-tests` の `packet-test.md` の書き方は古い）。イベントの DI 登録は `Server.Boot/Composition/SaveAndEventServiceRegistration.cs`、データストアは `Server.Boot/Composition/GameplayServiceRegistration.cs`（`creating-server-protocol` の記述は古い）。
- fail-closed で拒否・無視する経路は理由を `Debug.LogWarning`／`LogError` に出す。黙って続ける行には `silent-ok: <理由> / <誰がどこで気づくか>`。
- スキルの正本は `.agents/skills/`（`.claude/skills` は symlink）。録画シナリオは `.agents/skills/unity-playmode-recorded-playtest/scenarios/uitk/production-planner/` に置く。

## 設計検査記録

- 配置検査（spec-architecture-review Phase 1〜2.5）: 未実施
- Phase 2.6（型閉包・重複・ADR矛盾）: 未実施

---

## 配置と前例

| 置くもの | 置き場（asmdef） | 前例（役割で選んだもの） |
|---|---|---|
| 計画の保持・セーブ・編集 | 新設 `moorestech_server/Assets/Scripts/Game.ProductionPlan/`（`Game.ProductionPlan`） | `Game.Blueprint/BlueprintDatastore.cs`（ワールドで共有する名前付きの一覧）、読み書きの分離は `Game.Hotbar/HotbarAssignmentDatastore.cs`（`IHotbarAssignmentLookup`/`IHotbarAssignmentMutation`） |
| 編集要求 | `Server.Protocol/PacketResponse/ProductionPlanProtocol.cs` | `HotbarProtocol.cs`（結果は応答でなくイベントで返す）、一覧取得の応答は `BlueprintProtocol.cs` |
| 放送イベント・転送 DTO | `Server.Event/EventReceive/ProductionPlan/` | `HotbarUpdateEventPacket.cs`（形）・`UnlockedEventPacket.cs`（`AddBroadcastEvent`） |
| 初期データ | `Client.Starter/Initialization/MainGameInitializationFinalizer.cs` で `InitializeDispatch` 前に一覧を取得 | `ClientBlueprintLibrary.Refresh`（同じ場所） |
| クライアントの計画の保持と購読 | `Client.Game/InGame/ProductionPlan/` | `Client.Game/InGame/Hotbar/ClientHotbarDatastore.cs`・`HotbarNetworkEventHandler.cs`（楽観更新なし・エコーで反映） |
| 生産カタログ（マスタ＋解放状態） | `Client.Ui.State/ProductionPlanner/Catalog/` | `Client.Ui.State/Recipe/Source/UnlockedMachineRecipeSource.cs`（`UnlockedEventPacket.EventTag` を購読して組み直す）・`Client.Ui.State/Research/Catalog/` |
| 計算エンジン | `Client.Ui.State/ProductionPlanner/Calculation/` | `Client.Ui.State/Research/Logic/`（State 層の純粋ロジック） |
| 画面の状態・コマンド | `Client.Ui.State/ProductionPlanner/` | `Client.Ui.State/Research/`・`Client.Ui.State/Challenge/`（Model・ViewModel・Commands・ScreenVisibility） |
| 画面の描画 | `Client.Ui/Screens/ProductionPlanner/` | `Client.Ui/Screens/Research/`（`ResearchTreePresenter`・`ResearchTreeView`・`OverlayPanel` 層） |
| UI 状態 | `Client.Game/InGame/UI/UIState/State/ProductionPlannerState.cs` | `ResearchTreeState.cs`（閉じ先だけ ADR に合わせて `PlayerInventory`） |
| グラフ | 共有部品 `Client.Ui/Components/NodeGraph/NodeGraphView/` に opt-in の口を足す | 研究・チャレンジが使う同部品（下の判断記録 D4） |
| DI | `Client.Starter/Registration/GameUi/Screens/ProductionPlanner/ProductionPlannerGameUiRegistration.cs`（`Screens/` は 10 ファイルで満杯のためサブディレクトリ） | `GameUi/Screens/Challenge/ChallengeGameUiRegistration.cs` |

データの流れ:

```
（レシピビューアのボタン・画面の操作）→ ProductionPlannerCommands → IProductionPlanEditSender → va:productionPlan
→ ProductionPlanDatastore（保持・セーブ）→ OnPlansChanged → ProductionPlanEventPacket（全員へ放送）
→ ProductionPlanNetworkEventHandler → ClientProductionPlanStore［共有モデル］
→ ProductionPlannerModel（＋ ProductionCatalogSource・ProductionPlannerSession）→ ProductionPlanCalculator → ViewModel → View
```

新しい画面は「書き手」を 1 本だけ足す: 計画の変更はすべてサーバーへの編集要求で、クライアントの共有モデル（`ClientProductionPlanStore`）はサーバーのエコーだけが書く。

---
