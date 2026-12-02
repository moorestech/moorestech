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
- Consumes: `IGameUnlockStateData`（`Game.UnlockState`）の `MachineRecipeUnlockStateInfos`・`BlockUnlockStateInfos`・`ItemUnlockStateInfos`、`MasterHolder.MachineRecipesMaster.MachineRecipes.Data`・`MasterHolder.BlockMaster.Blocks.Data`・`MasterHolder.ItemMaster.Items.Modules`、`IModuleSlotStackLimitLookup.CurrentStackLimit`／`OnStackLimitChanged`、`IVanillaApiEvent.SubscribeEventResponse(UnlockedEventPacket.EventTag, …)`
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
            return new ProductionMachine(block.BlockGuid, MasterHolder.BlockMaster.GetBlockId(block.BlockGuid), block.SortPriority, power, moduleSlotCount);
        }

        private static ProductionBelt CreateBelt(BlockMasterElement block, double beltSpeedPerSecond)
        {
            return new ProductionBelt(block.BlockGuid, MasterHolder.BlockMaster.GetBlockId(block.BlockGuid), block.SortPriority, beltSpeedPerSecond * 60d);
        }
    }
}
```

生成物の型名（`SortPriority` は `default: 0` の任意キーで値型 `int` に生成される想定、`MineSettingsMasterElement`・`GenerateFluidElement`・`InventoryConnectors.OutputConnects` が配列か、数値が `double` か `float` か）はコンパイルエラーに従って生成物の名前・型へ合わせる（`Mooresmaster.Model.BlocksModule` を手で書かない。値の意味は変えない）。`float` の値は `double` 引数へ暗黙に広がる。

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
using Client.Network.API;
using Game.Block.Interface.MachineUpgrade;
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
        private readonly IModuleSlotStackLimitLookup _stackLimit;
        private readonly IVanillaApiEvent _vanillaApiEvent;
        private readonly ReactiveProperty<ProductionCatalog> _current = new(ProductionCatalog.Empty);

        public IReadOnlyReactiveProperty<ProductionCatalog> Current => _current;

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

スタック上限は `IModuleSlotStackLimitLookup`（`Game.Block.Interface.MachineUpgrade`）で受ける。`ClientModuleSlotStackLimitDatastore` は `MainGameModelRegistration.cs:97` でこの口としてだけ登録されていて具象では引けない。DI 登録は Task 4 の `ProductionPlannerGameUiRegistration` で行う。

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
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/ProductionCatalogFixture.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/ProcessResolverTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/DemandSolverTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/ProductionPlanCalculatorTest.cs`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/ProductionPlanModuleTest.cs`

**Interfaces:**
- Consumes: Task 1 の `ProductionCatalog`・`ProductionRecipe`・`ProductionSource`・`ProductionBelt`・`ProductionModule`・`MachinePowerSpec` 系・`ProductionPlanSnapshot`・`PlanProcessSetting`・`PlanMachineChoice` 系・`PlanBeltChoice` 系・`MaterialKey`、`Game.Block.Blocks.Machine.Module.MachineModuleEffect.Aggregate(IReadOnlyList<MachineModuleEffect.EquippedModule>)`
- Produces（`Client.Ui.State.ProductionPlanner.Calculation`）:
  - `abstract class ResolvedProcess`（`MaterialKey Material`・`bool IsAuto`）と派生 `RecipeProcess(material, isAuto, ProductionRecipe recipe)`・`SourceProcess(material, isAuto, ProductionSource source)`・`SuppliedProcess(material)`・`LockedProcess(material)`。`ResolvedProcess` は `bool SameChoiceAs(ResolvedProcess other)` を持つ（候補の「選択中」判定）
  - `static class ProcessResolver`（`static ResolvedProcess Resolve(ProductionCatalog catalog, PlanProcessSetting setting)`・`static IReadOnlyList<ResolvedProcess> ListCandidates(ProductionCatalog catalog, MaterialKey material)`〈自動の順位どおり、先頭が自動で選ばれるもの〉）
  - `readonly struct ProcessModifiers(double timeMultiplier, double powerMultiplier, double extraOutputChance)`（`static ProcessModifiers None`・`double YieldOf(MaterialKey)`〈アイテムは 1＋extra、液体は 1〉）
  - `sealed class ProcessTable(ProductionCatalog catalog, ProductionPlanSnapshot plan)`（`ResolvedProcess Get(MaterialKey)`・`ProcessModifiers ModifiersOf(MaterialKey)`・`ProductionBelt Belt`〈無ければ null ではなく `bool TryGetBelt(out ProductionBelt)`〉）
  - `enum DemandSolveStatus { Converged, NotConverged }`、`sealed class DemandSolution`（`DemandSolveStatus Status`・`IReadOnlyDictionary<MaterialKey, double> RunRate`〈レシピは毎分の加工回数、それ以外は毎分量〉・`IReadOnlyDictionary<MaterialKey, double> GrossDemand`・`IReadOnlyDictionary<MaterialKey, double> ByproductCredit`・`IReadOnlyList<MaterialKey> Materials`〈目標から近い順〉）
  - `static class DemandSolver`（`const int MaxIterations = 200`・`static DemandSolution Solve(IReadOnlyList<PlanTarget> targets, ProcessTable table)`）
  - `sealed class ProcessPower(double electricWatts, double gearTorque, double gearRpm)`（`static ProcessPower None`）
  - `sealed class ProcessResult(ResolvedProcess process, double producedPerMinute, double demandPerMinute, double surplusPerMinute, double machineCount, ProcessPower power, bool isTarget)`（`int MachineCountCeiling`）
  - `abstract class EdgeBeltLoad`、`sealed class ItemBeltLoad(int belts)`・`sealed class NoBeltLoad`（`Instance`。ベルトが1種も解放されていない）・`sealed class FluidLoad`（`Instance`）、`enum PlanEdgeKind { Input, Byproduct }`、`sealed class PlanEdge(MaterialKey from, MaterialKey to, double perMinute, PlanEdgeKind kind, EdgeBeltLoad belt)`
  - `sealed class GearRpmTotal(double rpm, double torque)`、`sealed class PowerTotals(double electricWatts, IReadOnlyList<GearRpmTotal> gearByRpm)`（`double GearPower`＝Σトルク×回転数）
  - `sealed class ProductionPlanResult(DemandSolveStatus status, IReadOnlyList<ProcessResult> processes, IReadOnlyList<PlanEdge> edges, PowerTotals power, EdgeBeltSummary belt)`（`bool TryGetProcess(MaterialKey, out ProcessResult)`・`static ProductionPlanResult Empty`）。`EdgeBeltSummary` は `ProductionPlanResult.cs` 内の `sealed class EdgeBeltSummary(bool hasBelt, ProductionBelt belt, bool isAuto)`
  - `static class ProductionPlanCalculator`（`static ProductionPlanResult Calculate(ProductionCatalog catalog, ProductionPlanSnapshot plan)`）

- [ ] **Step 1: 失敗するテストを書く（手で組んだカタログ）**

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
            return new ProductionMachine(Guid.Parse($"00000000-0000-0000-0000-0000000e{id:D4}"), new BlockId(id), sortPriority, power, slots);
        }
    }
}
```

