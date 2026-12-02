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
- Consumes: `IGameUnlockStateData`（`Game.UnlockState`）の `MachineRecipeUnlockStateInfos`・`BlockUnlockStateInfos`・`ItemUnlockStateInfos`、`MasterHolder.MachineRecipesMaster.MachineRecipes.Data`・`MasterHolder.BlockMaster.Blocks.Data`・`MasterHolder.ItemMaster.Items.Modules`、`ClientModuleSlotStackLimitDatastore.CurrentStackLimit`／`OnStackLimitChanged`、`IVanillaApiEvent.SubscribeEventResponse(UnlockedEventPacket.EventTag, …)`
- Produces（`Client.Game.InGame.ProductionPlan.Model`）:
  - `enum MaterialKind { Item, Fluid }`、`readonly struct MaterialKey : IEquatable<MaterialKey>`（`MaterialKind Kind`・`Guid Guid`・`static MaterialKey Item(Guid)`・`static MaterialKey Fluid(Guid)`・`string ToNodeKey()`・`static bool TryParseNodeKey(string key, out MaterialKey material)`）
  - `sealed class PlanTarget(Guid itemGuid, double perMinute)`（`ItemGuid`・`PerMinute`）
  - `abstract class PlanMachineChoice`、`sealed class AutoMachineChoice`（`Instance`）、`sealed class ManualRecipeChoice(Guid recipeGuid)`、`sealed class ManualSourceChoice(Guid blockGuid)`
  - `abstract class PlanBeltChoice`、`sealed class AutoBeltChoice`（`Instance`）、`sealed class FixedBeltChoice(Guid blockGuid)`
  - `enum ProcessEndpoint { Produce, Supply }`、`sealed class PlanProcessSetting(MaterialKey material, PlanMachineChoice machine, IReadOnlyList<Guid> moduleItemGuids, ProcessEndpoint endpoint)`（`static PlanProcessSetting Default(MaterialKey)`・`bool IsDefault`）
  - `sealed class PlanNodePosition(MaterialKey material, Vector2 position)`
  - `sealed class ProductionPlanSnapshot(Guid planGuid, string name, IReadOnlyList<PlanTarget> targets, PlanBeltChoice belt, IReadOnlyList<PlanProcessSetting> processes, IReadOnlyList<PlanNodePosition> nodePositions)`（`PlanProcessSetting GetProcessSetting(MaterialKey)`〈無ければ `Default`〉・`bool TryGetNodePosition(MaterialKey, out Vector2)`）
- Produces（`Client.Ui.State.ProductionPlanner.Catalog`）:
  - `abstract class MachinePowerSpec`、`sealed class NoPowerSpec`（`Instance`）、`sealed class ElectricPowerSpec(double watts)`、`sealed class GearPowerSpec(double torque, double rpm)`
  - `sealed class ProductionMachine(Guid blockGuid, BlockId blockId, int sortPriority, MachinePowerSpec power, int moduleSlotCount)`
  - `readonly struct MaterialAmount(MaterialKey material, double amount)`、`sealed class ProductionRecipe(Guid recipeGuid, ProductionMachine machine, double seconds, IReadOnlyList<MaterialAmount> inputs, IReadOnlyList<MaterialAmount> outputs)`（`double OutputPerCraft(MaterialKey)`・`double PerMinutePerMachine(MaterialKey)`〈モジュール無し〉）
  - `sealed class ProductionSource(ProductionMachine machine, MaterialKey material, double perMinutePerMachine)`
  - `sealed class ProductionBelt(Guid blockGuid, BlockId blockId, int sortPriority, double itemsPerMinute)`
  - `sealed class ProductionModule(Guid itemGuid, ItemId itemId, ModuleMasterElement master)`
  - `sealed class ProductionCatalog`（`IReadOnlyList<ProductionRecipe> RecipesProducing(MaterialKey)`・`IReadOnlyList<ProductionSource> SourcesFor(MaterialKey)`・`bool TryGetRecipe(Guid, out ProductionRecipe)`・`bool TryGetSource(Guid blockGuid, MaterialKey, out ProductionSource)`・`IReadOnlyList<ProductionBelt> Belts`・`bool TryGetBelt(Guid, out ProductionBelt)`・`bool TryGetDefaultBelt(out ProductionBelt)`・`IReadOnlyList<ProductionModule> Modules`・`bool TryGetModule(Guid, out ProductionModule)`・`int ModuleStackLimit`・`bool IsItemUnlocked(Guid)`・`static ProductionCatalog Empty`）
  - `static class ProductionCatalogFromMaster`（`static ProductionCatalog Build(IGameUnlockStateData unlock, int moduleStackLimit)`）
  - `sealed class ProductionCatalogSource : IInitializable`（`IReadOnlyReactiveProperty<ProductionCatalog> Current`）