`ProcessResolverTest.cs`:

```csharp
using System;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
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
            var solution = Solve(TankCycle(), Plan(new[] { Target(Oxygen, 10) }, Array.Empty<PlanProcessSetting>()));
            Assert.AreEqual(DemandSolveStatus.Converged, solution.Status);
            Assert.AreEqual(10d, solution.RunRate[FullTank], 1e-9);
            Assert.IsFalse(solution.RunRate.ContainsKey(EmptyTank), "空タンクは副産物で足りる");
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

        private ProductionPlanResult Calculate(ProductionModule module)
        {
            var source = OreChain();
            var catalog = new ProductionCatalog(source.RecipesProducing(Dust).Concat(source.RecipesProducing(Ingot)).ToList(), source.SourcesFor(Ore), source.Belts, new[] { module }, 1, new System.Collections.Generic.HashSet<Guid>());
            var setting = new PlanProcessSetting(Ingot, AutoMachineChoice.Instance, new[] { module.ItemGuid }, ProcessEndpoint.Produce);
            return ProductionPlanCalculator.Calculate(catalog, Plan(new[] { Target(Ingot, 30) }, new[] { setting }));
        }

        private static ProductionModule ModuleNamed(string name)
        {
            var master = MasterHolder.ItemMaster.Items.Modules.Single(m => MasterHolder.ItemMaster.GetItemMaster(m.ItemGuid).Name == name);
            return new ProductionModule(master.ItemGuid, MasterHolder.ItemMaster.GetItemId(master.ItemGuid), master);
        }
    }
}
```