- [ ] **Step 1: 計画のモデルを書く**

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
        // スロット順に詰めたモジュールのアイテム。途中の空きは持たない
        // Module items packed in slot order; no gaps in between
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

        public bool IsDefault => Machine is AutoMachineChoice && ModuleItemGuids.Count == 0 && Endpoint == ProcessEndpoint.Produce;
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

- [ ] **Step 2: カタログの値の型を書く**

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

        public ProductionMachine(Guid blockGuid, BlockId blockId, int sortPriority, MachinePowerSpec power, int moduleSlotCount)
        {
            BlockGuid = blockGuid;
            BlockId = blockId;
            SortPriority = sortPriority;
            Power = power;
            ModuleSlotCount = moduleSlotCount;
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
    /// 解放済みの機械レシピ1件。量は1回の加工あたり（アイテムは count×percent、液体は amount）
    /// One unlocked machine recipe; amounts are per craft (items count×percent, fluids amount)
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
    }
}
```

- [ ] **Step 3: カタログ本体を書く**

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
            // 出力素材ごとにレシピを引けるようにする。自分の出力を入力にも持つレシピ（素材を減らさない往復）はその素材の作り方に数えない
            // Index recipes by output; a recipe that also consumes its own output (no net gain) does not count as a way to make it
            foreach (var recipe in recipes)
            {
                _recipeByGuid[recipe.RecipeGuid] = recipe;
                foreach (var output in recipe.Outputs)
                {
                    if (0 < recipe.InputPerCraft(output.Material)) continue;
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
                ElectricMachineBlockParam p => Create(block, new ElectricPowerSpec(p.RequiredPower), p.ModuleSlotCount),
                CleanRoomMachineBlockParam p => Create(block, new ElectricPowerSpec(p.RequiredPower), p.ModuleSlotCount),
                GearMachineBlockParam p => Create(block, new GearPowerSpec(p.GearConsumption.BaseTorque, p.GearConsumption.BaseRpm), p.ModuleSlotCount),
                _ => null,
            };
            return machine != null;
        }

        // 採掘機とポンプを、取れる素材ごとの取り方へ展開する（採掘は 60/time 個/分、ポンプは amount/generateTime×60）
        // Expand miners and pumps into one source per material (mining 60/time per minute, pumps amount/generateTime×60)
        public static List<ProductionSource> ReadSources(BlockMasterElement block)
        {
            var sources = new List<ProductionSource>();
            switch (block.BlockParam)
            {
                case ElectricMinerBlockParam p:
                    AddMining(Create(block, new ElectricPowerSpec(p.RequiredPower), 0), p.MineSettings);
                    break;
                case GearMinerBlockParam p:
                    AddMining(Create(block, new GearPowerSpec(p.GearConsumption.BaseTorque, p.GearConsumption.BaseRpm), 0), p.MineSettings);
                    break;
                case ElectricPumpBlockParam p:
                    AddPumping(Create(block, new ElectricPowerSpec(p.RequiredPower), 0), p.GenerateFluid);
                    break;
                case GearPumpBlockParam p:
                    AddPumping(Create(block, new GearPowerSpec(p.GearConsumption.BaseTorque, p.GearConsumption.BaseRpm), 0), p.GenerateFluid);
                    break;
            }
            return sources;

            #region Internal

            void AddMining(ProductionMachine machine, MineSettingsMasterElement[] settings)
            {
                foreach (var setting in settings) sources.Add(new ProductionSource(machine, MaterialKey.Item(setting.ItemGuid), 60d / setting.Time));
            }

            void AddPumping(ProductionMachine machine, GenerateFluidElement[] fluids)
            {
                foreach (var fluid in fluids) sources.Add(new ProductionSource(machine, MaterialKey.Fluid(fluid.FluidGuid), fluid.Amount / fluid.GenerateTime * 60d));
            }

            #endregion
        }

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

        private static ProductionMachine Create(BlockMasterElement block, MachinePowerSpec power, int moduleSlotCount)
        {
            // 消費 0 の電気機械（石窯など）は動力不要として扱う
            // Electric machines with zero draw (kilns etc.) count as needing no power
            if (power is ElectricPowerSpec electric && electric.Watts <= 0) power = NoPowerSpec.Instance;
            return new ProductionMachine(block.BlockGuid, MasterHolder.BlockMaster.GetBlockId(block.BlockGuid), block.SortPriority ?? 0, power, moduleSlotCount);
        }

        private static ProductionBelt CreateBelt(BlockMasterElement block, double beltSpeedPerSecond)
        {
            return new ProductionBelt(block.BlockGuid, MasterHolder.BlockMaster.GetBlockId(block.BlockGuid), block.SortPriority ?? 0, beltSpeedPerSecond * 60d);
        }
    }
}
```

生成物の型名（`MineSettingsMasterElement`・`GenerateFluidElement`・`InventoryConnectors.OutputConnects` が配列か、数値が `double` か `float` か）はコンパイルエラーに従って生成物の名前・型へ合わせる（`Mooresmaster.Model.BlocksModule` を手で書かない。値の意味は変えない）。`float` の値は `double` 引数へ暗黙に広がる。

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
                        // アイテムは count×percent の期待値、液体は amount
                        // Items use the expected count×percent; fluids use amount
                        var list = new List<MaterialAmount>();
                        foreach (var output in recipe.OutputItems) list.Add(new MaterialAmount(MaterialKey.Item(output.ItemGuid), output.Count * output.Percent));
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
using Client.Game.InGame.MachineUpgrade;
using Client.Network.API;
using Game.UnlockState;
using Server.Event.EventReceive;
using UniRx;
using VContainer.Unity;

namespace Client.Ui.State.ProductionPlanner.Catalog
{
    /// <summary>
    /// 解放状態の変化を購読して生産カタログを組み直す
    /// Rebuilds the production catalog by following unlock-state changes
    /// </summary>
    public sealed class ProductionCatalogSource : IInitializable
    {
        private readonly IGameUnlockStateData _unlockState;
        private readonly ClientModuleSlotStackLimitDatastore _stackLimit;
        private readonly IVanillaApiEvent _vanillaApiEvent;
        private readonly ReactiveProperty<ProductionCatalog> _current = new(ProductionCatalog.Empty);

        public IReadOnlyReactiveProperty<ProductionCatalog> Current => _current;

        // 解放状態を ctor で受けると、その購読（ClientGameUnlockStateData）が先に登録され、組み直しは反映後の値を読む
        // Taking the unlock state in the ctor registers its subscription first, so rebuilds read the applied values
        public ProductionCatalogSource(IGameUnlockStateData unlockState, ClientModuleSlotStackLimitDatastore stackLimit, IVanillaApiEvent vanillaApiEvent)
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

`ClientModuleSlotStackLimitDatastore` の namespace は実ファイル（`Client.Game/InGame/MachineUpgrade/ClientModuleSlotStackLimitDatastore.cs`）の宣言に合わせる。DI 登録は Task 4 の `ProductionPlannerGameUiRegistration` で行う。

- [ ] **Step 4: 偽の解放状態にブロックとアイテムを足す**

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

- [ ] **Step 5: カタログの組み立てのテストを書く**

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

- [ ] **Step 6: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^Client\.Tests\.Ui\.State\.(ProductionPlanner|Recipe)\."`
Expected: ErrorCount 0 / 全 PASS（`FakeGameUnlockStateData` を使う既存の Recipe のテストも通る）

- [ ] **Step 7: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Catalog moorestech_client/Assets/Scripts/Client.Tests/Ui/State/Recipe/Source/FakeGameUnlockStateData.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner
git commit -m "生産計画の計画モデルと、マスタと解放状態から組む生産カタログを足す"
```