`TestSpeedModule` などの名前がアイテムの `name` でなくモジュール側の `name` にしか無ければ、`ModuleNamed` はモジュール要素の名前で引くよう生成物に合わせる（値は変えない）。

- [ ] **Step 2: テストが失敗することを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `ProcessResolver`・`DemandSolver`・`ProductionPlanCalculator` が無いコンパイルエラー

- [ ] **Step 3: 工程の決定を書く**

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
                    var candidates = ListCandidates(catalog, material);
                    return candidates.Count == 0 ? new LockedProcess(material) : candidates[0];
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

- [ ] **Step 4: モジュールの倍率と工程表を書く**

`ProcessModifiers.cs`:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using Game.Block.Blocks.Machine.Module;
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
            // 1 スロットにスタック上限まで挿した前提で、スロット数を超える分は数えない
            // Assume each slot holds a full stack at the current limit; entries beyond the slot count are ignored
            var equipped = new List<MachineModuleEffect.EquippedModule>();
            for (var i = 0; i < moduleItemGuids.Count && i < machine.ModuleSlotCount; i++)
            {
                if (!catalog.TryGetModule(moduleItemGuids[i], out var module))
                {
                    Debug.LogWarning($"[ProcessModifiers] module {moduleItemGuids[i]} is not unlocked; ignored in the calculation");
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

- [ ] **Step 5: 需要の解を書く**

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

`DemandSolver.cs`（不動点反復。循環があっても往復で賄えるなら収束し、需要が増え続けるなら 200 回で打ち切る）:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 目標から各素材の毎分の稼働量を不動点反復で解く
    /// Solves each material's per-minute run rate from the targets by fixed-point iteration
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
                var (gross, credit) = Accumulate(rate);
                var next = new Dictionary<MaterialKey, double>();
                foreach (var (material, demand) in gross)
                {
                    var need = demand - (credit.TryGetValue(material, out var c) ? c : 0d);
                    if (need <= Epsilon) continue;
                    next[material] = table.Get(material) is RecipeProcess recipe ? need / (recipe.Recipe.OutputPerCraft(material) * table.ModifiersOf(material).YieldOf(material)) : need;
                    if (!order.Contains(material)) order.Add(material);
                }
                if (IsSame(rate, next)) return new DemandSolution(DemandSolveStatus.Converged, next, gross, credit, Present(gross, credit));
                rate = next;
            }

            Debug.LogWarning($"[DemandSolver] demand did not converge in {MaxIterations} iterations (a recipe cycle needs more than it returns)");
            var (lastGross, lastCredit) = Accumulate(rate);
            return new DemandSolution(DemandSolveStatus.NotConverged, rate, lastGross, lastCredit, Present(lastGross, lastCredit));

            #region Internal

            (Dictionary<MaterialKey, double> gross, Dictionary<MaterialKey, double> credit) Accumulate(Dictionary<MaterialKey, double> current)
            {
                var gross = new Dictionary<MaterialKey, double>();
                var credit = new Dictionary<MaterialKey, double>();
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
                        if (!output.Material.Equals(material)) Add(credit, output.Material, output.Amount * modifiers.YieldOf(output.Material) * runRate);
                    }
                }
                return (gross, credit);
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
            map[material] = (map.TryGetValue(material, out var current) ? current : 0d) + amount;
        }
    }
}
```

`DemandSolverTest` の「鉱石チェーン」で `Materials` が `Ingot, Dust, Ore` になるのは、反復 1 回目で Ingot、2 回目で Dust、3 回目で Ore が `order` に入るため。

- [ ] **Step 6: 結果の型と計算の本体を書く**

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

        // 浮動小数の誤差（2.0000000001 → 3 台）を避けて切り上げる
        // Round up while ignoring float noise (2.0000000001 must not become 3)
        public int MachineCountCeiling => (int)Math.Ceiling(MachineCount - 1e-9);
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
                var count = MachineCount(process, runRate, modifiers);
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
                        if (!output.Material.Equals(material)) edges.Add(Edge(material, output.Material, output.Amount * modifiers.YieldOf(output.Material) * runRate, PlanEdgeKind.Byproduct));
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
                    : hasBelt ? new ItemBeltLoad((int)Math.Ceiling(perMinute / belt.ItemsPerMinute - 1e-9))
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

        private static double MachineCount(ResolvedProcess process, double runRate, ProcessModifiers modifiers)
        {
            // レシピは 毎分の回数×秒×時間倍率÷60、取り方は 毎分量÷1 台の毎分量。供給・未解放は機械を数えない
            // Recipes: crafts/min × seconds × time multiplier ÷ 60; sources: amount ÷ per-machine rate; supply and locked count none
            return process switch
            {
                RecipeProcess r => runRate * r.Recipe.Seconds * modifiers.TimeMultiplier / 60d,
                SourceProcess s => runRate / s.Source.PerMinutePerMachine,
                _ => 0d,
            };
        }

        private static ProcessPower Power(ResolvedProcess process, double count, ProcessModifiers modifiers)
        {
            // 電力は切り上げた台数で数える（稼働率で割り引かない）
            // Drive is counted on the rounded-up machine count (not discounted by utilisation)
            var machine = process switch
            {
                RecipeProcess r => r.Recipe.Machine,
                SourceProcess s => s.Source.Machine,
                _ => null,
            };
            if (machine == null) return ProcessPower.None;
            var ceiling = Math.Ceiling(count - 1e-9);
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

`ProcessResult.MachineCountCeiling` と `Power` の切り上げは同じ `-1e-9` を使う。

- [ ] **Step 7: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^Client\.Tests\.Ui\.State\.ProductionPlanner\."`
Expected: ErrorCount 0 / 全 PASS。期待値が合わないときは期待値を書き換えず、式（上のコメントの式）とテストのどちらが ADR と食い違うかを確かめてから直す。

- [ ] **Step 8: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation
git commit -m "生産計画の計算エンジン（自動選定・需要の解・台数・動力・ベルト本数）を足す"
```

### Task 3: サーバーの計画データストア・セーブ（版 12→13）・編集プロトコル・放送イベント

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
- Modify: `moorestech_server/Assets/Scripts/Server.Boot/Composition/GameplayServiceRegistration.cs`・`SaveAndEventServiceRegistration.cs`・`moorestech_server/Assets/Scripts/Server.Protocol/PacketResponseCreator.cs`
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

- [ ] **Step 1: 失敗するテストを書く**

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

拒否時の警告文の書式（「版12から版13へ変換できません」）は `MigrationSaveJson.RunParts` が出す実際の文言に合わせる（V7ToV8 のテストが「版7から版8へ変換できません」で通っている形）。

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

- [ ] **Step 2: テストが失敗することを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `Game.ProductionPlan` が無いコンパイルエラー

- [ ] **Step 3: 保存形と列挙を書く**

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
                    foreach (var module in process.ModuleItemGuidStrs) if (!IsGuid(module)) return "module item Guid is malformed";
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

- [ ] **Step 4: 転送 DTO と放送イベントを書く**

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

- [ ] **Step 5: 編集と一覧のプロトコルを書く**

`ProductionPlanEditProtocol.cs`（前例 `HotbarProtocol`。結果の種類だけを応答で返し、一覧はイベントで届く）:

```csharp
using System;
using Game.ProductionPlan;
using MessagePack;
using Microsoft.Extensions.DependencyInjection;
using Server.Event.EventReceive.ProductionPlan;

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

`ProtocolMessagePackBase` の Key 番号（`Tag`=0・`SequenceId`=1）と、応答が要求の `SequenceId` を写す書き方は、応答を返す既存プロトコル（`BlueprintProtocol.cs`）に合わせる。`HotbarProtocol` は Key(3) から使っているので、実ファイルで 2 が空いていなければ 3 から振る。`Upsert` の `request.Plan` が null の要求は `ToJson` 前に `ProductionPlanEditResult.Invalid` を返し `Debug.LogWarning` に出す分岐を `switch` の前に置く。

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

- [ ] **Step 6: セーブへつなぎ、版を 13 に上げる**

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

- [ ] **Step 7: DI とプロトコルを登録する**

`GameplayServiceRegistration.cs`（Hotbar の 3 行の直後。前例どおり具象を 1 つ作り 2 つの口へ流す）:

```csharp
            services.AddSingleton<ProductionPlanDatastore>();
            services.AddSingleton<IProductionPlanLookup>(provider => provider.GetRequiredService<ProductionPlanDatastore>());
            services.AddSingleton<IProductionPlanMutation>(provider => provider.GetRequiredService<ProductionPlanDatastore>());
```

`SaveAndEventServiceRegistration.cs`（`services.AddSingleton<HotbarUpdateEventPacket>();` の直後）: `services.AddSingleton<ProductionPlanEventPacket>();`（`IBootInitializable` への転送登録は同ファイル 183 行付近の既存処理が拾う）。

`PacketResponseCreator.cs`（Hotbar の行の直後）:

```csharp
            _packetResponseDictionary.Add(ProductionPlanEditProtocol.ProtocolTag, new ProductionPlanEditProtocol(serviceProvider));
            _packetResponseDictionary.Add(ProductionPlanListProtocol.ProtocolTag, new ProductionPlanListProtocol(serviceProvider));
```

- [ ] **Step 8: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "ProductionPlan|SaveMigration|SaveLoad|MissingMaster|WorldSaveRequiredField|Hotbar"`
Expected: ErrorCount 0 / 全 PASS。`MissingMasterSectionCoverageTest` は新しい節の記帳漏れを落とすので、落ちたら `SectionsWithoutMasterPruning` を見直す。`Tier9` の黄金セーブ（版 7）と `SpaceElevatorUpstreamMigrationSaveLoadTest`（版 6/7 で書く）は連鎖が `productionPlans` を足すので変更不要の見込み。落ちたら版 13 の節を期待値に足す（期待値の数を緩めない）。

- [ ] **Step 9: コミットする**

```bash
git add moorestech_server/Assets/Scripts moorestech_client/Assets/Scripts/*/*.asmdef
git commit -m "生産計画をワールドに保存し全員へ配るサーバー側（データストア・版13への移行・編集と一覧のプロトコル・放送イベント）を足す"
```

### Task 4: クライアントの計画の受け取り・保持・送信（3 点セットのクライアント側）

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

- [ ] **Step 1: 失敗するテストを書く**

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

- [ ] **Step 2: テストが失敗することを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `ProductionPlanSnapshotConverter` などが無いコンパイルエラー

- [ ] **Step 3: 通信の口を書く**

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

- [ ] **Step 4: 転送形と計画モデルの変換を書く**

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

- [ ] **Step 5: 保持・購読・送信を書く**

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

- [ ] **Step 6: 登録と初期データの取得をつなぐ**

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

- [ ] **Step 7: コンパイルしテストを実行して通ることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^Client\.Tests\.ProductionPlan\."`
Expected: ErrorCount 0 / 全 PASS

- [ ] **Step 8: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Network moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan moorestech_client/Assets/Scripts/Client.Starter moorestech_client/Assets/Scripts/Client.Tests/ProductionPlan
git commit -m "生産計画の一覧をログイン時に取り、放送で差し替え、編集を送るクライアント側を足す"
```

