# 生産計画: 見るだけの入口・使用済み品の自動再生・台数の小数・文言の見直し Implementation Plan

> **For the controller session (実装を担うsubagentはこのブロックを無視してよい):** このplanの実行は moores-subagent-driven-development スキルが担う。実行モード（規模ゲート未満の単一subagent実装モード／閾値超のタスクごと派遣）は同スキルの規模ゲートに従って決める。ステップはチェックボックス（`- [ ]`）記法で書く。

**Goal:** 生産計画を目標を足さずに開く入口を作り、計画内で出る使用済み品を（作り方が「自動」の素材に限り）自動で再生レシピに回して不足分だけ通常の作り方で補い、再生の箱にもモジュールの設定と位置の保存を持たせ、台数の括弧の小数を短くし、生産計画の文言を直す。

**Architecture:** 計算はクライアントだけ（`Client.Ui.State/ProductionPlanner/Calculation`）。再生は既存ソルバーの外側の割当ループ（`RegenerationBalance`）で決め、ソルバーには「再生が要る入力（需要）と戻す量（供給）」を符号付きの追加流量として渡すだけにする。工程は `ProcessKey`（判別子つきの型: 通常 `StandardProcessKey`＝素材／再生 `RegenerationProcessKey`＝素材＋再生レシピ）で識別し、計画モデル（`Client.Game/InGame/ProductionPlan/Model`）に置く。再生工程のモジュールと箱の位置は保存するので、セーブ形式を版 13→14 に上げ、計画に別の欄（`regenerationProcesses`・`regenerationNodePositions`）を足して旧セーブはロード時の移行で空の欄を足す。

**Tech Stack:** Unity 6000.3 / C# / UI Toolkit（`Client.Ui`）/ UniRx / NUnit（`Client.Tests`、L1 は `ScreenTestHost`。サーバーは `Tests`）/ Newtonsoft.Json・MessagePack / プレイテスト DSL（`unity-playmode-recorded-playtest`）

## Requirements

設計の正本: `docs/adr/0108-production-planner-screen.md` の「## 追補 2026-12-03」（2026-12-04 の追記を含む）と `.decisions/2026-12-03-*.md` の 3 件・`.decisions/2026-12-04-生産計画の再生は自動の素材だけに入れ再生の箱もモジュール設定と位置を保存する.md`。

ユーザー原文（逐語）:
1. 「生産計画の表示するだけのUIがないからどうにかして」
2. 「あとリサイクルアイテムは自動でリサイクルの方を選択するようにしてほしい」
3. 「割り切れない表示も変」
4. （スクショ: 機械の候補ボタン「自動（解放済みで最新）」と工程の札「自動で選ばれる」を見せて）「この文言も　自動　だけでいい。　「自動で選ばられる」も変。全体的に生産計画の変な文言をなおして」
5. （2026-12-04 の選択）「手動なら再生しない」「設定と位置を持たせる」

要件（1 行 1 要件・受け入れ基準つき）:
- R1 見るだけの入口: レシピビューアのパネル上部に、品目を選んでいなくても押せる「生産計画を開く」（testid `recipe-viewer-open-plan`）がある。受け入れ: 未選択・選択中のどちらでも見え、押すと目標を足さず（送信 0 件）、計画の一覧が未取得なら取り寄せてから `UIStateEnum.ProductionPlanner` へ遷移する。一覧の取得や遷移に失敗したら `ProductionPlanRequestFailed` のトーストが出る。
- R2 開いた画面: 選択中の計画（無ければ先頭）を出す。計画が 0 件なら既存の案内文（`production-planner-no-plan`）が出る。受け入れ: 録画テストで 0 件の画面と、1 件ある画面を開き直して目標の数が増えないこと。
- R3 自動再生: 計画内で副産物として出る使用済み品は、素材の再生レシピに自動で回り、その素材の需要のうち副産物で足りない分を上限に再生する。受け入れ: 酸素タンク毎分 6（v8 のゼオライトの形）でゼオライトの再生工程が毎分 12 を作り、通常のゼオライト工程は毎分 0、使用済みゼオライトの余剰は 0。
- R4 不足分だけ新規: 再生で足りない分だけ通常の自動選定の作り方で作る。受け入れ: 酸素タンク毎分 6＋ゼオライト毎分 3 で、再生 12・新規 3。
- R5 再生の上限: 再生は計画内で出た使用済み品の量と素材の需要の小さい方を超えない。使い切れない使用済み品は余剰と出る。受け入れ: 金属シリコンのテスト用の形（失敗ウェハ 1・失敗ダイ 300）で、失敗ダイの再生は 2 回だけ回り、失敗ダイの余剰が毎分 180。
- R6 1 素材に使用済み品が複数: 1 つの素材に戻せる使用済み品が複数あるときは、既存の自動選定の候補順（sortPriority 大→同機械なら毎分出力が多い方→GUID）で先頭から割り当て、どれも需要の残りがある限り再生に回す。受け入れ: シリコンのテスト用の形で失敗ウェハの再生が先、失敗ダイの再生が後に並び、両方が動く。v8 実マスタ（シリコンダイLv1 毎分 300）では失敗ウェハの再生 2 回で需要 10 が尽き、失敗ダイの再生は 0 回・失敗ダイの余剰 300・失敗ウェハの余剰 1（`ProductionPlanV8RegenerationTest`）。
- R7 1 つの使用済み品に再生レシピが複数: 既存の機械・レシピの自動選定規則（同じ候補順）で 1 つだけ選ぶ。受け入れ: ゼオライトの形に木炭版の再生レシピを足しても再生工程は石炭版の 1 つだけ（`RegenerationCalculatorTest.使用済み品1つに再生レシピが2つあっても再生工程は1つ`）、v8 実マスタでも石炭版 1 つ。
- R8 新規の自動選定は従来どおり: 「新規」の作り方の自動選定は循環する再生レシピを飛ばす（`AutoProcessSelection` を変えない）。受け入れ: 既存の `ProcessResolverTest`・`DemandSolverTest` が無修正で通る。
- R9 再生は自動の素材だけ・二重計上しない: 素材の作り方を手で選んだ（`PlanMachineChoice` が `AutoMachineChoice` でない）・「このアイテムを計算しない」（供給）にした・全候補が循環して循環レシピで代用している、のいずれも再生工程を足さない。手で選んだ素材は選んだ作り方で全量を作り、使用済み品は余剰に出る。受け入れ: ゼオライトを手で新規レシピにすると再生 0・新規 12・使用済みゼオライトの余剰 12。供給・循環の代用もテストで再生工程 0 件。
- R10 表示と操作: 再生工程はグラフの箱・合算一覧の行・ツリーの行に「再生」の札（`ui.productionPlanner.recycled`）つきで出る。通常工程の箱と合算一覧の毎分は「作った量＋受け取った副産物＋再生で戻った量」。再生の箱・行を押すと右の列に工程の設定が開き、素材名・「再生」の札・モジュールの枠だけが出る（機械の候補・「計算しない」は出ない）。受け入れ: L1 で札・毎分・押すと設定が開きモジュールの枠が出ることを確かめる。
- R11 再生のモジュール: 再生工程のモジュールは計算に効く（速度は台数、生産性は 1 回の戻し量と割当の回数）。受け入れ: 速度モジュールで台数が `2.4×201/1200`、生産性（追加出力の確率 1）で再生の回数が半分になり使用済み品の余剰が 6。
- R12 再生の箱の位置: 再生の箱を動かすと位置が保存され、開き直しても同じ位置に出る。受け入れ: VM のテストで保存位置が再生の箱に当たり、録画で開き直しても位置が同じ。
- R13 セーブ形式: `WorldSaveAllInfo.CurrentVersion` を 14 に上げ、`SaveMigrationStepV13ToV14` が各計画に空の `regenerationProcesses`・`regenerationNodePositions` を足す。受け入れ: 版 13 の計画入りセーブが実ロード（DI → `LoadOrInitialize`）で版 14 になり、計画が復元され、原本が `backup/13/` に残る。
- R14 台数の小数: 括弧の中は通常小数 1 桁、1 桁に丸めると切り上げ台数と食い違うときは 2 桁、2 桁でも整数に丸まるときは「整数＋0.01」。受け入れ: 2.0100000000000002→「3 machines (2.01)」、2.0000001→「3 machines (2.01)」、1.0033333333333334→「2 machines (1.01)」、0.602→「1 machines (0.6)」。
- R15 文言: ADR 追補の表どおりに日本語を直し、英語・ドイツ語・韓国語も同じ意味に揃える。新規キー `openPlan`（生産計画を開く）と `recycled`（再生）を足す。受け入れ: CSV の該当行が表の値になり、`LocalizationKeys.Ui.ProductionPlanner.OpenPlan` と `.Recycled` がコンパイルで生成される。

やらないこと（スコープ境界と帰結）:
- 再生の箱では機械・作り方・「計算しない」を選べない（設定はモジュールだけ）。再生レシピは自動選定の規則で決まるため。
- 使われなくなった再生の設定・箱の位置（素材を手動に替えた・目標を外した等）は消さない。通常工程の設定が素材が計画から外れても残るのと同じ扱いで、自動に戻すと同じ設定で戻る。箱の位置は件数の上限に当たったときだけ既存の `RemoveUnusedPosition` が使われていない位置から消す。帰結: 使われない設定が上限（通常＋再生で 512）の枠を使う。
- マスタに再生の印は足さない。既存の `RecyclingRecipeFilter` と、計画内の通常工程が実際に併産した入力の来歴で判定する。
- 「新しい計画」が無い 0 件の画面に「＋目標を追加」は出さない（既存の案内文のまま）。ADR の「空の画面と＋目標を追加」とずれるが、0 件では足す先の計画が無いため。判断記録に残す。
- プレイテスト用リリースブランチには入れない（master への PR だけ）。

## Global Constraints

- 1 ファイル 200 行未満。1 ディレクトリの .cs は 10 個まで（`Calculation/` 直下は既に 10 個なので、新規は `Calculation/Regeneration/` へ置く）。
- `#region Internal` はメソッド内のローカル関数だけを囲う。主要な処理の前に日本語 1 行＋英語 1 行のコメント。
- try-catch・`Func<>`・partial・デフォルト引数・単純な getter/setter（`{ get; }` は可）を使わない。イベントは UniRx。
- `.meta` は手で作らない（Unity が作ったものはコミットしてよい）。Prefab・USS 以外の Unity YAML は手で触らない（USS はテキストなので編集してよい）。
- fail-closed の早期 return・無視には `Debug.Log*` を出すか、同じ行か直前の行に `silent-ok: <続行してよい理由> / <誰がどこで気づくか>` を書く。
- 時間は扱わない（計算はティック換算済みの `CycleTicks` を使う。`CycleTicks = 1 + round(秒×20×時間倍率)`）。
- セーブ形式を変えるので AGENTS.md「セーブ形式」節と `.agents/skills/moorestech-save-migration/SKILL.md` に従う（版上げ・ステップ・連鎖への登録・変換テストを同じ PR に入れる）。サーバーに新しい `.cs` を足した直後は `uloop launch ./moorestech_client --restart` が要る。
- 型を `MaterialKey` から `ProcessKey` に替えた引数・プロパティは、名前も替えて全使用箇所をコンパイルエラーにする（`MaterialKey`〈struct〉と `ProcessKey`〈class〉の `Equals` は object 版に落ちて黙って常に偽になるため）。
- コンパイル: `uloop compile --project-path ./moorestech_client`。テスト: `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "<正規表現>"`（サーバーのテストも同じプロジェクトから流れる）。ドメインリロード中のエラーは 45 秒待って再試行。
- コミットメッセージの末尾は `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`。マージは通常のマージコミット。
- 言語の CSV（`Localization/localization.csv`）を変えたら、`uloop compile` で Editor の SchemaWatcher が書き換える `moorestech_client/Assets/Scripts/Client.Localization/_CompileRequester.cs` を同じコミットに入れる（手で書き換えない）。

## 設計検査記録

- 配置検査（spec-architecture-review Phase 1〜2.5）: 実施済み / 違反0件・修正0件 / 2回実施。新規パターン4件（ProcessKey の class 化・セーブと画面で区切りが違う・外側の割当ループ・上限512を合算で数える）は判断記録に記載
- Phase 2.6（型閉包・重複・ADR矛盾）: 実施済み / 強2・弱8・第3バケツ0 / 強2と弱の一部を agent 前提で採用、残りは現状維持（判断記録）。改訂範囲の再検査で弱2（grep 範囲・注記）を修正

---

## 配置表

| 新設・変更 | 置き場 | 理由 |
|---|---|---|
| `ProcessKey`・`StandardProcessKey`・`RegenerationProcessKey` | `Client.Game/InGame/ProductionPlan/Model/ProcessKey.cs` | 保存される計画モデル（箱の位置・再生の設定）の識別子になったので、計算（`Client.Ui.State`）でなくモデル側に置く。`Client.Ui.State` は `Client.Game` を参照するので向きが合う。前例: `PlanMachineChoice`（抽象基底＋sealed の派生で判別） |
| `PlanRegenerationSetting` | `Client.Game/InGame/ProductionPlan/Model/PlanRegenerationSetting.cs` | 再生工程の設定（モジュールだけ）。通常の `PlanProcessSetting` と別の型にして、機械・供給の欄を持たせない |
| `ProductionPlanRegenerationProcessJsonObject`・`ProductionPlanRegenerationNodePositionJsonObject` | `moorestech_server/Assets/Scripts/Game.ProductionPlan/ProductionPlanRegenerationJsonObject.cs` | セーブ形。通常工程と別の欄にし、通常の欄に「再生なら使う」欄を同居させない |
| `ProductionPlanRegenerationProcessMessagePack`・`ProductionPlanRegenerationNodePositionMessagePack` | `moorestech_server/Assets/Scripts/Server.Event/EventReceive/ProductionPlan/ProductionPlanRegenerationMessagePack.cs` | 転送形。セーブ形と 1 対 1（既存の `ProductionPlanPartsMessagePack` と同じ並び） |
| `SaveMigrationStepV13ToV14`・`ProductionPlanRegenerationFiller` | `moorestech_server/Assets/Scripts/Game.SaveLoad/Migration/Steps/V13ToV14/` | スキル規定の版フォルダ。前例: `V12ToV13/ProductionPlansFiller` |
| `RegenerationRun`・`RegenerationRuns`・`RegenerationFlows`・`RegenerationAssignment`・`RegenerationBalance` | `Client.Ui.State/ProductionPlanner/Calculation/Regeneration/` | 既存ソルバーの外側の割当ループ。名前空間は既存どおり `Client.Ui.State.ProductionPlanner.Calculation` |
| `RegenerationSettingsViewModel`・`RegenerationSettingsBuilder` | `Client.Ui.State/ProductionPlanner/ViewModel/Side/` | 右の列の再生工程の設定。通常の `ProcessSettingsViewModel` と別の型（候補・供給を持たない） |
| `ProcessModuleSlots` | `Client.Ui/Screens/ProductionPlanner/Side/ProcessModuleSlots.cs` | モジュールの枠のボタン列。通常・再生の設定の両方が使う（`ProcessSettingsSection` のローカル関数から出す） |
| `IProductionPlannerEntryCommands.OpenPlanner` | 既存インターフェイス | レシピビューアからの入口は既にこのインターフェイスが持つ（前例: `AddTargetAndOpen`） |
| 「再生」の札の USS | `Client.Ui/Screens/ProductionPlanner/Graph/PlanGraph.uss` の `.plan-node-card__recycled` | 既存の `.plan-node-card__cycle` と同じ並び |

## 「1 素材 1 工程」に依存する箇所と再生工程の扱い

| 箇所 | 今の前提 | 再生工程の扱い |
|---|---|---|
| `ProductionPlanResult.TryGetProcess` | 素材で 1 件 | `TryGetProcess(MaterialKey)` は通常工程だけを返す（作り方の候補・供給の設定は通常工程のもの）。工程キーで引く `TryGetProcess(ProcessKey)` を足し、モジュール・位置・選択はこちらを使う |
| `ProcessResult.EquipmentOwner`（`MaterialKey`） | モジュールの持ち主の素材 | `ModuleOwner`（`ProcessKey`）へ改名。通常工程は `StandardProcessKey(持ち主の素材)`、再生工程は自分のキー。モジュールの読み書きは `ProductionPlanSnapshot.ModulesOf(ProcessKey)`・`ProductionPlanEditing.SetModules(plan, ProcessKey, …)` の 1 か所で型により振り分ける |
| `PlanEdge.From/To` | 素材 | `FromProcess/ToProcess`（`ProcessKey`）へ改名 |
| `PlanNodePosition.Material` | 素材 | `Process`（`ProcessKey`）へ改名。セーブは通常の欄（`nodePositions`）と再生の欄（`regenerationNodePositions`）に分け、`ProductionPlanSnapshotConverter`・`ProductionPlanWireWriter` で 1 つの一覧と相互に写す |
| `PlanGraphAutoLayout`・`positions[...]` | 素材キーの辞書 | `ProcessKey` の辞書。保存位置はどの工程にもそのまま当てる。再生の矢印（`PlanEdgeKind.Regeneration`）は入力と同じ向き（再生工程が左、素材が右） |
| 箱の `Key`（`plan-node-{key}`） | `MaterialKey.ToNodeKey()` | `ProcessKey.ToNodeKey()`。通常工程は素材のキーと同じ文字列（既存 testid・録画が変わらない）、再生は `<素材キー>/regeneration:<再生レシピの BaseRecipeGuid N形式>` |
| `PlanGraphTabView._materialsByNodeKey` | 全箱を素材へ | `_processesByNodeKey`（全箱を `ProcessKey` へ）。押す→`SelectProcess(ProcessKey)`、動かす→`MoveNode(ProcessKey, …)`。再生の判定は文字列でなく `ProcessKey is RegenerationProcessKey` |
| 選択（`ProductionPlannerSession`・`PlanContext`） | 素材 | `ProcessKey`。強調は選んだキーと一致する箱だけ |
| `PlanTreeBuilder` の `ToDictionary`・`path` | 素材 | `ProcessKey`。素材の供給元は副産物の矢印と再生の矢印の両方 |
| `ProductionPlanEditing.RemoveUnusedPosition` | `TryGetProcess(node.Material)` | `TryGetProcess(node.Process)`（再生の位置も、その再生工程が今の計算に無ければ使われていない位置） |
| `ProductionPlanMachineEdit.TransferRecipeModules` の `owners`（`ToDictionary` でレシピ→素材） | 通常工程のみ | 再生工程を `Where(!row.IsRegeneration)` で外す（再生は自分のキーでモジュールを持ち、作り方の付け替えで引き継がない） |
| `MergedListRowsBuilder`・`RawMaterialRowsBuilder` | 工程ごとに 1 行 | 合算一覧は再生工程も 1 行（台数合計に入る）。原料表は `RecipeProcess` を出さないので変えない |

## 操作の死活表（Phase 2.5）

計画の再計算（目標・作り方・供給・モジュールの変更）の後も、その操作の結果が生きているか。

| 操作 | 再計算の後も生きるか | 根拠 |
|---|---|---|
| 通常の箱・行を押す（設定を開く） | 生きる | 選択は `StandardProcessKey`。素材が計画にある限り通常工程は必ずある |
| 再生の箱・行を押す（設定を開く） | 再生工程が残る間は生きる。消えたら区画が隠れる | 選択は `RegenerationProcessKey`。`TryGetProcess(ProcessKey)` が偽なら `RegenerationSettingsBuilder` が出さない（既存の「工程が消えたら隠す」と同じ） |
| 再生のモジュールを替える | 生きる（再生工程が消えても設定は残り、戻れば効く） | `regenerationProcesses` に素材＋再生レシピで保存する |
| 再生の箱を動かす | 生きる | `regenerationNodePositions` に保存し、自動配置より優先する |
| 素材の作り方を手で選ぶ | 生きる（再生工程が消え、使用済み品は余剰へ） | R9。再生の設定・位置は残る |
| 素材を自動に戻す | 生きる（再生工程が同じ設定・位置で戻る） | 再生のキーは素材＋再生レシピの `BaseRecipeGuid` なので、計算し直しても・レシピのレベル違いが替わっても同じキー |
| 素材を「計算しない」にする | 生きる（再生工程が消える） | R9 |
| 通常の箱のモジュールを替える | 生きる | 既存どおり `ModuleOwner`（通常工程）へ保存 |

（旧版の「再生の箱を押しても開かない」「動かしても次の再計算で自動配置へ戻る」の 2 件の退化は、裁定 2026-12-04 で解消した。）

---

### Task 1: 台数の括弧の小数を短くする

**Files:**
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionNumberText.cs:26-40`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/ProductionNumberTextTest.cs:10-16`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/PlanGraphTabViewTest.cs:68`

**Interfaces:**
- Consumes: なし
- Produces: `public static UiText ProductionNumberText.MachineCount(double exact, double ceiling)`（シグネチャ不変。括弧の中の文字列だけが変わる）

- [x] **Step 1: テストを書き換える**

`ProductionNumberTextTest.cs` の `MachineCount` の `TestCase` 群（10〜16 行目）を次に置き換える（巨大値 2 件と 2・0.125 は今のまま残る）:

```csharp
        [TestCase(0.01d, 1, "1 machines (0.01)")]
        [TestCase(2.0125d, 3, "3 machines (2.01)")]
        [TestCase(2.0100000000000002d, 3, "3 machines (2.01)")]
        [TestCase(2.0000001d, 3, "3 machines (2.01)")]
        [TestCase(0.001d, 1, "1 machines (0.01)")]
        [TestCase(1.0033333333333334d, 2, "2 machines (1.01)")]
        [TestCase(0.602d, 1, "1 machines (0.6)")]
        [TestCase(2.4d, 3, "3 machines (2.4)")]
        [TestCase(2357945333052309d, 2357945333052309d, "2357945333052309 machines (2357945333052309)")]
        [TestCase(1099510528264372224d, 1099510528264372224d, "1099510528264372224 machines (1099510528264372224)")]
        [TestCase(2d, 2, "2 machines (2.0)")]
        [TestCase(0.125d, 1, "1 machines (0.1)")]
```

`PlanGraphTabViewTest.cs:68` の `"3 machines (2.0125)"` を `"3 machines (2.01)"` に直す（同じ値が新しい規則で 2 桁になる）。

- [x] **Step 2: テストが落ちることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "ProductionNumberTextTest"`
Expected: 2.0125・2.0100000000000002・2.0000001・0.001・1.0033… の件が FAIL（今は全桁を出す）

- [x] **Step 3: 実装する**

`ProductionNumberText.MachineCount` を次に置き換える:

```csharp
        public static UiText MachineCount(double exact, double ceiling)
        {
            // 台数表示例「3台（2.4）」
            // Example machine count: 3 machines (2.4).
            var culture = CultureInfo.InvariantCulture;
            // BigInteger は double が保持する整数の全桁を十進表記にする
            // BigInteger preserves every represented integer digit in decimal notation
            var count = double.IsFinite(ceiling) ? new BigInteger(ceiling).ToString(culture) : ceiling.ToString(culture);
            var detail = 1e15 <= exact ? (exact == ceiling ? count : exact.ToString("G17", culture)) : ShortDetail();
            var parameters = new[] { new LocalizationTextParam("count", count), new LocalizationTextParam("exact", detail) };
            return new UiText(LocalizationKeys.Ui.ProductionPlanner.MachineCount, parameters);

            #region Internal

            string ShortDetail()
            {
                // 小数1桁→2桁の順に、切り上げ台数と食い違わない短い方を採る
                // Take 1 then 2 decimals, whichever first agrees with the rounded-up count
                foreach (var format in new[] { "0.0", "0.00" })
                {
                    var text = exact.ToString(format, culture);
                    if (Math.Ceiling(double.Parse(text, culture)) == ceiling) return text;
                }
                // 2桁でも整数に丸まるわずかな超過は「整数＋0.01」と出す（ADR 0108 追補 2026-12-03）
                // A tiny excess that still rounds to an integer at 2 decimals reads as integer + 0.01 (ADR 0108 addendum 2026-12-03)
                return (Math.Floor(exact) + 0.01d).ToString("0.00", culture);
            }

            #endregion
        }
```

- [x] **Step 4: コンパイルしテストを通す**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "ProductionNumberTextTest|PlanGraphTabViewTest"`
Expected: ErrorCount 0 / PASS

- [x] **Step 5: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionNumberText.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/ProductionNumberTextTest.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/PlanGraphTabViewTest.cs
git commit -m "生産計画の台数の括弧を小数1桁か2桁に揃え、全桁を出さない

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

### Task 2: 生産計画の文言を直し、新しいキーを足す

**Files:**
- Modify: `Localization/localization.csv:555,557,560,565,566,569,586,603,604,605,606,609,610`
- Modify: `moorestech_client/Assets/Scripts/Client.Localization/_CompileRequester.cs`（コンパイルで Editor が書き換えたものをコミットするだけ）
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/ProductionPlannerViewLayoutTest.cs:62`

**Interfaces:**
- Consumes: なし
- Produces: `LocalizationKeys.Ui.ProductionPlanner.OpenPlan`（生産計画を開く）・`LocalizationKeys.Ui.ProductionPlanner.Recycled`（再生）。Task 3・Task 6 が使う

- [x] **Step 1: CSV の行を置き換える**

列は `key,Source,english,japanese,german,korean`（Source は english と同じ）。次の行を、キーで探してそのまま置き換える（行番号は今の位置の目安）。値にカンマは入れない（引用符なしの CSV のため）:

```csv
ui.productionPlanner.closeHint,Esc / right-click to close,Esc / right-click to close,Esc / 右クリックで閉じる,Esc / Rechtsklick zum Schließen,Esc / 우클릭으로 닫기
ui.productionPlanner.rename,Rename,Rename,名前を変更,Umbenennen,이름 변경
ui.productionPlanner.renamePlanTitle,Rename the plan,Rename the plan,計画の名前を変更,Plan umbenennen,계획 이름 변경
ui.productionPlanner.noPlan,No plans yet. Create one with 'New plan' or 'Add to production plan' in the recipe viewer,No plans yet. Create one with 'New plan' or 'Add to production plan' in the recipe viewer,計画がありません。「新しい計画」か、レシピビューアの「生産計画に追加」で作れます,Noch keine Pläne. Erstelle einen mit „Neuer Plan“ oder „Zum Produktionsplan hinzufügen“ in der Rezeptansicht,계획이 없습니다. '새 계획' 또는 레시피 뷰어의 '생산 계획에 추가'로 만들 수 있습니다
ui.productionPlanner.unresolvedMaterial,Unknown material {id},Unknown material {id},不明な素材 {id},Unbekanntes Material {id},알 수 없는 재료 {id}
ui.productionPlanner.notConverged,Recipes loop and could not be fully calculated (numbers are estimates),Recipes loop and could not be fully calculated (numbers are estimates),レシピが循環していて計算しきれません（数値は目安）,Rezepte sind zyklisch und nicht vollständig berechenbar (Werte sind Schätzungen),레시피가 순환해 끝까지 계산할 수 없습니다(수치는 참고값)
ui.productionPlanner.processSettings,Process settings,Process settings,工程の設定,Prozesseinstellungen,공정 설정
ui.productionPlanner.stopHere,Don't calculate this item,Don't calculate this item,このアイテムを計算しない,Diesen Gegenstand nicht berechnen,이 아이템은 계산하지 않음
ui.productionPlanner.autoBadge,Auto,Auto,自動,Automatisch,자동
ui.productionPlanner.autoChoice,Auto,Auto,自動,Automatisch,자동
ui.productionPlanner.beltLockedFixed,{name} (locked; calculated with auto),{name} (locked; calculated with auto),{name}（未解放のため自動で計算）,{name} (gesperrt; automatisch berechnet),{name}(미해금이라 자동으로 계산)
ui.productionPlanner.automaticCycleFallback,No non-looping recipe; calculated with a looping one,No non-looping recipe; calculated with a looping one,循環しないレシピが無いため、循環するレシピで計算,Kein nicht-zyklisches Rezept; mit zyklischem Rezept berechnet,순환하지 않는 레시피가 없어 순환 레시피로 계산
```

`ui.productionPlanner.addToPlan` の行の直後に次の行を足す:

```csv
ui.productionPlanner.openPlan,Open production plan,Open production plan,生産計画を開く,Produktionsplan öffnen,생산 계획 열기
```

`ui.productionPlanner.autoChoice` の行の直後に次の行を足す:

```csv
ui.productionPlanner.recycled,Recycled,Recycled,再生,Recycelt,재생
```

- [x] **Step 2: 古い文言の残りを探す**

Run: `git grep -n -e "Esc or right-click" -e "右短押しで閉じる" -e "自動（解放済みで最新）" -e "自動で選ばれる" -e "押した工程の設定" -e "Stop here (supplied" -e "Auto (newest" -e "Selected process" -- ':!docs/adr/*.md' ':!docs/superpowers/plans'`
Expected: `ProductionPlannerViewLayoutTest.cs:62`（次の Step で直す）以外は 0 件。モック `docs/adr/0108-production-planner-mock.html` は検索に入る（ADR 本文の「今」の列は除外）。ヒットがあれば同じ意味の新しい文言に直す（モックの HTML・用語集を含む）。

- [x] **Step 3: テストの期待値を直す**

`ProductionPlannerViewLayoutTest.cs:62` を次にする:

```csharp
            StringAssert.EndsWith("Esc / right-click to close", hint.text);
```

- [x] **Step 4: コンパイルしてキーの生成を確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `git status --short moorestech_client/Assets/Scripts/Client.Localization/_CompileRequester.cs` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "ProductionPlannerViewLayoutTest|LocalizationKey|Localization\."`
Expected: ErrorCount 0 / `_CompileRequester.cs` が変更ありとして出る / PASS。`_CompileRequester.cs` が変わらず新しいキーが生成されないときは、`docs/development/uloop-troubleshooting.md` を読んでから Editor 側の SchemaWatcher のログ（`uloop get-logs --project-path ./moorestech_client --log-type Error`）を確かめる。`_CompileRequester.cs` は手で書き換えない。

- [x] **Step 5: コミットする**

```bash
git add Localization/localization.csv moorestech_client/Assets/Scripts/Client.Localization/_CompileRequester.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/ProductionPlannerViewLayoutTest.cs
git commit -m "生産計画の文言を直し、生産計画を開く・再生の文言を足す

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

### Task 3: レシピビューアに「生産計画を開く」を足す

**Files:**
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/IProductionPlannerEntryCommands.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlannerEntryCommands.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/Recipe/RecipeViewerView.cs:33-52`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/Recipe/RecipeViewer.uss`
- Modify: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Recipe/RecipeScreenFixtures.cs:71-74`
- Modify: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlannerEntryTestDoubles.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlannerOpenEntryTest.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Recipe/Viewer/RecipeViewerOpenPlanTest.cs`

**Interfaces:**
- Consumes: Task 2 の `LocalizationKeys.Ui.ProductionPlanner.OpenPlan`
- Produces: `void IProductionPlannerEntryCommands.OpenPlanner(System.Threading.CancellationToken lifetime)`（一覧が未取得なら取り寄せてから遷移する）（既存の私有 `EnsureList` と、`Open` から切り出した `RequestPlannerTransition` を使う。トーストのコマンド名は既存の `CommandName`）、testid `recipe-viewer-open-plan`（Task 7 の録画が押す）

- [x] **Step 1: テストの差し替え部品を足す**

`RecipeScreenFixtures.cs` の `RecordingEntryCommands` を次にする:

```csharp
    public sealed class RecordingEntryCommands : CommandRecorder<ItemId>, IProductionPlannerEntryCommands
    {
        public int OpenCount { get; private set; }

        public void AddTargetAndOpen(ItemId itemId, System.Threading.CancellationToken lifetime) => Record(itemId);
        public void OpenPlanner(System.Threading.CancellationToken lifetime) => OpenCount++;
    }
```

`ProductionPlannerEntryTestDoubles.cs` の `RecordingTransitionRequester` の直後（同じ static クラスの中）に足す:

```csharp
        // 遷移を必ず断る（入口の拒否の通知を確かめる）
        // Always refuses the transition (to check the entry's rejection report)
        internal sealed class RefusingTransitionRequester : IUiStateTransitionRequester
        {
            public bool RequestTransition(UIStateEnum requested) => false;
        }
```

- [x] **Step 2: コマンドのテストを書く**

`ProductionPlannerOpenEntryTest.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Threading;
using System.Text.RegularExpressions;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.UI.UIState;
using Client.Tests.Ui.Screens;
using Client.Tests.Ui.State.Recipe.Source;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Commands;
using NUnit.Framework;
using Server.Boot;
using Server.Event.EventReceive.ProductionPlan;
using Tests.Module.TestMod;
using UnityEngine;
using UnityEngine.TestTools;
using static Client.Tests.Ui.State.ProductionPlanner.Commands.ProductionPlannerEntryTestDoubles;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 「生産計画を開く」は目標を足さず、一覧が未取得なら取り寄せてから画面へ移り、取得や遷移の失敗を知らせることを確かめる
    /// Verifies "Open production plan" adds no target, fetches the list first when missing, then moves to the screen, and reports failures
    /// </summary>
    public class ProductionPlannerOpenEntryTest : ScreenTestHost
    {
        private FakeProductionPlanEditSender _sender;
        private ListSource _lists;

        [SetUp]
        public void SetUp()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _sender = new FakeProductionPlanEditSender();
            _lists = new ListSource();
        }

        [Test]
        public void 一覧が未取得なら取り寄せてから目標を足さずに遷移する()
        {
            // サーバーには計画が 1 件ある。開いた時点で一覧が揃っていないと「取得失敗」の画面になるため
            // The server has one plan; without the list the screen would show the request-failed state
            var existing = ProductionPlanEditing.CreateEmpty(Guid.Parse("10000000-0000-4000-8000-0000000000f1"), "existing");
            _lists.Plans = new List<ProductionPlanMessagePack> { ProductionPlanWireWriter.ToWire(existing) };
            var requester = new RecordingTransitionRequester();
            var store = new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10));

            Build(store, requester).OpenPlanner(CancellationToken.None);

            Assert.IsTrue(store.HasCompleteList);
            Assert.AreEqual(1, store.Plans.Value.Count);
            CollectionAssert.AreEqual(new[] { UIStateEnum.ProductionPlanner }, requester.Requested);
            Assert.IsEmpty(_sender.Creates);
            Assert.IsEmpty(_sender.Updates);
            Assert.IsEmpty(ShownToasts);
        }

        [Test]
        public void 一覧を取れなければ遷移せず取得失敗を知らせる()
        {
            _lists.Plans = null;
            LogAssert.Expect(LogType.Error, new Regex("could not fetch production plans"));
            var requester = new RecordingTransitionRequester();

            Build(new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10)), requester).OpenPlanner(CancellationToken.None);

            Assert.IsEmpty(requester.Requested);
            Assert.IsNotEmpty(ShownToasts);
        }

        [Test]
        public void 遷移を断られたら取得失敗を知らせる()
        {
            var store = new ClientProductionPlanStore(_lists, TimeSpan.FromSeconds(10));
            store.Apply(Array.Empty<ProductionPlanMessagePack>());

            Build(store, new RefusingTransitionRequester()).OpenPlanner(CancellationToken.None);

            Assert.IsNotEmpty(ShownToasts);
            Assert.IsEmpty(_sender.Creates);
        }

        private ProductionPlannerEntryCommands Build(ClientProductionPlanStore store, Client.Ui.State.Routing.IUiStateTransitionRequester requester)
        {
            return new ProductionPlannerEntryCommands(store, new ProductionPlannerSession(), _sender, new EntryTestProductionCatalog(new FakeGameUnlockStateData()), requester, Toaster);
        }
    }
}
```

（`ListSource.GetAll` は `UniTask.FromResult` なので、`OpenPlanner` の中の待ちは同じフレームで終わり、呼んだ直後に結果を確かめられる。`ProductionPlanWireWriter` の名前空間は `PlanGraphTabViewTest` と同じ `Client.Game.InGame.ProductionPlan`。）

（`FakeProductionPlanEditSender`・`ListSource`・`EntryTestProductionCatalog` は `ProductionPlannerEntryCommandsTest` と同じものを使う。`IUiStateTransitionRequester` の名前空間が違えばコンパイルエラーの指す実際の名前空間に合わせる。）

- [x] **Step 3: ビューアのテストを書く**

`RecipeViewerOpenPlanTest.cs`:

```csharp
using Client.Tests.Ui.State.Recipe;
using Client.Ui.Components.Panels;
using Client.Ui.Screens.Recipe;
using Client.Ui.State.Recipe.Screen;
using Core.Master;
using NUnit.Framework;
using UnityEngine.UIElements;
using static Client.Tests.Ui.Screens.Recipe.RecipeScreenFixtures;

namespace Client.Tests.Ui.Screens.Recipe.Viewer
{
    /// <summary>
    /// 「生産計画を開く」が品目の選択に関わらずパネル上部にあり、押すと入口のコマンドを呼ぶことを確かめる（L1）
    /// Verifies "Open production plan" sits at the top of the panel regardless of selection and calls the entry command (L1)
    /// </summary>
    public class RecipeViewerOpenPlanTest : ScreenTestHost
    {
        [Test]
        public void 未選択でも選択中でも上部にあり押すと開く()
        {
            var entry = new RecordingEntryCommands();
            var view = Mount(new RecipeViewerView(Context(new RecordingRecipeCommands(), new RecipeItemSelection()), entry));
            view.Render(RecipeViewerNoSelection.Instance);
            simulate.FrameUpdate();

            // 未選択では案内文より上にある
            // With no selection it sits above the hint
            var button = view.Q<Button>("recipe-viewer-open-plan");
            Assert.IsNotNull(button);
            Assert.LessOrEqual(button.worldBound.yMax, view.Q("recipe-viewer-hint").worldBound.yMin + 0.5f);
            Assert.IsTrue(view.Q<GamePanel>("recipe-viewer").worldBound.Contains(button.worldBound.center));

            simulate.Click(button.worldBound.center);
            simulate.FrameUpdate();
            Assert.AreEqual(1, entry.OpenCount);
            Assert.IsEmpty(entry.Issued, "目標は足さない");

            // 選択中も同じボタンが見出しより上に残る
            // With a selection the same button stays above the header
            view.Render(Selected(7, CraftVm(RecipeFixtures.RecipeGuid(1), 2, true, true, Material(1, 1, 3))));
            simulate.FrameUpdate();
            Assert.AreEqual(DisplayStyle.Flex, view.Q("recipe-viewer-open-plan").resolvedStyle.display);
            Assert.LessOrEqual(view.Q("recipe-viewer-open-plan").worldBound.yMax, view.Q("recipe-viewer-add-to-plan").worldBound.yMin);
        }
    }
}
```

（`RecordingEntryCommands.Issued` は `CommandRecorder<T>`〈`Client.Tests/Ui/TestDoubles/CommandRecorder.cs:22`〉の記録一覧。`Selected`・`CraftVm`・`Material`・`Context` は `RecipeViewerViewTest` と同じ `RecipeScreenFixtures` の静的関数。）

- [x] **Step 4: テストが落ちることを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `OpenPlanner` が無いのでコンパイルエラー（`IProductionPlannerEntryCommands` に無い）

- [x] **Step 5: インターフェイスとコマンドを実装する**

`IProductionPlannerEntryCommands.cs` の `AddTargetAndOpen` の下に足す:

```csharp
        // 目標を足さずに、選択中（無ければ先頭か 0 件の案内）の計画を開く。一覧が未取得なら取り寄せてから開く
        // Open the selected plan (or the first, or the empty-state hint) without adding a target; fetch the list first when missing
        void OpenPlanner(System.Threading.CancellationToken lifetime);
```

`ProductionPlannerEntryCommands.cs` は、既存の私有関数 `EnsureList`（一覧の取り寄せと失敗トースト）と `Open`（遷移と失敗トースト）を使い回す。`Open(Guid)` は遷移の後に計画を選ぶので、遷移とその失敗トーストだけを `RequestPlannerTransition()` に切り出し、`Open` と `OpenPlanner` の両方がそれを呼ぶ。閲覧と目標追加は同じ入口で順番を待ち、最後の操作で画面を開く。

既存の `Open` を置き換える:

```csharp
        private void Open(Guid planGuid)
        {
            if (RequestPlannerTransition()) _session.SelectPlan(planGuid);
        }

        // 生産計画の画面へ遷移し、拒まれたらトーストを出す（Open と OpenPlanner が共有）
        // Transition to the planner and toast on refusal (shared by Open and OpenPlanner)
        private bool RequestPlannerTransition()
        {
            if (_requester.RequestTransition(UIStateEnum.ProductionPlanner)) return true;
            _toaster.Report(CommandName, UiCommandRejected.Of(UiCommandRejectReason.ProductionPlanRequestFailed));
            return false;
        }
```

`AddTargetAndOpen` の直後に足す:

```csharp
        public void OpenPlanner(CancellationToken lifetime)
        {
            Run().Forget();

            #region Internal

            async UniTaskVoid Run()
            {
                // 一覧が未取得のまま開くと「取得失敗」の画面になるので、既存の EnsureList で先に取り寄せる
                // Opening before the list arrives shows the request-failed screen, so fetch it first via EnsureList
                if (!await EnsureList(lifetime)) return; // silent-ok: 入口を離れたか取得失敗 / 現在の画面か EnsureList のトースト
                // 計画の選び方は画面側（ProductionPlannerSelection）が決めるので、遷移だけを頼む
                // The screen resolves which plan to show (ProductionPlannerSelection), so only request the transition
                RequestPlannerTransition();
            }

            #endregion
        }
```

（トーストのコマンド名は入口共通の既存 `CommandName` のまま。新しい定数は足さない。取得失敗は `ClientProductionPlanStore` が `Debug.LogError` を出し、プレイヤーには `EnsureList` のトーストで届く。遷移の拒否は `UiStateControlTransitionRequester` が自分でログに出す。ファイルは 175 行前後で 200 行未満に収まる。）

- [x] **Step 6: ビューアにボタンを足す**

`RecipeViewerView.cs` のコンストラクタで、`panel.Add(_hint);` の直前に足す:

```csharp
            // 品目を選ばなくても今の計画を開ける入口（ADR 0108 追補 2026-12-03）
            // Entry that opens the current plan without picking an item (ADR 0108 addendum 2026-12-03)
            var openPlan = new FormButton("recipe-viewer-open-plan", new UiText(LocalizationKeys.Ui.ProductionPlanner.OpenPlan), FormButtonVariant.Subtle);
            openPlan.AddToClassList("recipe-viewer__open-plan");
            openPlan.OnClicked.Subscribe(_ => _entryCommands.OpenPlanner(_lifetime.Token));
            panel.Add(openPlan);
```

`RecipeViewer.uss` の `.recipe-viewer .recipe-viewer__add-to-plan` の規則の直前に足す:

```css
/* パネル上部の「生産計画を開く」。品目の選択に関わらず出し、幅は中身に合わせて左へ寄せる */
/* "Open production plan" at the top of the panel; shown regardless of selection and left-aligned at its content width */
.recipe-viewer .recipe-viewer__open-plan {
    margin-bottom: var(--mantine-spacing-xs);
    align-self: flex-start;
    flex-shrink: 0;
}
```

- [x] **Step 7: コンパイルし、新旧のテストを通す**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "ProductionPlannerOpenEntryTest|ProductionPlannerEntryCommandsTest|RecipeViewerOpenPlanTest|RecipeViewerViewTest|RecipeViewerRelayoutHoldTest|ProductionPlannerScreenOpenCloseTest"`
Expected: ErrorCount 0 / PASS。`RecipeViewerViewTest` の寸法の件（パネルの高さ 300・432.983、1 件ならスクロールバーが出ない、追加ボタンと項目の間 17px）は、ボタンがパネル内の流れに入るので落ちる恐れがある。落ちたら期待値を書き換えず、ボタンをパネルの外（`RecipeViewerView` のルートで `Add(panel)` の直前、`Insert(0, openPlan)`）へ移し、USS の `margin-bottom` を残したまま再実行する。その場合は新しい `RecipeViewerOpenPlanTest` の `Assert.IsTrue(view.Q<GamePanel>("recipe-viewer").worldBound.Contains(button.worldBound.center));` を `Assert.LessOrEqual(button.worldBound.yMax, view.Q<GamePanel>("recipe-viewer").worldBound.yMin + 0.5f, "パネルの外の上部にある");` に替え（案内文・見出しより上の 2 つの Assert はそのまま）、判断記録に「パネルの外の上部へ置いた。理由: 既存寸法の検証を保つため」と 1 行足す。

- [x] **Step 8: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/IProductionPlannerEntryCommands.cs moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlannerEntryCommands.cs moorestech_client/Assets/Scripts/Client.Ui/Screens/Recipe/RecipeViewerView.cs moorestech_client/Assets/Scripts/Client.Ui/Screens/Recipe/RecipeViewer.uss moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Recipe/RecipeScreenFixtures.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlannerEntryTestDoubles.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlannerOpenEntryTest.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Recipe/Viewer/RecipeViewerOpenPlanTest.cs
git add moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlannerOpenEntryTest.cs.meta moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Recipe/Viewer/RecipeViewerOpenPlanTest.cs.meta
git commit -m "レシピビューアに目標を足さずに生産計画を開くボタンを足す

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

（`.meta` は Unity がコンパイル時に作ったものだけを足す。無ければ 2 行目の `git add` は飛ばす。）

### Task 4: 計画のセーブ形式に再生工程の欄を足す（版 14・移行・転送・クライアントの計画モデル）

再生工程のモジュールと箱の位置を保存するため、工程の識別を「素材＋役割（＋再生レシピ）」にする。サーバーの検証は工程設定・箱の位置を素材ごとに一意で要求しているので、通常の欄はそのまま残し、再生だけの欄を別に足す（通常の欄に「再生なら使う」レシピの欄を同居させない）。クライアントはサーバーのコードもコンパイルするので、サーバーとクライアントのモデルを 1 タスクで緑にする。計算はまだ再生工程を出さないので、このタスクの終わりでは再生の欄は空のまま往復するだけ。

**Files:**
- Create: `moorestech_server/Assets/Scripts/Game.ProductionPlan/ProductionPlanRegenerationJsonObject.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.ProductionPlan/ProductionPlanJsonObject.cs`（全体）
- Modify: `moorestech_server/Assets/Scripts/Game.ProductionPlan/ProductionPlanValidator.cs:27-37,45-51,99-109`
- Create: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/ProductionPlan/ProductionPlanRegenerationMessagePack.cs`
- Modify: `moorestech_server/Assets/Scripts/Server.Event/EventReceive/ProductionPlan/ProductionPlanMessagePack.cs:16-52`
- Modify: `moorestech_server/Assets/Scripts/Game.SaveLoad/Json/WorldVersions/WorldSaveAllInfo.cs:27`
- Create: `moorestech_server/Assets/Scripts/Game.SaveLoad/Migration/Steps/V13ToV14/ProductionPlanRegenerationFiller.cs`
- Create: `moorestech_server/Assets/Scripts/Game.SaveLoad/Migration/Steps/V13ToV14/SaveMigrationStepV13ToV14.cs`
- Modify: `moorestech_server/Assets/Scripts/Server.Boot/Composition/SaveAndEventServiceRegistration.cs:129`（＋`using`）
- Modify（連鎖の配列と `using` だけ）: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/SaveLoad/SaveMigrationChainTest.cs:148`、`moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/SaveLoadPreparerTestFixture.cs:48`、`moorestech_server/Assets/Scripts/Tests/UnitTest/Game/SaveLoad/Migration/SaveMigrationStepV7ToV8Test.cs:134`、`moorestech_server/Assets/Scripts/Tests/UnitTest/Game/SaveLoad/Migration/SaveMigrationStepV8ToV9Test.cs:164`
- Modify: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/ProductionPlan/ProductionPlanDatastoreTest.cs:140-150`（`Plan` の作り方）
- Modify: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/ProductionPlanSaveLoadTest.cs`（往復の件に再生の欄を足す）
- Create: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/SaveLoad/Migration/V13ToV14/SaveMigrationStepV13ToV14Test.cs`
- Create: `moorestech_server/Assets/Scripts/Tests/CombinedTest/Game/SaveLoad/ProductionPlanRegenerationMigrationLoadTest.cs`
- Create: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/ProductionPlan/ProductionPlanRegenerationValidatorTest.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/Model/ProcessKey.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/Model/PlanRegenerationSetting.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/Model/PlanNodePosition.cs`（全体）
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/Model/ProductionPlanSnapshot.cs`（全体）
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/ProductionPlanSnapshotConverter.cs:40-52`
- Modify: `moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan/ProductionPlanWireWriter.cs:16-22`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlanEditing.cs`（全体）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlanEdits.cs:166-187`（`MoveNodeEdit` を工程キーにする）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ProductionPlanResult.cs:49-53`（工程キーで引く版を足す）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Graph/PlanGraphAutoLayout.cs:61`（保存位置の型の追従のみ）
- Modify（`new ProductionPlanSnapshot(`・`new PlanNodePosition(` の追従のみ）: `Client.Tests/EditModeInPlayingTest/Ui/ProductionPlanner/ProductionPlannerScreenOpenCloseTest.cs:78`、`Client.Tests/ProductionPlan/ClientProductionPlanStoreTest.cs`、`Client.Tests/ProductionPlan/ProductionPlanSnapshotConverterTest.cs`、`Client.Tests/Ui/Screens/ProductionPlanner/PlanGraphTabViewTest.cs`、`Client.Tests/Ui/Screens/ProductionPlanner/ProductionPlannerScreenTestKit.cs`、`Client.Tests/Ui/State/ProductionPlanner/Calculation/ProductionCatalogFixture.cs`、`Client.Tests/Ui/State/ProductionPlanner/Calculation/ProductionPlanCalculatorTest.cs:137`、`Client.Tests/Ui/State/ProductionPlanner/Calculation/V8/ProductionPlanV8ConvergenceTest.cs`、`Client.Tests/Ui/State/ProductionPlanner/Catalog/ProductionCatalogFromMasterTest.cs`、`Client.Tests/Ui/State/ProductionPlanner/ViewModel/PlanGraphBuilderTest.cs:32,40`（いずれも `moorestech_client/Assets/Scripts/` の下）
- Modify（`SetNodePosition`・`TryGetNodePosition` の素材渡しの追従のみ）: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlanEditingTest.cs:45-49`、`moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/PlanGraphTabViewTest.cs:134`、`moorestech_client/Assets/Scripts/Client.Tests/ProductionPlan/ProductionPlanSnapshotConverterTest.cs:48`
- Modify（`TryGetNodePosition` の追従のみ）: `.agents/skills/unity-playmode-recorded-playtest/scenarios/uitk/production-planner/uitk-production-planner.cs:93,95`（録画のシナリオは asmdef の外で実行時にコンパイルされ、`uloop compile` では壊れたことが分からないため、ここで直す）
- Create: `moorestech_client/Assets/Scripts/Client.Tests/ProductionPlan/ProductionPlanRegenerationWireTest.cs`

**Interfaces:**
- Consumes: 既存 `ISaveMigrationStep`・`ISaveMigrationPart`・`MigrationSaveJson.RunParts/IsAbsentOrNull`・`SaveMigrationChain.ForCurrentVersion`、`ProductionPlanValidator.MaxProcesses/MaxModulesPerProcess`、`MaterialKey`
- Produces（Task 5〜7 が使う）:
  - `public abstract class ProcessKey : IEquatable<ProcessKey>`（`MaterialKey Material`、`string ToNodeKey()`、`static StandardProcessKey Standard(MaterialKey)`、`static RegenerationProcessKey Regeneration(MaterialKey, Guid recipeGuid)`）、`public sealed class StandardProcessKey : ProcessKey`、`public sealed class RegenerationProcessKey : ProcessKey`（`Guid RecipeGuid`＝再生レシピの `BaseRecipeGuid`）
  - `public sealed class PlanRegenerationSetting`（`RegenerationProcessKey Key`、`IReadOnlyList<Guid> ModuleItemGuids`、`bool IsDefault`、`static Default(RegenerationProcessKey)`）
  - `PlanNodePosition.Process`（`ProcessKey`。旧 `Material` は消す）
  - `ProductionPlanSnapshot` の ctor `(Guid, string, IReadOnlyList<PlanTarget>, PlanBeltChoice, IReadOnlyList<PlanProcessSetting>, IReadOnlyList<PlanRegenerationSetting>, IReadOnlyList<PlanNodePosition>)`、`.RegenerationSettings`、`GetRegenerationSetting(RegenerationProcessKey)`、`ModulesOf(ProcessKey)`、`TryGetNodePosition(ProcessKey, out Vector2)`
  - `ProductionPlanEditing.SetRegenerationSetting(plan, PlanRegenerationSetting)`・`SetModules(plan, ProcessKey, IReadOnlyList<Guid>)`・`SetNodePosition(plan, ProcessKey, Vector2)`
  - `ProductionPlanResult.TryGetProcess(ProcessKey, out ProcessResult)`（このタスクでは通常工程だけを引く。Task 5 で `Key` 一致に置き換える）
  - セーブ・転送の欄 `regenerationProcesses`（`materialKind`・`materialGuid`・`recipeGuid`・`moduleItemGuids`）と `regenerationNodePositions`（`materialKind`・`materialGuid`・`recipeGuid`・`x`・`y`）、MessagePack の `Key(6)`・`Key(7)`
  - `WorldSaveAllInfo.CurrentVersion = 14`、`SaveMigrationStepV13ToV14`

- [x] **Step 1: サーバーのテストを書く**

`Tests/UnitTest/Game/SaveLoad/Migration/V13ToV14/SaveMigrationStepV13ToV14Test.cs`（雛形は同じ階層の `V12ToV13/SaveMigrationStepV12ToV13Test.cs`）:

```csharp
using System.Text.RegularExpressions;
using Game.ProductionPlan;
using Game.SaveLoad.Migration;
using Game.SaveLoad.Migration.Steps.V13ToV14;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.UnitTest.Game.SaveLoad.Migration.V13ToV14
{
    public class SaveMigrationStepV13ToV14Test
    {
        private const string Plan = "{\"planGuid\":\"10000000-0000-4000-8000-000000000001\",\"name\":\"鉄\",\"targets\":[],\"belt\":{\"mode\":0},\"processes\":[],\"nodePositions\":[]}";

        [Test]
        public void 計画に再生の欄が無ければ空の配列で足すTest()
        {
            var result = new SaveMigrationStepV13ToV14().Migrate(JObject.Parse($"{{\"worldVersion\":13,\"productionPlans\":[{Plan}]}}"));
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            var plan = (JObject)result.Save["productionPlans"][0];
            Assert.AreEqual(0, ((JArray)plan["regenerationProcesses"]).Count);
            Assert.AreEqual(0, ((JArray)plan["regenerationNodePositions"]).Count);
            // 変換後の計画はロードと同じ型変換と検証を通る
            // The converted plan passes the same deserialization and validation as load
            Assert.IsTrue(ProductionPlanValidator.TryValidate(plan.ToObject<ProductionPlanJsonObject>(), out var reason), reason);
        }

        [Test]
        public void 明示nullも空の配列で足すTest()
        {
            var plan = JObject.Parse(Plan);
            plan["regenerationProcesses"] = JValue.CreateNull();
            var result = new SaveMigrationStepV13ToV14().Migrate(new JObject { ["worldVersion"] = 13, ["productionPlans"] = new JArray(plan) });
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.AreEqual(0, ((JArray)result.Save["productionPlans"][0]["regenerationProcesses"]).Count);
        }

        [Test]
        public void 二度流しても既にある欄は変えないTest()
        {
            var save = JObject.Parse($"{{\"worldVersion\":13,\"productionPlans\":[{Plan}]}}");
            var once = new SaveMigrationStepV13ToV14().Migrate(save).Save;
            ((JArray)once["productionPlans"][0]["regenerationProcesses"]).Add(new JObject { ["materialKind"] = 0 });
            var twice = new SaveMigrationStepV13ToV14().Migrate((JObject)once.DeepClone());
            Assert.IsTrue(twice.IsConverted, twice.FailureReason);
            Assert.AreEqual(1, ((JArray)twice.Save["productionPlans"][0]["regenerationProcesses"]).Count);
        }

        [Test]
        public void 配列でない欄は変換を拒むTest()
        {
            var plan = JObject.Parse(Plan);
            plan["regenerationNodePositions"] = 5;
            var save = new JObject { ["worldVersion"] = 13, ["productionPlans"] = new JArray(plan) };
            var original = save.DeepClone();
            LogAssert.Expect(LogType.Warning, new Regex("版13から版14へ変換できません"));
            var result = new SaveMigrationStepV13ToV14().Migrate(save);
            Assert.IsFalse(result.IsConverted);
            StringAssert.Contains("regenerationNodePositions", result.FailureReason);
            Assert.IsTrue(JToken.DeepEquals(original, save));
        }

        [Test]
        public void 計画でない要素と計画0件は素通しするTest()
        {
            var result = new SaveMigrationStepV13ToV14().Migrate(JObject.Parse("{\"worldVersion\":13,\"productionPlans\":[5]}"));
            Assert.IsTrue(result.IsConverted, result.FailureReason);
            Assert.AreEqual(5, result.Save["productionPlans"][0].Value<int>());
            Assert.IsTrue(new SaveMigrationStepV13ToV14().Migrate(JObject.Parse("{\"worldVersion\":13,\"productionPlans\":[]}")).IsConverted);
        }

        [Test]
        public void FromVersionは13Test()
        {
            Assert.AreEqual(13, new SaveMigrationStepV13ToV14().FromVersion);
        }
    }
}
```


`Tests/CombinedTest/Game/SaveLoad/ProductionPlanRegenerationMigrationLoadTest.cs`（実ロード。前例: 同じフォルダの `VerticalBlockDirectionMigrationLoadTest`）:

```csharp
using System;
using System.IO;
using System.Linq;
using Game.Paths;
using Game.ProductionPlan;
using Game.SaveLoad.Interface;
using Game.SaveLoad.Json;
using Game.SaveLoad.Json.WorldVersions;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Server.Boot;
using Tests.Module.TestMod;
using Tests.UnitTest.Game.ProductionPlan;

namespace Tests.CombinedTest.Game.SaveLoad
{
    // 版13の計画入りセーブが実ロードで版14へ上がり、計画が再生の空欄つきで戻ることを検証
    // Verify a version-13 save with a plan loads as version 14 and the plan returns with empty regeneration sections
    public class ProductionPlanRegenerationMigrationLoadTest
    {
        private static readonly Guid PlanGuid = Guid.Parse("10000000-0000-4000-8000-000000000013");
        private string _archiveRoot;

        [SetUp]
        public void SetUp()
        {
            _archiveRoot = SaveLoadPreparerTestFixture.ArchiveRootForThisRun();
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_archiveRoot)) Directory.Delete(_archiveRoot, true);
        }

        [Test]
        public void 版13の計画は再生の空欄を足してロードされる()
        {
            var original = BuildVersion13Save().ToString();

            // 一時ファイルをセーブパスにしてゲーム起動と同じ経路でロード
            // Load through the same path as game start with a temporary file as the save
            Directory.CreateDirectory(_archiveRoot);
            var sourcePath = WorldDataDirectory.FromWorldRoot(_archiveRoot).SaveJsonFilePath;
            File.WriteAllText(sourcePath, original);
            var options = new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory)
            {
                worldDataDirectory = WorldDataDirectory.FromServerDataMap(TestModDirectory.ForUnitTestModDirectory, sourcePath),
            };
            var (_, loadProvider) = new MoorestechServerDIContainerGenerator().Create(options);
            loadProvider.GetRequiredService<IWorldSaveDataLoader>().LoadOrInitialize();

            // 計画は目標と工程の設定を保ったまま、再生の欄は空で戻る
            // The plan keeps its targets and process settings; regeneration sections come back empty
            var plan = loadProvider.GetRequiredService<IProductionPlanLookup>().Plans.Single();
            Assert.AreEqual(PlanGuid, plan.PlanGuid);
            Assert.AreEqual(1, plan.Targets.Count);
            Assert.AreEqual(1, plan.NodePositions.Count);
            Assert.AreEqual(0, plan.RegenerationProcesses.Count);
            Assert.AreEqual(0, plan.RegenerationNodePositions.Count);

            // 原本は版13として退避され、再保存は現在版
            // The original is archived as version 13 and the re-save is at the current version
            var configuredDirectory = loadProvider.GetRequiredService<WorldDataDirectory>();
            Assert.AreEqual(original, File.ReadAllText(configuredDirectory.BackupSaveJsonPath(13)));
            var resaved = JObject.Parse(loadProvider.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
            Assert.AreEqual(WorldSaveAllInfo.CurrentVersion, resaved["worldVersion"].Value<int>());
            Assert.AreEqual(0, ((JArray)resaved["productionPlans"][0]["regenerationProcesses"]).Count);
        }

        // 現行のセーブに計画を1件作り、再生の欄を消して版13へ戻す
        // Create one plan in a current save, then drop the regeneration sections and stamp version 13
        private static JObject BuildVersion13Save()
        {
            var (_, provider) = new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            var plan = ProductionPlanDatastoreTest.Plan(PlanGuid, "鉄", 30);
            plan.NodePositions.Add(new ProductionPlanNodePositionJsonObject(PlanMaterialKindJson.Item, PlanGuid, 12.5f, -3f));
            Assert.AreEqual(ProductionPlanEditResult.Success, provider.GetRequiredService<IProductionPlanMutation>().Create(plan));
            var save = JObject.Parse(provider.GetRequiredService<AssembleSaveJsonText>().AssembleSaveJson());
            foreach (var entry in (JArray)save["productionPlans"])
            {
                ((JObject)entry).Remove("regenerationProcesses");
                ((JObject)entry).Remove("regenerationNodePositions");
            }
            save["worldVersion"] = 13;
            return save;
        }
    }
}
```

（この件はスキルの「実ロード検証」と同じ `MoorestechServerDIContainerGenerator.Create` → `IWorldSaveDataLoader.LoadOrInitialize` の経路をファイル越しに通す。）

`Tests/UnitTest/Game/ProductionPlan/ProductionPlanRegenerationValidatorTest.cs`:

```csharp
using System;
using System.Collections.Generic;
using Game.ProductionPlan;
using NUnit.Framework;

namespace Tests.UnitTest.Game.ProductionPlan
{
    /// <summary>
    /// 再生工程の欄の形の検証（素材＋再生レシピで一意・通常と合わせた件数の上限）
    /// Shape checks for the regeneration sections (unique per material and recycling recipe, size cap shared with standard)
    /// </summary>
    public class ProductionPlanRegenerationValidatorTest
    {
        private static readonly Guid Material = Guid.Parse("20000000-0000-4000-8000-000000000001");
        private static readonly Guid RecipeA = Guid.Parse("20000000-0000-4000-8000-0000000000a1");
        private static readonly Guid RecipeB = Guid.Parse("20000000-0000-4000-8000-0000000000b1");

        [Test]
        public void 同じ素材でも再生レシピが違えば並べられ同じ組は重複で拒む()
        {
            var plan = ProductionPlanDatastoreTest.Plan(Guid.NewGuid(), "再生", 10);
            plan.RegenerationProcesses.Add(Process(RecipeA));
            plan.RegenerationProcesses.Add(Process(RecipeB));
            plan.RegenerationNodePositions.Add(new ProductionPlanRegenerationNodePositionJsonObject(PlanMaterialKindJson.Item, Material, RecipeA, 1f, 2f));
            plan.NodePositions.Add(new ProductionPlanNodePositionJsonObject(PlanMaterialKindJson.Item, Material, 3f, 4f));
            Assert.IsTrue(ProductionPlanValidator.TryValidate(plan, out var reason), reason);

            plan.RegenerationProcesses.Add(Process(RecipeA));
            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out reason));
            StringAssert.Contains("duplicated", reason);
        }

        [Test]
        public void 再生レシピの無い欄と壊れたモジュールは拒む()
        {
            var plan = ProductionPlanDatastoreTest.Plan(Guid.NewGuid(), "再生", 10);
            plan.RegenerationProcesses.Add(new ProductionPlanRegenerationProcessJsonObject(PlanMaterialKindJson.Item, Material, Guid.Empty, new List<string>()));
            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out _));

            plan.RegenerationProcesses.Clear();
            plan.RegenerationProcesses.Add(new ProductionPlanRegenerationProcessJsonObject(PlanMaterialKindJson.Item, Material, RecipeA, new List<string> { "x" }));
            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out _));
        }

        [Test]
        public void 件数の上限は通常と再生の合計で数える()
        {
            var plan = ProductionPlanDatastoreTest.Plan(Guid.NewGuid(), "再生", 10);
            for (var i = 0; i < ProductionPlanValidator.MaxProcesses; i++)
                plan.RegenerationNodePositions.Add(new ProductionPlanRegenerationNodePositionJsonObject(PlanMaterialKindJson.Item, Material, Guid.NewGuid(), i, 0f));
            Assert.IsTrue(ProductionPlanValidator.TryValidate(plan, out var reason), reason);

            plan.NodePositions.Add(new ProductionPlanNodePositionJsonObject(PlanMaterialKindJson.Item, Material, 0f, 0f));
            Assert.IsFalse(ProductionPlanValidator.TryValidate(plan, out reason));
            StringAssert.Contains("nodePositions", reason);
        }

        private static ProductionPlanRegenerationProcessJsonObject Process(Guid recipe) =>
            new(PlanMaterialKindJson.Item, Material, recipe, new List<string> { Guid.Empty.ToString() });
    }
}
```

`ProductionPlanSaveLoadTest.セーブとロードで計画が戻る` の `plan.NodePositions.Add(...)` の直後に足す（往復の比較 `JToken.DeepEquals` がそのまま再生の欄も見る）:

```csharp
            var recipeGuid = Guid.Parse("10000000-0000-4000-8000-0000000000a1");
            plan.RegenerationProcesses.Add(new ProductionPlanRegenerationProcessJsonObject(PlanMaterialKindJson.Item, planGuid, recipeGuid, new System.Collections.Generic.List<string> { Guid.NewGuid().ToString() }));
            plan.RegenerationNodePositions.Add(new ProductionPlanRegenerationNodePositionJsonObject(PlanMaterialKindJson.Item, planGuid, recipeGuid, -40f, 8f));
```

- [x] **Step 2: テストが落ちることを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `SaveMigrationStepV13ToV14`・`RegenerationProcesses`・`ProductionPlanRegenerationProcessJsonObject` が無いのでコンパイルエラー

- [x] **Step 3: セーブ形と検証を書く**

`Game.ProductionPlan/ProductionPlanRegenerationJsonObject.cs`:

```csharp
using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace Game.ProductionPlan
{
    /// <summary>
    /// 再生工程の設定。機械と作り方は再生レシピで決まるので、素材・再生レシピ・モジュールだけを持つ
    /// Settings of a regeneration process; the recycling recipe fixes machine and route, so it holds only material, recipe and modules
    /// </summary>
    public class ProductionPlanRegenerationProcessJsonObject
    {
        [JsonProperty("materialKind", Required = Required.Always)] public PlanMaterialKindJson MaterialKind;
        [JsonProperty("materialGuid", Required = Required.Always)] public string MaterialGuidStr;
        [JsonProperty("recipeGuid", Required = Required.Always)] public string RecipeGuidStr;
        [JsonProperty("moduleItemGuids", Required = Required.Always)] public List<string> ModuleItemGuidStrs;

        internal ProductionPlanRegenerationProcessJsonObject Copy()
        {
            var copy = (ProductionPlanRegenerationProcessJsonObject)MemberwiseClone();
            copy.ModuleItemGuidStrs = new List<string>(ModuleItemGuidStrs);
            return copy;
        }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanRegenerationProcessJsonObject()
        {
        }

        public ProductionPlanRegenerationProcessJsonObject(PlanMaterialKindJson materialKind, Guid materialGuid, Guid recipeGuid, List<string> moduleItemGuidStrs)
        {
            MaterialKind = materialKind;
            MaterialGuidStr = materialGuid.ToString();
            RecipeGuidStr = recipeGuid.ToString();
            ModuleItemGuidStrs = moduleItemGuidStrs;
        }
    }

    /// <summary>
    /// 再生工程の箱の位置（素材と再生レシピの組ごとに1つ）
    /// Box position of a regeneration process (one per material and recycling recipe)
    /// </summary>
    public class ProductionPlanRegenerationNodePositionJsonObject
    {
        [JsonProperty("materialKind", Required = Required.Always)] public PlanMaterialKindJson MaterialKind;
        [JsonProperty("materialGuid", Required = Required.Always)] public string MaterialGuidStr;
        [JsonProperty("recipeGuid", Required = Required.Always)] public string RecipeGuidStr;
        [JsonProperty("x", Required = Required.Always)] public float X;
        [JsonProperty("y", Required = Required.Always)] public float Y;

        internal ProductionPlanRegenerationNodePositionJsonObject Copy() => (ProductionPlanRegenerationNodePositionJsonObject)MemberwiseClone();

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanRegenerationNodePositionJsonObject()
        {
        }

        public ProductionPlanRegenerationNodePositionJsonObject(PlanMaterialKindJson materialKind, Guid materialGuid, Guid recipeGuid, float x, float y)
        {
            MaterialKind = materialKind;
            MaterialGuidStr = materialGuid.ToString();
            RecipeGuidStr = recipeGuid.ToString();
            X = x;
            Y = y;
        }
    }
}
```

`ProductionPlanJsonObject.cs`:
- `nodePositions` の行の下に足す:

```csharp
        [JsonProperty("regenerationProcesses", Required = Required.Always)] public List<ProductionPlanRegenerationProcessJsonObject> RegenerationProcesses;
        [JsonProperty("regenerationNodePositions", Required = Required.Always)] public List<ProductionPlanRegenerationNodePositionJsonObject> RegenerationNodePositions;
```

- `Copy()` の `copy.NodePositions = ...` の下に `copy.RegenerationProcesses = RegenerationProcesses.ConvertAll(process => process.Copy());` と `copy.RegenerationNodePositions = RegenerationNodePositions.ConvertAll(node => node.Copy());` を足す。
- 公開コンストラクタを次にする（呼び出しは `ProductionPlanMessagePack.ToJson`・`ProductionPlanWireWriter`・`ProductionPlanDatastoreTest.Plan` の 3 か所。デフォルト引数は使わない）:

```csharp
        public ProductionPlanJsonObject(Guid planGuid, string name, List<ProductionPlanTargetJsonObject> targets, ProductionPlanBeltJsonObject belt,
            List<ProductionPlanProcessJsonObject> processes, List<ProductionPlanNodePositionJsonObject> nodePositions,
            List<ProductionPlanRegenerationProcessJsonObject> regenerationProcesses, List<ProductionPlanRegenerationNodePositionJsonObject> regenerationNodePositions)
        {
            PlanGuidStr = planGuid.ToString();
            Name = name;
            Targets = targets;
            Belt = belt;
            Processes = processes;
            NodePositions = nodePositions;
            RegenerationProcesses = regenerationProcesses;
            RegenerationNodePositions = regenerationNodePositions;
        }
```

`ProductionPlanValidator.cs`:
- `Validate` の先頭の 2 つの件数検査を次にする（クライアントは通常と再生の箱を 1 つの一覧で扱うので、上限は合計で数える）:

```csharp
            // 上限は通常と再生の合計で数える（クライアントは両方を1つの箱の一覧で扱う）
            // Count the cap over standard and regeneration together (the client treats both as one list of boxes)
            if (MaxProcesses < Count(plan?.Processes) + Count(plan?.RegenerationProcesses))
            {
                reason = $"processes must be 0..{MaxProcesses} including regeneration";
                return ProductionPlanEditResult.ProcessesFull;
            }
            if (MaxProcesses < Count(plan?.NodePositions) + Count(plan?.RegenerationNodePositions))
            {
                reason = $"nodePositions must be 0..{MaxProcesses} including regeneration";
                return ProductionPlanEditResult.NodePositionsFull;
            }
```

- `Check()` の `if (plan.NodePositions == null) ...` の下に `if (plan.RegenerationProcesses == null) return $"regenerationProcesses must be 0..{MaxProcesses}";` と `if (plan.RegenerationNodePositions == null) return $"regenerationNodePositions must be 0..{MaxProcesses}";` を足し、最後の行を `return CheckTargets() ?? CheckBelt() ?? CheckProcesses() ?? CheckNodes() ?? CheckRegenerationProcesses() ?? CheckRegenerationNodes();` にする。
- `CheckProcesses` のモジュール 2 行（件数の行と `foreach`）を `var modules = CheckModules(process.ModuleItemGuidStrs); if (modules != null) return modules;` に置き換え、`CheckNodes` の後に足す:

```csharp
            string CheckRegenerationProcesses()
            {
                var seen = new HashSet<(PlanMaterialKindJson, Guid, Guid)>();
                foreach (var process in plan.RegenerationProcesses)
                {
                    if (process == null || !TryRegenerationKey(process.MaterialKind, process.MaterialGuidStr, process.RecipeGuidStr, out var key)) return "regeneration process is malformed";
                    if (!seen.Add(key)) return $"regeneration process {process.MaterialGuidStr}/{process.RecipeGuidStr} is duplicated";
                    var modules = CheckModules(process.ModuleItemGuidStrs);
                    if (modules != null) return modules;
                }
                return null;
            }

            string CheckRegenerationNodes()
            {
                var seen = new HashSet<(PlanMaterialKindJson, Guid, Guid)>();
                foreach (var node in plan.RegenerationNodePositions)
                {
                    if (node == null || !TryRegenerationKey(node.MaterialKind, node.MaterialGuidStr, node.RecipeGuidStr, out var key)) return "regeneration node position is malformed";
                    if (!seen.Add(key)) return $"regeneration node position {node.MaterialGuidStr}/{node.RecipeGuidStr} is duplicated";
                    if (!float.IsFinite(node.X) || !float.IsFinite(node.Y)) return "regeneration node position is not finite";
                }
                return null;
            }

            // 再生のキー（素材の種類・素材・再生レシピ）の不正形の判定と取り出しはここだけ（設定と箱の位置が共有）
            // The only place that rejects malformed regeneration keys (kind, material, recipe) and parses them; shared by settings and positions
            bool TryRegenerationKey(PlanMaterialKindJson kind, string materialGuid, string recipeGuid, out (PlanMaterialKindJson, Guid, Guid) key)
            {
                key = default;
                if (!Enum.IsDefined(typeof(PlanMaterialKindJson), kind) || !IsGuid(materialGuid) || !IsGuid(recipeGuid)) return false;
                key = (kind, Guid.Parse(materialGuid), Guid.Parse(recipeGuid));
                return true;
            }

            string CheckModules(List<string> modules)
            {
                if (modules == null || MaxModulesPerProcess < modules.Count) return $"modules must be 0..{MaxModulesPerProcess}";
                // 空の枠は Guid.Empty で保存する（判断記録 D17）ので、モジュールだけは Empty も通す
                // Empty slots are saved as Guid.Empty (decision D17), so modules alone accept Empty
                foreach (var module in modules) if (!IsGuidOrEmptySlot(module)) return "module item Guid is malformed";
                return null;
            }
```

- クラスの末尾（`Validate` の後）に足す: `private static int Count<T>(List<T> list) => list?.Count ?? 0;`

（ファイルは 170 行前後。200 行を超えたら `CheckRegenerationProcesses`・`CheckRegenerationNodes`・`TryRegenerationKey` を同じフォルダの `ProductionPlanRegenerationValidator`〈`internal static`〉へ出す。`ProductionPlanDatastore` は再生の欄を触らないので変えない。）

- [x] **Step 4: 転送形を書く**

`Server.Event/EventReceive/ProductionPlan/ProductionPlanRegenerationMessagePack.cs`:

```csharp
using System;
using System.Collections.Generic;
using Game.ProductionPlan;
using MessagePack;

namespace Server.Event.EventReceive.ProductionPlan
{
#pragma warning disable CS0618
    /// <summary>
    /// 再生工程の設定と箱の位置の転送形。セーブ形と1対1
    /// Wire forms of regeneration settings and box positions; 1:1 with the saved forms
    /// </summary>
    [MessagePackObject]
    public class ProductionPlanRegenerationProcessMessagePack
    {
        [Key(0)] public int MaterialKind { get; set; }
        [Key(1)] public string MaterialGuidStr { get; set; }
        [Key(2)] public string RecipeGuidStr { get; set; }
        [Key(3)] public List<string> ModuleItemGuidStrs { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanRegenerationProcessMessagePack() { }

        public static ProductionPlanRegenerationProcessMessagePack FromJson(ProductionPlanRegenerationProcessJsonObject p) => new()
        {
            MaterialKind = (int)p.MaterialKind, MaterialGuidStr = p.MaterialGuidStr, RecipeGuidStr = p.RecipeGuidStr, ModuleItemGuidStrs = new List<string>(p.ModuleItemGuidStrs),
        };

        public ProductionPlanRegenerationProcessJsonObject ToJson() => new()
        {
            MaterialKind = (PlanMaterialKindJson)MaterialKind, MaterialGuidStr = MaterialGuidStr, RecipeGuidStr = RecipeGuidStr, ModuleItemGuidStrs = ModuleItemGuidStrs,
        };
    }

    [MessagePackObject]
    public class ProductionPlanRegenerationNodePositionMessagePack
    {
        [Key(0)] public int MaterialKind { get; set; }
        [Key(1)] public string MaterialGuidStr { get; set; }
        [Key(2)] public string RecipeGuidStr { get; set; }
        [Key(3)] public float X { get; set; }
        [Key(4)] public float Y { get; set; }

        [Obsolete("デシリアライズ用のコンストラクタです。基本的に使用しないでください。")]
        public ProductionPlanRegenerationNodePositionMessagePack() { }

        public static ProductionPlanRegenerationNodePositionMessagePack FromJson(ProductionPlanRegenerationNodePositionJsonObject n) => new()
        {
            MaterialKind = (int)n.MaterialKind, MaterialGuidStr = n.MaterialGuidStr, RecipeGuidStr = n.RecipeGuidStr, X = n.X, Y = n.Y,
        };

        public ProductionPlanRegenerationNodePositionJsonObject ToJson() => new()
        {
            MaterialKind = (PlanMaterialKindJson)MaterialKind, MaterialGuidStr = MaterialGuidStr, RecipeGuidStr = RecipeGuidStr, X = X, Y = Y,
        };
    }
#pragma warning restore CS0618
}
```

`ProductionPlanMessagePack.cs`:
- `[Key(5)]` の行の下に足す:

```csharp
        [Key(6)] public List<ProductionPlanRegenerationProcessMessagePack> RegenerationProcesses { get; set; }
        [Key(7)] public List<ProductionPlanRegenerationNodePositionMessagePack> RegenerationNodePositions { get; set; }
```

- `FromJson` の `NodePositions = ...` の下に `RegenerationProcesses = plan.RegenerationProcesses.Select(ProductionPlanRegenerationProcessMessagePack.FromJson).ToList(),` と `RegenerationNodePositions = plan.RegenerationNodePositions.Select(ProductionPlanRegenerationNodePositionMessagePack.FromJson).ToList(),` を足す。
- `ToJson` の最後の引数 `NodePositions?.Select(n => n?.ToJson()).ToList());` を `NodePositions?.Select(n => n?.ToJson()).ToList(),` にし、続けて `RegenerationProcesses?.Select(p => p?.ToJson()).ToList(),` と `RegenerationNodePositions?.Select(n => n?.ToJson()).ToList());` を足す（欠けた欄は null のまま渡し、`ProductionPlanDatastore` の検証が「must be 0..」で拒む）。

- [x] **Step 5: 版を上げて移行ステップを書き、連鎖に登録する**

`WorldSaveAllInfo.cs:27` を `public const int CurrentVersion = 14;` にする。

`Game.SaveLoad/Migration/Steps/V13ToV14/ProductionPlanRegenerationFiller.cs`:

```csharp
using System.Collections.Generic;
using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V13ToV14
{
    /// <summary>
    /// 各計画に再生工程の設定と箱の位置の欄を空の配列で足す（冪等）。版13まで再生工程は保存されず、空が実値である
    /// Add the regeneration settings and box positions to each plan as empty arrays (idempotent); version 13 never saved regeneration, so empty is the real value
    /// </summary>
    public sealed class ProductionPlanRegenerationFiller : ISaveMigrationPart
    {
        private const string PlansKey = "productionPlans";
        private static readonly string[] RegenerationKeys = { "regenerationProcesses", "regenerationNodePositions" };

        private readonly List<(JObject Plan, string Key)> _fillTargets = new();

        public bool TryPrepare(JObject save, out string failureReason)
        {
            failureReason = null;
            var plans = save[PlansKey];
            if (MigrationSaveJson.IsAbsentOrNull(plans)) return true; // silent-ok: 版12→13 が必ず足す節で、欠けていればロード前の必須項目検査が止める / WorldSaveRequiredFieldGuard のエラー
            if (plans is not JArray entries) return MigrationSaveJson.Reject($"{PlansKey} が配列ではありません。 value={plans}", out failureReason);

            foreach (var entry in entries)
            {
                if (entry is not JObject plan) continue; // silent-ok: 計画でない要素はロード時に計画単位で隔離される / ProductionPlanDatastore の警告ログ
                foreach (var key in RegenerationKeys)
                {
                    // 欠損と明示nullは空で補い、配列は素通しする（冪等）
                    // Fill absence and explicit null with empty; pass arrays through (idempotent)
                    var existing = plan[key];
                    if (MigrationSaveJson.IsAbsentOrNull(existing)) _fillTargets.Add((plan, key));
                    else if (existing is not JArray) return MigrationSaveJson.Reject($"{PlansKey}[].{key} が配列ではありません。 value={existing}", out failureReason);
                }
            }
            return true;
        }

        public string ApplyAndSummarize()
        {
            foreach (var (plan, key) in _fillTargets) plan[key] = new JArray();
            return $"生産計画の再生の欄={_fillTargets.Count}件を空の配列で追加";
        }
    }
}
```


`Game.SaveLoad/Migration/Steps/V13ToV14/SaveMigrationStepV13ToV14.cs`:

```csharp
using Game.SaveLoad.Migration.Steps.Shared;
using Newtonsoft.Json.Linq;

namespace Game.SaveLoad.Migration.Steps.V13ToV14
{
    // V13→V14: 生産計画に再生工程の設定と箱の位置の欄を空で足す
    // V13->V14: add empty regeneration settings and box positions to production plans
    public sealed class SaveMigrationStepV13ToV14 : ISaveMigrationStep
    {
        public int FromVersion => 13;

        public SaveMigrationStepResult Migrate(JObject save)
        {
            var parts = new ISaveMigrationPart[]
            {
                new ProductionPlanRegenerationFiller(),
            };
            return MigrationSaveJson.RunParts(FromVersion, parts, save);
        }
    }
}
```

連鎖の 5 か所（`SaveAndEventServiceRegistration.cs:129`・`SaveMigrationChainTest.cs:148`・`SaveLoadPreparerTestFixture.cs:48`・`SaveMigrationStepV7ToV8Test.cs:134`・`SaveMigrationStepV8ToV9Test.cs:164`）の配列の末尾 `new SaveMigrationStepV12ToV13()` の後に `, new SaveMigrationStepV13ToV14()` を足し、各ファイルの `using Game.SaveLoad.Migration.Steps.V12ToV13;` の下に `using Game.SaveLoad.Migration.Steps.V13ToV14;` を足す。

Run: `git grep -n "ForCurrentVersion(new" -- '*.cs'`
Expected: 5 行すべてに `new SaveMigrationStepV13ToV14()` が入っている。

`ProductionPlanDatastoreTest.Plan`（140 行目〜）の `new ProductionPlanJsonObject(` の最後の 2 引数（`processes`・`nodePositions` の空リスト）の後に `new List<ProductionPlanRegenerationProcessJsonObject>(), new List<ProductionPlanRegenerationNodePositionJsonObject>()` を足す（`using System.Collections.Generic;` が無ければ足す）。

- [x] **Step 6: クライアントの計画モデルを書く**

`Client.Game/InGame/ProductionPlan/Model/ProcessKey.cs`:

```csharp
using System;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// 計画の工程の識別子。通常工程は素材ごとに1つ、再生工程は素材と再生レシピの組で1つ。役割は派生型で分け、再生レシピは再生側だけが持つ
    /// Identity of a plan process: one standard process per material, one regeneration process per material and recycling recipe; the role is the subtype and only regeneration carries a recipe
    /// </summary>
    public abstract class ProcessKey : IEquatable<ProcessKey>
    {
        public MaterialKey Material { get; }

        protected ProcessKey(MaterialKey material)
        {
            Material = material;
        }

        public static StandardProcessKey Standard(MaterialKey material) => new(material);
        public static RegenerationProcessKey Regeneration(MaterialKey material, Guid recipeGuid) => new(material, recipeGuid);

        public abstract string ToNodeKey();
        public abstract bool Equals(ProcessKey other);
        public override bool Equals(object obj) => obj is ProcessKey other && Equals(other);
        public abstract override int GetHashCode();
        public override string ToString() => ToNodeKey();
    }

    public sealed class StandardProcessKey : ProcessKey
    {
        public StandardProcessKey(MaterialKey material) : base(material)
        {
        }

        // 通常工程は素材のキーのまま（既存の testid と録画に一致させる）
        // Standard processes keep the material key (matching existing testids and recordings)
        public override string ToNodeKey() => Material.ToNodeKey();
        public override bool Equals(ProcessKey other) => other is StandardProcessKey && Material.Equals(other.Material);
        public override int GetHashCode() => HashCode.Combine(0, Material);
    }

    public sealed class RegenerationProcessKey : ProcessKey
    {
        // 再生レシピの BaseRecipeGuid（レシピのレベル違いが替わっても同じ設定・位置に当たる）
        // The recycling recipe's BaseRecipeGuid (the same settings and position apply across level variants)
        public Guid RecipeGuid { get; }

        public RegenerationProcessKey(MaterialKey material, Guid recipeGuid) : base(material)
        {
            RecipeGuid = recipeGuid;
        }

        public override string ToNodeKey() => $"{Material.ToNodeKey()}/regeneration:{RecipeGuid:N}";
        public override bool Equals(ProcessKey other) => other is RegenerationProcessKey regeneration && Material.Equals(regeneration.Material) && RecipeGuid == regeneration.RecipeGuid;
        public override int GetHashCode() => HashCode.Combine(1, Material, RecipeGuid);
    }
}
```

`Client.Game/InGame/ProductionPlan/Model/PlanRegenerationSetting.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;

namespace Client.Game.InGame.ProductionPlan.Model
{
    /// <summary>
    /// 再生工程の設定（モジュールだけ。機械と作り方は再生レシピで決まる）
    /// Settings of a regeneration process (modules only; the recycling recipe fixes machine and route)
    /// </summary>
    public sealed class PlanRegenerationSetting
    {
        public RegenerationProcessKey Key { get; }
        public IReadOnlyList<Guid> ModuleItemGuids { get; }

        public PlanRegenerationSetting(RegenerationProcessKey key, IReadOnlyList<Guid> moduleItemGuids)
        {
            Key = key;
            ModuleItemGuids = Array.AsReadOnly(moduleItemGuids.ToArray());
        }

        public static PlanRegenerationSetting Default(RegenerationProcessKey key) => new(key, Array.Empty<Guid>());

        // 空の枠だけなら既定（保存しない）
        // Only empty slots means default (not saved)
        public bool IsDefault => ModuleItemGuids.All(guid => guid == Guid.Empty);
    }
}
```

`PlanNodePosition.cs` を次にする（`Material` を `Process` に改名して、全使用箇所をコンパイルエラーにする）:

```csharp
using UnityEngine;

namespace Client.Game.InGame.ProductionPlan.Model
{
    public sealed class PlanNodePosition
    {
        public ProcessKey Process { get; }
        public Vector2 Position { get; }

        public PlanNodePosition(ProcessKey process, Vector2 position)
        {
            Process = process;
            Position = position;
        }
    }
}
```

`ProductionPlanSnapshot.cs` を次にする:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Client.Game.InGame.ProductionPlan.Model
{
    public sealed class ProductionPlanSnapshot
    {
        public Guid PlanGuid { get; }
        public string Name { get; }
        public IReadOnlyList<PlanTarget> Targets { get; }
        public PlanBeltChoice Belt { get; }
        public IReadOnlyList<PlanProcessSetting> Processes { get; }
        public IReadOnlyList<PlanRegenerationSetting> RegenerationSettings { get; }
        public IReadOnlyList<PlanNodePosition> NodePositions { get; }

        public ProductionPlanSnapshot(Guid planGuid, string name, IReadOnlyList<PlanTarget> targets, PlanBeltChoice belt, IReadOnlyList<PlanProcessSetting> processes, IReadOnlyList<PlanRegenerationSetting> regenerationSettings, IReadOnlyList<PlanNodePosition> nodePositions)
        {
            PlanGuid = planGuid;
            Name = name;
            Targets = Array.AsReadOnly(targets.ToArray());
            Belt = belt;
            Processes = Array.AsReadOnly(processes.ToArray());
            RegenerationSettings = Array.AsReadOnly(regenerationSettings.ToArray());
            NodePositions = Array.AsReadOnly(nodePositions.ToArray());
        }

        public PlanProcessSetting GetProcessSetting(MaterialKey material)
        {
            foreach (var process in Processes)
            {
                if (process.Material.Equals(material)) return process;
            }
            return PlanProcessSetting.Default(material);
        }

        public PlanRegenerationSetting GetRegenerationSetting(RegenerationProcessKey key)
        {
            foreach (var setting in RegenerationSettings)
            {
                if (setting.Key.Equals(key)) return setting;
            }
            return PlanRegenerationSetting.Default(key);
        }

        // モジュールの持ち主の工程から、保存されたモジュールの列を引く（通常は素材の設定、再生は再生の設定）
        // Look up saved modules by the owning process (standard: the material's settings; regeneration: its own settings)
        public IReadOnlyList<Guid> ModulesOf(ProcessKey owner) => owner switch
        {
            StandardProcessKey standard => GetProcessSetting(standard.Material).ModuleItemGuids,
            RegenerationProcessKey regeneration => GetRegenerationSetting(regeneration).ModuleItemGuids,
            _ => throw new ArgumentException($"Unknown process key {owner}", nameof(owner)),
        };

        public bool TryGetNodePosition(ProcessKey process, out Vector2 position)
        {
            foreach (var node in NodePositions)
            {
                if (!node.Process.Equals(process)) continue;
                position = node.Position;
                return true;
            }
            position = default;
            return false;
        }
    }
}
```

（`TryGetNodePosition(MaterialKey, …)` の呼び出しが残っていればコンパイルエラーになるので、`ProcessKey.Standard(素材)` を渡す形に直す。録画のシナリオ `uitk-production-planner.cs` の 93・95 行目の `store.Plans.Value[0].TryGetNodePosition(target, …)` も `TryGetNodePosition(ProcessKey.Standard(target), …)` にする〈`using Client.Game.InGame.ProductionPlan.Model;` は既にある。コンパイルの網に掛からないので `git grep -n "TryGetNodePosition(" -- .agents/skills` で残りが無いことを確かめる〉。）

- [x] **Step 7: 受信・送信の変換を書く**

`ProductionPlanSnapshotConverter.cs` の `TryConvert` の `var nodes = ...` 以下を次にする（`snapshot = new ...` の行まで）:

```csharp
                var regenerations = new List<PlanRegenerationSetting>();
                foreach (var process in json.RegenerationProcesses) regenerations.Add(new PlanRegenerationSetting(ToRegeneration(process.MaterialKind, process.MaterialGuidStr, process.RecipeGuidStr), ToModules(process.ModuleItemGuidStrs)));
                // 通常と再生の箱の位置は1つの一覧にまとめる（画面は工程キーで引く）
                // Merge standard and regeneration box positions into one list (the screen looks them up by process key)
                var nodes = new List<PlanNodePosition>();
                foreach (var node in json.NodePositions) nodes.Add(new PlanNodePosition(ProcessKey.Standard(ToMaterial(node.MaterialKind, node.MaterialGuidStr)), new Vector2(node.X, node.Y)));
                foreach (var node in json.RegenerationNodePositions) nodes.Add(new PlanNodePosition(ToRegeneration(node.MaterialKind, node.MaterialGuidStr, node.RecipeGuidStr), new Vector2(node.X, node.Y)));
                PlanBeltChoice belt = json.Belt.Mode == PlanBeltModeJson.Fixed ? new FixedBeltChoice(Guid.Parse(json.Belt.BlockGuidStr)) : AutoBeltChoice.Instance;

                snapshot = new ProductionPlanSnapshot(json.PlanGuid, json.Name, targets, belt, processes, regenerations, nodes);
                return true;
```

`ToProcess` の `var modules = new List<Guid>(); foreach (...) modules.Add(...);` の 2 行を `var modules = ToModules(process.ModuleItemGuidStrs);` にし、`ToMaterial` の下に足す:

```csharp
        private static RegenerationProcessKey ToRegeneration(PlanMaterialKindJson kind, string materialGuid, string recipeGuid)
        {
            return ProcessKey.Regeneration(ToMaterial(kind, materialGuid), Guid.Parse(recipeGuid));
        }

        private static List<Guid> ToModules(List<string> moduleItemGuids)
        {
            var modules = new List<Guid>();
            foreach (var module in moduleItemGuids) modules.Add(Guid.Parse(module));
            return modules;
        }
```

`ProductionPlanWireWriter.ToWire` の `var nodes = ...` と `return ...` の 2 行を次にする（位置は工程キーの型で欄を分け、既定のままの再生の設定は送らない）:

```csharp
            var nodes = plan.NodePositions.Where(n => n.Process is StandardProcessKey)
                .Select(n => new ProductionPlanNodePositionJsonObject(Kind(n.Process.Material), n.Process.Material.Guid, n.Position.x, n.Position.y)).ToList();
            var regenerationNodes = new List<ProductionPlanRegenerationNodePositionJsonObject>();
            foreach (var node in plan.NodePositions)
            {
                if (node.Process is RegenerationProcessKey key) regenerationNodes.Add(new ProductionPlanRegenerationNodePositionJsonObject(Kind(key.Material), key.Material.Guid, key.RecipeGuid, node.Position.x, node.Position.y));
            }
            var regenerations = plan.RegenerationSettings.Where(r => !r.IsDefault)
                .Select(r => new ProductionPlanRegenerationProcessJsonObject(Kind(r.Key.Material), r.Key.Material.Guid, r.Key.RecipeGuid, r.ModuleItemGuids.Select(g => g.ToString()).ToList())).ToList();
            return ProductionPlanMessagePack.FromJson(new ProductionPlanJsonObject(plan.PlanGuid, plan.Name, targets, belt, processes, nodes, regenerations, regenerationNodes));
```

（`StandardProcessKey`／`RegenerationProcessKey` 以外の工程キーは無い。）

`ProductionPlanEditing.cs` を次の方針で書き換える（全体）:
- `new ProductionPlanSnapshot(` の 7 か所すべてで、`processes`（または `plan.Processes`）の次の引数に `plan.RegenerationSettings` を足す。`CreateEmpty` は `Array.Empty<PlanRegenerationSetting>()`。
- `SetNodePosition` と `RemoveUnusedPosition` を次にし、`SetProcessSetting` の下に `SetRegenerationSetting`・`SetModules` を足す:

```csharp
        public static ProductionPlanSnapshot SetRegenerationSetting(ProductionPlanSnapshot plan, PlanRegenerationSetting setting)
        {
            var settings = plan.RegenerationSettings.Where(s => !s.Key.Equals(setting.Key)).ToList();
            if (!setting.IsDefault) settings.Add(setting);
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, plan.Belt, plan.Processes, settings, plan.NodePositions);
        }

        // モジュールは持ち主の工程の型で保存先を分ける（通常は素材の設定、再生は再生の設定）
        // Modules are stored by the owning process type (standard: material settings; regeneration: its own settings)
        public static ProductionPlanSnapshot SetModules(ProductionPlanSnapshot plan, ProcessKey owner, IReadOnlyList<Guid> modules)
        {
            switch (owner)
            {
                case StandardProcessKey standard:
                    var current = plan.GetProcessSetting(standard.Material);
                    return SetProcessSetting(plan, new PlanProcessSetting(standard.Material, current.Machine, modules, current.Endpoint));
                case RegenerationProcessKey regeneration:
                    return SetRegenerationSetting(plan, new PlanRegenerationSetting(regeneration, modules));
                default:
                    throw new ArgumentException($"Unknown process key {owner}", nameof(owner));
            }
        }

        public static ProductionPlanSnapshot SetNodePosition(ProductionPlanSnapshot plan, ProcessKey process, Vector2 position)
        {
            var nodes = plan.NodePositions.Where(n => !n.Process.Equals(process)).Append(new PlanNodePosition(process, position)).ToList();
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, plan.Belt, plan.Processes, plan.RegenerationSettings, nodes);
        }

        internal static ProductionPlanSnapshot RemoveUnusedPosition(ProductionPlanSnapshot plan, Calculation.ProductionPlanResult graph)
        {
            var nodes = plan.NodePositions.ToList();
            var stale = nodes.FindIndex(node => !graph.TryGetProcess(node.Process, out _));
            if (stale < 0) return null; // silent-ok: 全位置が使用中 / 呼出元が件数超過を通知
            nodes.RemoveAt(stale);
            return new ProductionPlanSnapshot(plan.PlanGuid, plan.Name, plan.Targets, plan.Belt, plan.Processes, plan.RegenerationSettings, nodes);
        }
```

（ファイルは 120 行前後。既存のコメントは残す。）

`ProductionPlanResult.cs` の `TryGetProcess(MaterialKey, …)` の下に足す（Task 5 で `Key` 一致に置き換える）:

```csharp
        // 工程キーで引く。このタスクではまだ再生工程が無いので通常工程だけを引く
        // Look up by process key; regeneration processes do not exist yet, so only standard ones resolve
        public bool TryGetProcess(ProcessKey key, out ProcessResult process)
        {
            process = null;
            return key is StandardProcessKey standard && TryGetProcess(standard.Material, out process);
        }
```

`ProductionPlanEdits.cs` の `MoveNodeEdit` は素材のまま受け、保存は通常工程のキーにする（工程キーで受けるのは Task 6）: `ProductionPlanEditing.SetNodePosition(plan, _material, _position)` を `ProductionPlanEditing.SetNodePosition(plan, ProcessKey.Standard(_material), _position)` にする。

`PlanGraphAutoLayout.cs:61` を、このタスクの間は通常工程の位置だけを素材に当てる形にする（Task 5 で工程キーの辞書に置き換える）:

```csharp
            var positions = saved.Where(node => node.Process is StandardProcessKey && component.ContainsKey(node.Process.Material)).ToDictionary(node => node.Process.Material, node => node.Position);
```

テストの追従（`new ProductionPlanSnapshot(` は `processes` の次に `Array.Empty<PlanRegenerationSetting>()`、既存の snapshot から作るものは `first.RegenerationSettings`／`plan.RegenerationSettings`。`new PlanNodePosition(素材, …)` は `new PlanNodePosition(ProcessKey.Standard(素材), …)`。`node.Material` は `node.Process.Material`）を Files の「追従のみ」の各ファイルに当てる。

`ProductionPlanEditingTest.cs:45` は `var material = ProcessKey.Standard(MaterialKey.Item(ItemA));` にする（47〜49 行目はそのまま工程キーで通る）。`PlanGraphTabViewTest.cs:134` と `ProductionPlanSnapshotConverterTest.cs:48` の `TryGetNodePosition(素材, …)` は `TryGetNodePosition(ProcessKey.Standard(素材), …)` にする。

Run: `git grep -n -e "new ProductionPlanSnapshot(" -e "new PlanNodePosition(" -e "SetNodePosition(" -e "TryGetNodePosition(" -- 'moorestech_client/Assets/Scripts/*.cs' '.agents/skills/*.cs'`
Expected: `new ProductionPlanSnapshot(` は全行が 7 引数、`new PlanNodePosition(`・`SetNodePosition(`・`TryGetNodePosition(` は全行が工程キー（`ProcessKey.Standard(…)`・`ProcessKey.Regeneration(…)`・工程キーの変数）を渡している（`Client.Ui.State/ProductionPlanner/Calculation` 以下の新規ファイルはまだ無い）。

- [x] **Step 8: クライアントの往復テストを書く**

`Client.Tests/ProductionPlan/ProductionPlanRegenerationWireTest.cs`:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using NUnit.Framework;
using UnityEngine;

namespace Client.Tests.ProductionPlan
{
    /// <summary>
    /// 再生の設定と箱の位置が、送る形と受ける形を往復しても工程キーごとに戻ることを確かめる
    /// Verifies regeneration settings and box positions survive the wire round trip per process key
    /// </summary>
    public class ProductionPlanRegenerationWireTest
    {
        private static readonly MaterialKey Zeolite = MaterialKey.Item(Guid.Parse("30000000-0000-4000-8000-000000000001"));
        private static readonly Guid Recipe = Guid.Parse("30000000-0000-4000-8000-0000000000a1");
        private static readonly Guid Module = Guid.Parse("30000000-0000-4000-8000-0000000000c1");

        [Test]
        public void 再生の設定と位置が往復し通常の位置と取り違えない()
        {
            var regeneration = ProcessKey.Regeneration(Zeolite, Recipe);
            var plan = new ProductionPlanSnapshot(Guid.Parse("30000000-0000-4000-8000-0000000000d1"), "再生", new[] { new PlanTarget(Zeolite.Guid, 10) }, AutoBeltChoice.Instance,
                Array.Empty<PlanProcessSetting>(),
                new[] { new PlanRegenerationSetting(regeneration, new[] { Module, Guid.Empty }), PlanRegenerationSetting.Default(ProcessKey.Regeneration(Zeolite, Guid.NewGuid())) },
                new[] { new PlanNodePosition(ProcessKey.Standard(Zeolite), new Vector2(1f, 2f)), new PlanNodePosition(regeneration, new Vector2(-3f, 4f)) });

            var wire = ProductionPlanWireWriter.ToWire(plan);
            Assert.AreEqual(1, wire.RegenerationProcesses.Count, "既定のままの再生の設定は送らない");
            var back = ProductionPlanSnapshotConverter.FromWire(new[] { wire }).Single();

            CollectionAssert.AreEqual(new[] { Module, Guid.Empty }, back.ModulesOf(regeneration).ToArray());
            CollectionAssert.IsEmpty(back.ModulesOf(ProcessKey.Standard(Zeolite)));
            Assert.IsTrue(back.TryGetNodePosition(regeneration, out var regenerationPosition));
            Assert.AreEqual(new Vector2(-3f, 4f), regenerationPosition);
            Assert.IsTrue(back.TryGetNodePosition(ProcessKey.Standard(Zeolite), out var standardPosition));
            Assert.AreEqual(new Vector2(1f, 2f), standardPosition);
        }

        [Test]
        public void 工程キーは役割と再生レシピで区別する()
        {
            Assert.AreEqual(ProcessKey.Standard(Zeolite), ProcessKey.Standard(Zeolite));
            Assert.AreNotEqual(ProcessKey.Standard(Zeolite), ProcessKey.Regeneration(Zeolite, Recipe));
            Assert.AreNotEqual(ProcessKey.Regeneration(Zeolite, Recipe), ProcessKey.Regeneration(Zeolite, Guid.NewGuid()));
            Assert.AreEqual(Zeolite.ToNodeKey(), ProcessKey.Standard(Zeolite).ToNodeKey(), "通常工程の箱のキーは素材のキーのまま");
            StringAssert.EndsWith($"/regeneration:{Recipe:N}", ProcessKey.Regeneration(Zeolite, Recipe).ToNodeKey());
        }
    }
}
```

- [x] **Step 9: コンパイルし、テストを通す**

Run: `uloop launch ./moorestech_client --restart`（サーバーに新しい `.cs` を足したため。スキルの注意）→ `uloop compile --project-path ./moorestech_client`
Expected: ErrorCount 0

Run: `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "SaveMigration|SaveLoadPreparer|ProductionPlan|PlanGraph|ProductionPlanner|MigrationLoad"`
Expected: PASS（`SaveMigrationChainTest`・`SaveLoadPreparerTestFixture` を使う全件・`ProductionPlanSaveLoadTest`・`ProductionPlanProtocolTest`・`ProductionPlanDatastoreTest`・新規 4 件・クライアントの生産計画の既存テスト）。`WorldSaveAllInfo.CurrentVersion` を比べる既存の移行ロード（`BlueprintMigrationLoadTest`・`Tier9GoldenSaveMigrationTest` など）も `SaveMigration|MigrationLoad` に入るので同時に確かめる。

- [x] **Step 10: コミットする**

```bash
git add moorestech_server/Assets/Scripts/Game.ProductionPlan moorestech_server/Assets/Scripts/Server.Event/EventReceive/ProductionPlan moorestech_server/Assets/Scripts/Game.SaveLoad moorestech_server/Assets/Scripts/Server.Boot/Composition/SaveAndEventServiceRegistration.cs moorestech_server/Assets/Scripts/Tests moorestech_client/Assets/Scripts/Client.Game/InGame/ProductionPlan moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner moorestech_client/Assets/Scripts/Client.Tests .agents/skills/unity-playmode-recorded-playtest/scenarios/uitk/production-planner/uitk-production-planner.cs
git commit -m "生産計画のセーブ形式を版14にし、再生工程のモジュールと箱の位置の欄を足す

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

（Unity が作った新規ファイル・フォルダ〈`V13ToV14`〉の `.meta` も同じコミットに入れる。`git status --short` で未追跡が残っていないことを確かめる。）

### Task 5: 計算に再生工程を足す（割当ループ・再生のモジュール）

**Files:**
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ProcessTable.cs`（再生のモジュール倍率と「自動か」を足す）
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/Regeneration/RegenerationFlows.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/Regeneration/RegenerationRun.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/Regeneration/RegenerationRuns.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/Regeneration/RegenerationAssignment.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/Regeneration/RegenerationBalance.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/Rules/RecyclingRecipeFilter.cs`（全体）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/DemandSolver.cs:15,55-60,82-95`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/DemandSolution.cs`（全体）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/Rules/CyclicRecipeBalance.cs:15-21`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/Rules/DemandEquipment.cs:30-60`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ProductionPlanCalculator.cs`（全体）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ProcessResult.cs:33-75`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/PlanEdge.cs:5-9,46-71`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Calculation/ProductionPlanResult.cs`（Task 4 で足した `TryGetProcess` の 2 つ）
- Modify（呼び出しの追従のみ）: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/ProductionPlanCalculatorTest.cs`、`.../Calculation/DemandSolverTest.cs`、`.../Calculation/ProductionBalanceRegressionTest.cs`、`.../Calculation/ExactMaterialFlowTest.cs`、`moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/ProductionPlannerTablesTest.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/Regeneration/RegenerationCatalogFixture.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/Regeneration/RegenerationCalculatorTest.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/Regeneration/RegenerationGuardTest.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/Regeneration/RegenerationModuleTest.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/V8/ProductionPlanV8RegenerationTest.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionByproductFlow.cs`（全体）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Graph/PlanGraphBuilder.cs`（全体）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Graph/PlanGraphViewModel.cs:8-26`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Graph/PlanGraphAutoLayout.cs`（全体）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Tables/PlanTreeBuilder.cs:18-128`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Tables/PlanTreeRow.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Tables/MergedListRow.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Tables/MergedListRowsBuilder.cs:19`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/Process/ProductionPlanMachineEdit.cs`（`EquipmentOwner` の 7 か所と再生の除外）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlanEdits.cs:125-150`（`CycleModuleEdit` を `ModuleOwner` で読み書きする）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Side/ProcessSettingsBuilder.cs:39-75`（`EquipmentOwner` の 3 か所）
- Modify（`EquipmentOwner` の改名の追従のみ）: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Calculation/ProductionBalanceRegressionTest.cs:102`、`moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlanMachineEditTest.cs:26`、`moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/ProductionPlannerTablesTest.cs:128`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Graph/PlanGraphTabView.cs:137-147`（型の追従だけ）
- Create: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/RegenerationViewModelTest.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionPlannerViewModelFactory.cs:39-66`（`HasSameInputs` に再生の設定を足す。足さないと再生のモジュールを替えても前の計算が使い回される）

**Interfaces:**
- Consumes: Task 4 の `ProcessKey`・`StandardProcessKey`・`RegenerationProcessKey`・`PlanRegenerationSetting`・`ProductionPlanSnapshot.GetRegenerationSetting/ModulesOf`・`ProductionPlanEditing.SetModules`、既存 `ProcessResolver.ListCandidates(ProductionCatalog, MaterialKey)`（候補順＝自動選定の順）、`RecipeProcess.IsAutoCycleFallback`、`ProductionRecipe.BaseRecipeGuid/OutputPerCraft/InputPerCraft/CycleTicks`、`ProcessModifiers.From/YieldOf/TimeMultiplier`、`MaterialRunRatio`
- Produces（Task 6 が使う）:
  - `ProcessResult.Key`（`ProcessKey`）、`ProcessResult.IsRegeneration`（`Key is RegenerationProcessKey`）、`ProcessResult.ModuleOwner`（`ProcessKey`。旧 `EquipmentOwner`〈`MaterialKey`〉は消す）
  - `PlanEdge.FromProcess` / `PlanEdge.ToProcess`（`ProcessKey`。旧 `From`/`To` は消す）、`PlanEdgeKind.Regeneration`（再生工程→素材の通常工程）
  - `ProductionPlanResult.TryGetProcess(MaterialKey, out ProcessResult)` は通常工程だけを返し、`TryGetProcess(ProcessKey, out ProcessResult)` は `Key` が一致する工程（再生も）を返す
  - `internal static DemandSolution DemandSolver.Solve(IReadOnlyList<PlanTarget>, ProcessTable, RegenerationFlows)`（再生なしは `RegenerationFlows.None`）
  - `ProductionByproductFlow.SuppliesTo(ProcessKey)`・`ReceivedPerMinute(ProcessResult)`・`RegeneratedPerMinute(ProcessResult)`・`AvailablePerMinute(ProcessResult)`（毎分の表示の足し算はここだけ。`EdgesTo(MaterialKey)` は消す）
  - `PlanGraphNodeViewModel.ProcessKey`（`ProcessKey`）・`.IsRegeneration`・`.RegeneratedPerMinute`・`.AvailablePerMinute`、`.Key` は `Result.Key.ToNodeKey()`
  - `PlanGraphBuilder.Positions(PlanContext)` は `IReadOnlyDictionary<ProcessKey, Vector2>`
  - `PlanTreeRow.IsRegeneration`、`MergedListRow.RegeneratedPerMinute`・`.AvailablePerMinute`
  - テスト用の `RegenerationCatalogFixture.ZeoliteLineWithCharcoal()`・`ZeoliteLineWith(IReadOnlyList<ProductionModule>)`・`PlanWith(targets, regenerations)`（Task 6 の L1 も使う）

- [x] **Step 1: 再生のテスト用カタログを書く**

`RegenerationCatalogFixture.cs`（機械は既存 `ProductionCatalogFixture` の `Miner`・`Crusher`・`Furnace`・`NewFurnace` を使う。sortPriority は Crusher・Furnace が 0、NewFurnace が 5。モジュールの枠は Furnace と NewFurnace が 2、Crusher は 0 なので、ゼオライトの再生はモジュールを試せる Furnace に置く）:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration
{
    /// <summary>
    /// 使用済み品の再生を確かめる手組みのカタログ（v8 のゼオライト・金属シリコンの形）
    /// Hand-built catalogs for spent-item regeneration (shaped like v8 zeolite and metal silicon)
    /// </summary>
    public static class RegenerationCatalogFixture
    {
        public static readonly MaterialKey AirTank = Item("00000000-0000-0000-0000-00000000a101");
        public static readonly MaterialKey OxygenTank = Item("00000000-0000-0000-0000-00000000a102");
        public static readonly MaterialKey Zeolite = Item("00000000-0000-0000-0000-00000000a103");
        public static readonly MaterialKey SpentZeolite = Item("00000000-0000-0000-0000-00000000a104");
        public static readonly MaterialKey Stone = Item("00000000-0000-0000-0000-00000000a105");
        public static readonly MaterialKey Coal = Item("00000000-0000-0000-0000-00000000a106");
        public static readonly MaterialKey Sand = Item("00000000-0000-0000-0000-00000000a107");
        public static readonly MaterialKey PolySilicon = Item("00000000-0000-0000-0000-00000000a108");
        public static readonly MaterialKey BlankWafer = Item("00000000-0000-0000-0000-00000000a109");
        public static readonly MaterialKey ExposedChip = Item("00000000-0000-0000-0000-00000000a10a");
        public static readonly MaterialKey RejectedWafer = Item("00000000-0000-0000-0000-00000000a10b");
        public static readonly MaterialKey CutDie = Item("00000000-0000-0000-0000-00000000a10c");
        public static readonly MaterialKey RejectedDie = Item("00000000-0000-0000-0000-00000000a10d");
        public static readonly MaterialKey Charcoal = Item("00000000-0000-0000-0000-00000000a10e");

        public static readonly Guid OxygenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b101");
        public static readonly Guid ZeoliteNewRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b102");
        public static readonly Guid ZeoliteRegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b103");
        public static readonly Guid SiliconNewRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b104");
        public static readonly Guid WaferRegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b108");
        public static readonly Guid DieRegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b109");
        public static readonly Guid ZeoliteCharcoalRegenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b10a");

        // 酸素1回でゼオライト2個が使用済みになる。再生は15秒で5個戻し（石炭1個）、新規は5秒で1個
        // One oxygen craft spends 2 zeolite; regen returns 5 in 15 s (1 coal), new makes 1 in 5 s
        public static ProductionCatalog ZeoliteLine()
        {
            return BuildCatalog(ZeoliteRecipes(), ZeoliteSources());
        }

        // 木炭版の再生（使用済み1＋木炭5→ゼオライト1、5秒）も足す。v8 と同じく候補の先頭は石炭版（毎分出力が多い）
        // Adds the charcoal regen (1 spent + 5 charcoal -> 1 zeolite, 5 s); as in v8 the coal regen leads (more output per minute)
        public static ProductionCatalog ZeoliteLineWithCharcoal()
        {
            var recipes = ZeoliteRecipes();
            recipes.Add(BuildRecipe(ZeoliteCharcoalRegenRecipe, Furnace, 5, new[] { Amount(SpentZeolite, 1), Amount(Charcoal, 5) }, new[] { Amount(Zeolite, 1) }));
            var sources = new List<ProductionSource>(ZeoliteSources()) { new(Miner, Charcoal, 60) };
            return BuildCatalog(recipes, sources);
        }

        // モジュールを選べるゼオライトの系列（再生の炉の枠は 2）
        // The zeolite line with selectable modules (the regen furnace has 2 slots)
        public static ProductionCatalog ZeoliteLineWith(IReadOnlyList<ProductionModule> modules)
        {
            return new ProductionCatalog(ZeoliteRecipes(), ZeoliteSources(), ZeoliteLine().Belts, modules, 1, new HashSet<Guid>());
        }

        // 再生の設定だけを持つ計画
        // A plan carrying regeneration settings only
        public static ProductionPlanSnapshot PlanWith(IReadOnlyList<PlanTarget> targets, IReadOnlyList<PlanRegenerationSetting> regenerations)
        {
            return new ProductionPlanSnapshot(Guid.Parse("00000000-0000-0000-0000-00000000d002"), "regen", targets, AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), regenerations, Array.Empty<PlanNodePosition>());
        }

        // 同じ系列で石炭の採掘元だけが無い（燃料が未解放の形）
        // The same line without a coal source (fuel still locked)
        public static ProductionCatalog ZeoliteLineWithoutCoalSource()
        {
            return BuildCatalog(ZeoliteRecipes(), new[] { new ProductionSource(Miner, AirTank, 60), new ProductionSource(Miner, Stone, 60) });
        }

        // 露光1回で失敗ウェハ1枚、切断1回で失敗ダイ300個。再生はウェハ1枚→シリコン8、ダイ60個→シリコン1。新規は砂2→シリコン1
        // One exposure yields 1 failed wafer, one cut 300 failed dies; regen: wafer 1 -> silicon 8, dies 60 -> silicon 1; new: sand 2 -> silicon 1
        public static ProductionCatalog SiliconLine()
        {
            var recipes = new List<ProductionRecipe>
            {
                BuildRecipe(SiliconNewRecipe, Furnace, 8, new[] { Amount(Sand, 2) }, new[] { Amount(PolySilicon, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b105"), Furnace, 8, new[] { Amount(PolySilicon, 10) }, new[] { Amount(BlankWafer, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b106"), NewFurnace, 10, new[] { Amount(BlankWafer, 1) }, new[] { Amount(ExposedChip, 1), Amount(RejectedWafer, 1) }),
                BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b107"), NewFurnace, 10, new[] { Amount(ExposedChip, 1) }, new[] { Amount(CutDie, 300), Amount(RejectedDie, 300) }),
                BuildRecipe(WaferRegenRecipe, Crusher, 4, new[] { Amount(RejectedWafer, 1) }, new[] { Amount(PolySilicon, 8) }),
                BuildRecipe(DieRegenRecipe, Crusher, 4, new[] { Amount(RejectedDie, 60) }, new[] { Amount(PolySilicon, 1) }),
            };
            return BuildCatalog(recipes, new[] { new ProductionSource(Miner, Sand, 60) });
        }

        private static List<ProductionRecipe> ZeoliteRecipes()
        {
            return new List<ProductionRecipe>
            {
                BuildRecipe(OxygenRecipe, NewFurnace, 10, new[] { Amount(AirTank, 1), Amount(Zeolite, 2) }, new[] { Amount(OxygenTank, 1), Amount(SpentZeolite, 2) }),
                BuildRecipe(ZeoliteNewRecipe, Furnace, 5, new[] { Amount(Stone, 1), Amount(Coal, 1) }, new[] { Amount(Zeolite, 1) }),
                BuildRecipe(ZeoliteRegenRecipe, Furnace, 15, new[] { Amount(SpentZeolite, 5), Amount(Coal, 1) }, new[] { Amount(Zeolite, 5) }),
            };
        }

        private static ProductionSource[] ZeoliteSources()
        {
            return new[] { new ProductionSource(Miner, AirTank, 60), new ProductionSource(Miner, Stone, 60), new ProductionSource(Miner, Coal, 60) };
        }

        private static MaterialKey Item(string guid) => MaterialKey.Item(Guid.Parse(guid));
    }
}
```

候補順の確認（`ListCandidates` は sortPriority 降順→1 台の毎分出力降順→GUID）: ゼオライトは 石炭版の再生（Furnace・5 個/301 ティック≒19.9/分）→新規（Furnace・1 個/101 ティック≒11.9/分、GUID `…b102`）→木炭版の再生（同じ 11.9/分、GUID `…b10a`）。再生は循環するので自動の通常工程は新規。シリコンは ウェハ再生（8/81≒118.5/分）→ダイ再生（1/81≒14.8/分）→新規（1/161≒7.5/分）。通常工程は新規。

- [x] **Step 2: 計算のテストを書く**

`RegenerationCalculatorTest.cs`:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration.RegenerationCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration
{
    /// <summary>
    /// 計画内で出る使用済み品が再生工程に回り、不足分だけ通常の作り方で補うことを確かめる（ADR 0108 追補 2026-12-03）
    /// Verifies spent items made in the plan feed regeneration and only the shortfall uses the normal route (ADR 0108 addendum 2026-12-03)
    /// </summary>
    public class RegenerationCalculatorTest
    {
        [Test]
        public void 使用済みゼオライトは全量再生に回り新規は0になる()
        {
            var result = ProductionPlanCalculator.Calculate(ZeoliteLine(), Plan(new[] { Target(OxygenTank, 6) }, Array.Empty<PlanProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            var regen = Single(result, Zeolite);
            Assert.AreEqual(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), regen.Key);
            Assert.AreEqual(12d, regen.ProducedPerMinute, 1e-9, "酸素 6 回 × 使用済み 2 個 = 12 個を 15 秒 5 個の再生で 2.4 回");
            Assert.AreEqual(2.4d * 301d / 1200d, regen.MachineCount, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var standard));
            Assert.AreEqual(ZeoliteNewRecipe, ((RecipeProcess)standard.Process).Recipe.RecipeGuid, "新規の自動選定は従来どおり循環しない方");
            Assert.AreEqual(0d, standard.ProducedPerMinute, 1e-9);
            Assert.AreEqual(0d, standard.SurplusPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.AreEqual(0d, spent.SurplusPerMinute, 1e-9, "使用済みは使い切る");
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(2.4d, coal.ProducedPerMinute, 1e-9, "再生 1 回に石炭 1 個");

            // 再生工程は素材の通常工程の直後に並び、矢印は 入力→再生→素材
            // The regeneration process follows the standard one; arrows run inputs -> regeneration -> material
            var index = result.Processes.ToList().IndexOf(standard);
            Assert.AreSame(regen, result.Processes[index + 1]);
            var into = result.Edges.Single(e => e.Kind == PlanEdgeKind.Regeneration);
            Assert.AreEqual(regen.Key, into.FromProcess);
            Assert.AreEqual(ProcessKey.Standard(Zeolite), into.ToProcess);
            Assert.AreEqual(12d, into.PerMinute, 1e-9);
            Assert.AreEqual(12d, result.Edges.Single(e => e.ToProcess.Equals(regen.Key) && e.FromProcess.Equals(ProcessKey.Standard(SpentZeolite))).PerMinute, 1e-9);
        }

        [Test]
        public void 再生で足りない分だけ新規で作る()
        {
            var result = ProductionPlanCalculator.Calculate(ZeoliteLine(), Plan(new[] { Target(OxygenTank, 6), Target(Zeolite, 3) }, Array.Empty<PlanProcessSetting>()));

            Assert.AreEqual(12d, Single(result, Zeolite).ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var standard));
            Assert.AreEqual(3d, standard.ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(5.4d, coal.ProducedPerMinute, 1e-9, "新規 3 個＋再生 2.4 回");
        }

        [Test]
        public void 再生レシピが複数あれば候補順に割り当て需要を超えない()
        {
            var result = ProductionPlanCalculator.Calculate(SiliconLine(), Plan(new[] { Target(CutDie, 300) }, Array.Empty<PlanProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            var regens = result.Processes.Where(p => p.IsRegeneration).ToList();
            CollectionAssert.AreEqual(new[] { ProcessKey.Regeneration(PolySilicon, WaferRegenRecipe), ProcessKey.Regeneration(PolySilicon, DieRegenRecipe) }, regens.Select(p => p.Key).ToArray(), "ウェハの再生（候補の先頭）から割り当てる");
            Assert.AreEqual(8d, regens[0].ProducedPerMinute, 1e-9, "失敗ウェハ 1 枚 → 8 個");
            Assert.AreEqual(2d, regens[1].ProducedPerMinute, 1e-9, "シリコンの需要 10 の残り 2 だけ");
            Assert.IsTrue(result.TryGetProcess(PolySilicon, out var standard));
            Assert.AreEqual(0d, standard.ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(RejectedDie, out var dies));
            Assert.AreEqual(180d, dies.SurplusPerMinute, 1e-9, "300 個のうち再生 2 回 × 60 個だけ使い、残りは余剰");
            Assert.IsTrue(result.TryGetProcess(RejectedWafer, out var wafers));
            Assert.AreEqual(0d, wafers.SurplusPerMinute, 1e-9);
        }

        [Test]
        public void シリコンも目標にすると再生と新規が両方動く()
        {
            var result = ProductionPlanCalculator.Calculate(SiliconLine(), Plan(new[] { Target(CutDie, 300), Target(PolySilicon, 30) }, Array.Empty<PlanProcessSetting>()));

            var regens = result.Processes.Where(p => p.IsRegeneration).ToList();
            Assert.AreEqual(8d, regens[0].ProducedPerMinute, 1e-9);
            Assert.AreEqual(5d, regens[1].ProducedPerMinute, 1e-9, "失敗ダイ 300 個 ÷ 60 = 5 回");
            Assert.IsTrue(result.TryGetProcess(PolySilicon, out var standard));
            Assert.AreEqual(27d, standard.ProducedPerMinute, 1e-9, "需要 40 − 再生 13");
            Assert.IsTrue(result.TryGetProcess(Sand, out var sand));
            Assert.AreEqual(54d, sand.ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(RejectedDie, out var dies));
            Assert.AreEqual(0d, dies.SurplusPerMinute, 1e-9);
        }

        [Test]
        public void 使用済み品1つに再生レシピが2つあっても再生工程は1つ()
        {
            // ADR 追補: 1 つの使用済み品に再生レシピが複数（石炭版／木炭版）なら、自動選定の規則で 1 つ
            // ADR addendum: when one spent item has several recycling recipes (coal / charcoal), the auto-selection rule picks one
            var result = ProductionPlanCalculator.Calculate(ZeoliteLineWithCharcoal(), Plan(new[] { Target(OxygenTank, 6) }, Array.Empty<PlanProcessSetting>()));

            var regen = Single(result, Zeolite);
            Assert.AreEqual(ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe), regen.Key, "候補の先頭の石炭版");
            Assert.AreEqual(12d, regen.ProducedPerMinute, 1e-9);
            Assert.IsFalse(result.Processes.Any(p => p.Key.Equals(ProcessKey.Regeneration(Zeolite, ZeoliteCharcoalRegenRecipe))), "木炭版は並ばない");
        }

        private static ProcessResult Single(ProductionPlanResult result, MaterialKey material) => result.Processes.Single(p => p.IsRegeneration && p.Key.Material.Equals(material));
    }
}
```

`RegenerationGuardTest.cs`（二重計上しない場合と、再生が無い計画が変わらないこと）:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using NUnit.Framework;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration.RegenerationCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration
{
    /// <summary>
    /// 手動の作り方・供給・循環レシピの代用では再生工程を足さず、使用済み品の無い計画は変わらないことを確かめる
    /// Verifies no regeneration is added for a manual route, supply or a looping fallback, and plans without spent items are unchanged
    /// </summary>
    public class RegenerationGuardTest
    {
        [Test]
        public void 素材を計算しないにすると再生せず使用済みは余剰になる()
        {
            var supply = new PlanProcessSetting(Zeolite, AutoMachineChoice.Instance, Array.Empty<Guid>(), ProcessEndpoint.Supply);
            var result = ProductionPlanCalculator.Calculate(ZeoliteLine(), Plan(new[] { Target(OxygenTank, 6) }, new[] { supply }));

            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration));
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.AreEqual(12d, spent.SurplusPerMinute, 1e-9);
        }

        [Test]
        public void 作り方を手で選んだ素材は再生せず選んだ作り方で全量を作る()
        {
            // 裁定 2026-12-04「手動なら再生しない」。使用済みゼオライトは余剰に出る
            // Ruling 2026-12-04 "no regeneration when manual"; spent zeolite shows as surplus
            var manual = new PlanProcessSetting(Zeolite, new ManualRecipeChoice(ZeoliteNewRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var result = ProductionPlanCalculator.Calculate(ZeoliteLine(), Plan(new[] { Target(OxygenTank, 6) }, new[] { manual }));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration));
            Assert.IsTrue(result.TryGetProcess(Zeolite, out var zeolite));
            Assert.AreEqual(12d, zeolite.ProducedPerMinute, 1e-9, "選んだ新規レシピで全量");
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.AreEqual(12d, spent.SurplusPerMinute, 1e-9);
        }

        [Test]
        public void 手動で再生レシピを選んだ素材にも再生工程を重ねない()
        {
            // 手動の素材は再生しない規則が先に効く（収束するかは形次第なので問わない）
            // The no-regeneration-when-manual rule applies first (convergence depends on the shape, so not asserted)
            var manual = new PlanProcessSetting(Ingot, new ManualRecipeChoice(RegenRecipe), Array.Empty<Guid>(), ProcessEndpoint.Produce);
            var result = ProductionPlanCalculator.Calculate(RegenCycle(), Plan(new[] { Target(Graphene, 30) }, new[] { manual }));

            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration));
        }

        [Test]
        public void 燃料に作り方が無くても使用済み品は再生に回る()
        {
            // 石炭の採掘元を抜く。石炭は得られないが素材へ戻らないので使用済み品に数えず、未解放の箱で止まる
            // Drop the coal source; coal is unobtainable but does not lead back to zeolite, so it is not a spent item and stops at a locked box
            var result = ProductionPlanCalculator.Calculate(ZeoliteLineWithoutCoalSource(), Plan(new[] { Target(OxygenTank, 6) }, Array.Empty<PlanProcessSetting>()));

            var regen = result.Processes.Single(p => p.IsRegeneration);
            Assert.AreEqual(12d, regen.ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(2.4d, coal.DemandPerMinute, 1e-9, "石炭の需要は普通の需要として出る");
        }

        [Test]
        public void 循環レシピで代用している素材には再生を足さない()
        {
            var result = ProductionPlanCalculator.Calculate(TankCycle(), Plan(new[] { Target(Oxygen, 10) }, Array.Empty<PlanProcessSetting>()));

            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration && p.Process is RecipeProcess { IsAutoCycleFallback: true }));
            foreach (var process in result.Processes.Where(p => p.IsRegeneration))
            {
                Assert.IsTrue(result.TryGetProcess(process.Key.Material, out var standard));
                Assert.IsFalse(standard.IsAutoCycleFallback, $"{process.Key} は循環レシピで代用している素材に足された");
            }
        }

        [Test]
        public void グラフェンの使用済みインゴットは全量再生に回る()
        {
            // 既存の RegenCycle（v8 の銅板と同じ形）。インゴットは新規 0、再生 30
            // Existing RegenCycle (same shape as v8 copper plate): ingot new 0, regen 30
            var result = ProductionPlanCalculator.Calculate(RegenCycle(), Plan(new[] { Target(Graphene, 30) }, Array.Empty<PlanProcessSetting>()));

            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            var regen = result.Processes.Single(p => p.IsRegeneration);
            Assert.AreEqual(ProcessKey.Regeneration(Ingot, RegenRecipe), regen.Key);
            Assert.AreEqual(30d, regen.ProducedPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(0d, ingot.ProducedPerMinute, 1e-9);
            Assert.IsFalse(result.Processes.Any(p => p.Key.Material.Equals(Ore) && 0d < p.ProducedPerMinute), "新規の精錬が動かないので鉱石は掘らない（箱自体が無くてよい）");
        }

        [Test]
        public void 使用済み品の出ない計画は再生工程を持たない()
        {
            var result = ProductionPlanCalculator.Calculate(RegenCycle(), Plan(new[] { Target(Ingot, 10) }, Array.Empty<PlanProcessSetting>()));

            Assert.IsFalse(result.Processes.Any(p => p.IsRegeneration));
            Assert.IsTrue(result.TryGetProcess(Ingot, out var ingot));
            Assert.AreEqual(10d, ingot.ProducedPerMinute, 1e-9);
        }
    }
}
```

`TankCycle` の目標（`Oxygen` 毎分 10）は既存の `DemandSolverTest.往復する循環は収束する` と同じ。満タンの通常工程は全候補が循環するので `ProcessResolver` の警告（Warning）が出るが、警告ではテストは落ちないので `LogAssert` は足さない（既存の `DemandSolverTest` と同じ扱い）。

`RegenerationModuleTest.cs`（テスト用モジュールは `ProductionPlanModuleTest` と同じ: 速度は処理時間 1/1.5、生産性は追加出力の確率 1・処理時間 1.5 倍。積みは 1）:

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
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration.RegenerationCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration
{
    /// <summary>
    /// 再生工程のモジュールが台数と戻す量に効き、通常工程のモジュールとは別に持つことを確かめる（裁定 2026-12-04）
    /// Verifies regeneration modules change machine count and returned amount, kept apart from the standard process's modules (ruling 2026-12-04)
    /// </summary>
    public class RegenerationModuleTest
    {
        private static readonly RegenerationProcessKey RegenKey = ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe);
        private ProductionModule _speed;
        private ProductionModule _productivity;

        [SetUp]
        public void SetUp()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _speed = ModuleNamed("TestSpeedModule");
            _productivity = ModuleNamed("TestProductivityModule");

            #region Internal

            ProductionModule ModuleNamed(string name)
            {
                var master = MasterHolder.ItemMaster.Items.Modules.Single(m => m.Name == name);
                return new ProductionModule(MasterHolder.ItemMaster.GetItemId(master.ItemGuid), master, 1);
            }

            #endregion
        }

        [Test]
        public void 再生の速度モジュールは台数だけを減らす()
        {
            var result = ProductionPlanCalculator.Calculate(ZeoliteLineWith(new[] { _speed }), PlanWith(new[] { Target(OxygenTank, 6) }, new[] { new PlanRegenerationSetting(RegenKey, new[] { _speed.ItemGuid }) }));

            // 15 秒 × 1/1.5 = 200 ティック＋開始の 1。回数は 2.4 のまま
            // 15 s × 1/1.5 = 200 ticks plus the start tick; still 2.4 crafts
            Assert.IsTrue(result.TryGetProcess(RegenKey, out var regen));
            Assert.AreEqual(12d, regen.ProducedPerMinute, 1e-9);
            Assert.AreEqual(2.4d * 201d / 1200d, regen.MachineCount, 1e-9);
            Assert.AreEqual(RegenKey, regen.ModuleOwner, "再生のモジュールは再生工程が持つ");
        }

        [Test]
        public void 再生の生産性モジュールは1回の戻し量を増やし回数と使用済み品の消費を減らす()
        {
            var result = ProductionPlanCalculator.Calculate(ZeoliteLineWith(new[] { _productivity }), PlanWith(new[] { Target(OxygenTank, 6) }, new[] { new PlanRegenerationSetting(RegenKey, new[] { _productivity.ItemGuid }) }));

            // 1 回で 10 個戻るので需要 12 に 1.2 回。使用済みは 6 個だけ使い、残り 6 個は余剰。石炭は 1.2
            // 10 per craft, so 1.2 crafts cover 12; only 6 spent are used and 6 are surplus; coal is 1.2
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);
            Assert.IsTrue(result.TryGetProcess(RegenKey, out var regen));
            Assert.AreEqual(12d, regen.ProducedPerMinute, 1e-9);
            Assert.AreEqual(1.2d * 451d / 1200d, regen.MachineCount, 1e-9, "処理時間 1.5 倍: 300 × 1.5＋1 ティック");
            Assert.IsTrue(result.TryGetProcess(SpentZeolite, out var spent));
            Assert.AreEqual(6d, spent.SurplusPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(Coal, out var coal));
            Assert.AreEqual(1.2d, coal.ProducedPerMinute, 1e-9);
        }

        [Test]
        public void 再生のモジュールだけを替えても画面の工場は計算し直す()
        {
            // 工場は入力が同じなら前の結果を使い回すので、再生の設定も入力として比べることを確かめる
            // The factory reuses the previous result for equal inputs, so check regeneration settings count as inputs
            var catalog = ZeoliteLineWith(new[] { _speed });
            // 名前の衝突を避けて完全修飾で書く（前例: ProductionPlanModuleTest の PlanContext）
            // Fully qualified to avoid name clashes (precedent: PlanContext in ProductionPlanModuleTest)
            var factory = new Client.Ui.State.ProductionPlanner.ViewModel.ProductionPlannerViewModelFactory();
            var session = new Client.Ui.State.ProductionPlanner.ProductionPlannerSession();
            var before = PlanWith(new[] { Target(OxygenTank, 6) }, Array.Empty<PlanRegenerationSetting>());
            var after = Client.Ui.State.ProductionPlanner.Commands.ProductionPlanEditing.SetModules(before, RegenKey, new[] { _speed.ItemGuid });

            var first = (Client.Ui.State.ProductionPlanner.ViewModel.PlanContext)factory.Build(new[] { before }, catalog, session).Plan;
            var second = (Client.Ui.State.ProductionPlanner.ViewModel.PlanContext)factory.Build(new[] { after }, catalog, session).Plan;

            Assert.IsTrue(first.Result.TryGetProcess(RegenKey, out var plain));
            Assert.IsTrue(second.Result.TryGetProcess(RegenKey, out var fitted));
            Assert.AreEqual(2.4d * 301d / 1200d, plain.MachineCount, 1e-9);
            Assert.AreEqual(2.4d * 201d / 1200d, fitted.MachineCount, 1e-9, "再生のモジュールの変更で計算し直す");
        }

        [Test]
        public void 通常工程のモジュールは再生工程に効かない()
        {
            var standard = new PlanProcessSetting(Zeolite, AutoMachineChoice.Instance, new[] { _speed.ItemGuid }, ProcessEndpoint.Produce);
            var result = ProductionPlanCalculator.Calculate(ZeoliteLineWith(new[] { _speed }), Plan(new[] { Target(OxygenTank, 6) }, new[] { standard }));

            Assert.IsTrue(result.TryGetProcess(RegenKey, out var regen));
            Assert.AreEqual(2.4d * 301d / 1200d, regen.MachineCount, 1e-9);
        }
    }
}
```

（期待値が合わないときは、期待値を書き換えずに `ProductionPlanModuleTest` のコメントにあるテスト用モジュールの倍率と `ProductionRecipe.CycleTicks` の丸めを確かめる。）

- [x] **Step 3: テストが落ちることを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `IsRegeneration`・`FromProcess`・`ModuleOwner`・`TryGetProcess(ProcessKey, …)` の再生の結果が無いのでコンパイルエラー（`TryGetProcess(ProcessKey, …)` 自体は Task 4 で足してある）

- [x] **Step 4: 工程の表に再生のモジュール倍率と「自動か」を足す**

`ProcessTable.cs`:
- フィールド `_modifiers` の下に `private readonly Dictionary<RegenerationProcessKey, ProcessModifiers> _regenerationModifiers = new();` を足す。
- `ModifiersOf` の下に足す:

```csharp
        // 作り方が「自動」か（再生は自動の素材だけに入れる。裁定 2026-12-04）
        // Whether the route is automatic (regeneration only goes to automatic materials; ruling 2026-12-04)
        internal bool IsAutoChoice(MaterialKey material) => _plan.GetProcessSetting(material).Machine is AutoMachineChoice;

        // 再生工程のモジュール倍率。機械は再生レシピの機械、モジュールは再生の設定から（割当の回ごとに引くのでログが重ならないよう覚える）
        // Module multipliers of a regeneration process: the recycling recipe's machine and the regeneration settings (cached so per-round lookups do not repeat logs)
        internal ProcessModifiers RegenerationModifiersOf(RegenerationProcessKey key, RecipeProcess process)
        {
            if (_regenerationModifiers.TryGetValue(key, out var cached)) return cached;
            var modifiers = ProcessModifiers.From(_catalog, process.Recipe.Machine, _plan.GetRegenerationSetting(key).ModuleItemGuids);
            _regenerationModifiers[key] = modifiers;
            return modifiers;
        }
```

- [x] **Step 5: 再生の流量・回数の型を書く**

`Calculation/Regeneration/RegenerationFlows.cs`（ソルバー 3 か所〈`DemandSolver`・`CyclicRecipeBalance`・`DemandEquipment.BalanceFlows`〉が再生の流量を足し込むのは `SeedTotals` の 1 か所だけ。`CyclicRecipeBalance` に残る「充当を需要から引いて正味へ畳む」処理は再生の足し込みではなく既存の充当の畳み込みで、`SeedTotals` へは寄せない）:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 再生工程が足す需要（使用済み品・燃料）と戻す量（素材）。ソルバーには符号付きの追加流量として渡す
    /// Demand added by regeneration (spent items, fuel) and the amount it returns (materials); fed to the solver as signed extra flows
    /// </summary>
    internal sealed class RegenerationFlows
    {
        public static readonly RegenerationFlows None = new(new Dictionary<MaterialKey, MaterialRunRatio>(), new Dictionary<MaterialKey, MaterialRunRatio>());

        public IReadOnlyDictionary<MaterialKey, MaterialRunRatio> Demand { get; }
        public IReadOnlyDictionary<MaterialKey, MaterialRunRatio> Supply { get; }

        public RegenerationFlows(IReadOnlyDictionary<MaterialKey, MaterialRunRatio> demand, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> supply)
        {
            Demand = demand;
            Supply = supply;
        }

        public MaterialRunRatio DemandOf(MaterialKey material) => Demand.TryGetValue(material, out var amount) ? amount : default;
        public MaterialRunRatio SupplyOf(MaterialKey material) => Supply.TryGetValue(material, out var amount) ? amount : default;

        // ソルバーの集計の起点。目標と再生の入力を需要に、再生の戻す量を充当に足す（目標の順を先に保つ）
        // Starting totals for the solvers: targets and regeneration inputs as demand, regeneration returns as credit (target order first)
        internal (Dictionary<MaterialKey, MaterialRunRatio> Demand, Dictionary<MaterialKey, MaterialRunRatio> Credit) SeedTotals(IReadOnlyList<PlanTarget> targets)
        {
            var demand = new Dictionary<MaterialKey, MaterialRunRatio>();
            var credit = new Dictionary<MaterialKey, MaterialRunRatio>();
            foreach (var target in targets) Add(demand, MaterialKey.Item(target.ItemGuid), MaterialRunRatio.FromDouble(target.PerMinute));
            foreach (var (material, amount) in Demand) Add(demand, material, amount);
            foreach (var (material, amount) in Supply) Add(credit, material, amount);
            return (demand, credit);

            #region Internal

            static void Add(Dictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material, MaterialRunRatio addition)
                => amounts[material] = (amounts.TryGetValue(material, out var current) ? current : default) + addition;

            #endregion
        }
    }
}
```

`Calculation/Regeneration/RegenerationRun.cs`（再生の流量の導出はこのファイルだけ。割当の `Take`・ソルバーへ渡す `RegenerationRuns`・矢印の `BuildEdges`・箱の `ProcessResult` がすべてここを通る）:

```csharp
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 再生工程1つ（工程キー・再生レシピ・モジュール倍率・毎分の加工回数）と、その流量の導出
    /// One regeneration process (key, recycling recipe, module multipliers, crafts per minute) and the derivation of its flows
    /// </summary>
    internal sealed class RegenerationRun
    {
        public RegenerationProcessKey Key { get; }
        public RecipeProcess Process { get; }
        public ProcessModifiers Modifiers { get; }
        public MaterialRunRatio Runs { get; }

        public RegenerationRun(RegenerationProcessKey key, RecipeProcess process, ProcessModifiers modifiers, MaterialRunRatio runs)
        {
            Key = key;
            Process = process;
            Modifiers = modifiers;
            Runs = runs;
        }

        // 1 回の加工で食う量（モジュールは入力を変えない）
        // Amount consumed per craft (modules do not change inputs)
        public static MaterialRunRatio InputPerRun(RecipeProcess process, MaterialKey input) => MaterialRunRatio.FromDouble(process.Recipe.InputPerCraft(input));

        // 1 回の加工で出る量（生産性モジュールの追加出力を含む）
        // Amount produced per craft (including the productivity module's extra output)
        public static MaterialRunRatio OutputPerRun(RecipeProcess process, ProcessModifiers modifiers, MaterialKey output)
            => MaterialRunRatio.FromDouble(process.Recipe.OutputPerCraft(output)) * MaterialRunRatio.FromDouble(modifiers.YieldOf(output));

        public IEnumerable<(MaterialKey Material, MaterialRunRatio PerMinute)> Inputs()
            => Process.Recipe.Inputs.Select(input => input.Material).Distinct().Select(material => (material, Runs * InputPerRun(Process, material)));

        public IEnumerable<(MaterialKey Material, MaterialRunRatio PerMinute)> Outputs()
            => Process.Recipe.Outputs.Select(output => output.Material).Distinct().Select(material => (material, Runs * OutputPerRun(Process, Modifiers, material)));

        // 素材へ戻した量（毎分）
        // Amount returned to the material per minute
        public MaterialRunRatio Returned => Runs * OutputPerRun(Process, Modifiers, Key.Material);
    }
}
```

`Calculation/Regeneration/RegenerationRuns.cs`:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 計画の再生工程の一覧と、それが足す流量
    /// The plan's regeneration processes and the flows they add
    /// </summary>
    internal sealed class RegenerationRuns
    {
        public static readonly RegenerationRuns None = new(Array.Empty<RegenerationRun>());

        public IReadOnlyList<RegenerationRun> Runs { get; }
        public RegenerationFlows Flows { get; }

        public RegenerationRuns(IReadOnlyList<RegenerationRun> runs)
        {
            // 流量は RegenerationRun の導出をそのまま合算する（モジュールの追加出力も込み）
            // Sum the flows derived by RegenerationRun as they are (including extra output from modules)
            Runs = runs;
            var demand = new Dictionary<MaterialKey, MaterialRunRatio>();
            var supply = new Dictionary<MaterialKey, MaterialRunRatio>();
            foreach (var run in runs)
            {
                foreach (var (material, perMinute) in run.Inputs()) Add(demand, material, perMinute);
                foreach (var (material, perMinute) in run.Outputs()) Add(supply, material, perMinute);
            }
            Flows = new RegenerationFlows(demand, supply);
        }

        public bool SameAs(RegenerationRuns other)
        {
            if (Runs.Count != other.Runs.Count) return false;
            for (var i = 0; i < Runs.Count; i++)
            {
                if (!Runs[i].Key.Equals(other.Runs[i].Key) || Runs[i].Runs.CompareTo(other.Runs[i].Runs) != 0) return false;
            }
            return true;
        }

        private static void Add(Dictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material, MaterialRunRatio addition)
            => amounts[material] = (amounts.TryGetValue(material, out var current) ? current : default) + addition;
    }
}
```

- [x] **Step 6: 再生レシピの判定を取り出す**

`Rules/RecyclingRecipeFilter.cs` を次に置き換える（`FeedsWithoutConsuming` の判定は同値のまま。遡る探索は `Walk` の 1 本にし、`UnobtainableInputs` と `LeadsBackTo` が共有する。再生の割当用に、その素材を食う工程でしか賄えず、作り方を遡ると素材へ戻る入力＝使用済み品を返す `SpentInputs` を足す。作り方も採掘元も無い燃料〈未解放の石炭など〉は「得られない」が素材へ戻らないので使用済み品に数えず、普通の需要として未解放の箱に出す）:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 再生レシピ（入力がその素材を食う工程でしか賄えずループに陥るもの）を見分ける
    /// Detects recycling recipes (an input only obtainable by consuming the material, which loops)
    /// </summary>
    internal static class RecyclingRecipeFilter
    {
        private static readonly IReadOnlyDictionary<MaterialKey, ResolvedProcess> NoSelections = new Dictionary<MaterialKey, ResolvedProcess>();

        internal static bool FeedsWithoutConsuming(ProductionCatalog catalog, ProductionRecipe recipe, MaterialKey material)
        {
            return UnobtainableInputs(catalog, recipe, material, NoSelections).Count == 0;
        }

        internal static bool FeedsWithoutConsuming(ProductionCatalog catalog, ProductionRecipe recipe, MaterialKey material, IReadOnlyDictionary<MaterialKey, ResolvedProcess> selected)
        {
            return UnobtainableInputs(catalog, recipe, material, selected).Count == 0;
        }

        // 再生工程の割当用。素材を食わずには得られず、作り方を遡ると素材へ戻る入力（使用済み品・失敗品）
        // For regeneration: inputs unobtainable without consuming the material whose recipes lead back to it (spent or failed items)
        internal static IReadOnlyCollection<MaterialKey> SpentInputs(ProductionCatalog catalog, ProductionRecipe recipe, MaterialKey material)
        {
            return UnobtainableInputs(catalog, recipe, material, NoSelections).Where(input => !input.Equals(material) && LeadsBackTo(catalog, input, material)).ToArray();
        }

        // start の作り方を遡り、素材を入力に使う工程へ行き着くか（探索は Walk の 1 本）
        // Whether walking start's recipes backwards reaches a recipe consuming the material (one traversal, Walk)
        private static bool LeadsBackTo(ProductionCatalog catalog, MaterialKey start, MaterialKey material)
        {
            Walk(catalog, new[] { start }, material, NoSelections, out var reachesMaterial);
            return reachesMaterial;
        }

        // starts から作り方の入力を遡って集める。素材そのものには入らず、行き着いたかだけを返す
        // Collect materials reachable backwards through recipe inputs from starts; the material itself is not entered, only reported
        private static HashSet<MaterialKey> Walk(ProductionCatalog catalog, IEnumerable<MaterialKey> starts, MaterialKey material, IReadOnlyDictionary<MaterialKey, ResolvedProcess> selected, out bool reachesMaterial)
        {
            reachesMaterial = false;
            var found = new HashSet<MaterialKey>();
            var queue = new Queue<MaterialKey>(starts);
            while (0 < queue.Count)
            {
                var next = queue.Dequeue();
                if (next.Equals(material))
                {
                    reachesMaterial = true;
                    continue;
                }
                if (!found.Add(next)) continue;
                foreach (var producer in RecipesFor(catalog, selected, next))
                {
                    foreach (var input in producer.Inputs) queue.Enqueue(input.Material);
                }
            }
            return found;
        }

        // 確定した工程はその枝だけを辿り、まだ決まっていない素材は全候補を調べる
        // Traverse only the selected branch for decided materials, and every candidate for undecided materials
        private static IReadOnlyList<ProductionRecipe> RecipesFor(ProductionCatalog catalog, IReadOnlyDictionary<MaterialKey, ResolvedProcess> selected, MaterialKey candidate)
        {
            if (!selected.TryGetValue(candidate, out var process)) return catalog.RecipesProducing(candidate);
            return process is RecipeProcess producer ? new[] { producer.Recipe } : Array.Empty<ProductionRecipe>();
        }

        private static IReadOnlyCollection<MaterialKey> UnobtainableInputs(ProductionCatalog catalog, ProductionRecipe recipe, MaterialKey material, IReadOnlyDictionary<MaterialKey, ResolvedProcess> selected)
        {
            // 入力から遡れる素材を集め、その素材を食わずに得られるものを不動点で広げる
            // Collect materials reachable from the inputs, then grow the set obtainable without consuming the material to a fixed point
            var reachable = Walk(catalog, recipe.Inputs.Select(input => input.Material), material, selected, out var reachesMaterial);

            // 入力からこの素材へ戻る道が無ければループしようがない（未解放で止まるだけの候補も順位どおり採る）
            // With no path from the inputs back to this material it cannot loop (a candidate that only stops at locked materials keeps its rank)
            if (!reachesMaterial) return Array.Empty<MaterialKey>();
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
            return recipe.Inputs.Select(input => input.Material).Where(input => input.Equals(material) || !obtainable.Contains(input)).Distinct().ToArray();

            #region Internal

            bool IsObtainable(MaterialKey candidate)
            {
                // 採掘・ポンプか入力が全部得られるレシピがある。作り方の無い素材は数えない（数えると自動が別の経路を選んだときにループを見逃す）
                // Has a miner/pump or a fully fed recipe; no-way materials do not count (counting them misses loops when auto picks another route)
                var hasSource = selected.TryGetValue(candidate, out var process) ? process is SourceProcess : 0 < catalog.SourcesFor(candidate).Count;
                if (hasSource) return true;
                foreach (var producer in RecipesFor(catalog, selected, candidate))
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

- [x] **Step 7: ソルバーに再生の流量を通す**

`DemandSolution.cs` を次に置き換える:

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
        internal IReadOnlyDictionary<MaterialKey, double> MachineCounts { get; }
        internal IReadOnlyDictionary<MaterialKey, MaterialRunRatio> ExactRates { get; }
        internal IReadOnlyDictionary<MaterialKey, MaterialRunRatio> ExactDemand { get; }
        internal IReadOnlyDictionary<MaterialKey, MaterialRunRatio> ExactCredit { get; }
        public IReadOnlyDictionary<MaterialKey, double> GrossDemand { get; }
        public IReadOnlyDictionary<MaterialKey, double> ByproductCredit { get; }
        public IReadOnlyList<MaterialKey> Materials { get; }

        internal DemandSolution(DemandSolveStatus status, IReadOnlyDictionary<MaterialKey, double> runRate, IReadOnlyDictionary<MaterialKey, double> machineCounts, IReadOnlyDictionary<MaterialKey, double> grossDemand, IReadOnlyDictionary<MaterialKey, double> byproductCredit, IReadOnlyList<MaterialKey> materials)
            : this(status, runRate, machineCounts, grossDemand, byproductCredit, materials, new Dictionary<MaterialKey, MaterialRunRatio>(), new Dictionary<MaterialKey, MaterialRunRatio>(), new Dictionary<MaterialKey, MaterialRunRatio>())
        {
        }

        internal DemandSolution(DemandSolveStatus status, IReadOnlyDictionary<MaterialKey, double> runRate, IReadOnlyDictionary<MaterialKey, double> machineCounts, IReadOnlyDictionary<MaterialKey, double> grossDemand, IReadOnlyDictionary<MaterialKey, double> byproductCredit, IReadOnlyList<MaterialKey> materials,
            IReadOnlyDictionary<MaterialKey, MaterialRunRatio> exactRates, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> exactDemand, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> exactCredit)
        {
            Status = status;
            RunRate = runRate;
            MachineCounts = machineCounts;
            ExactRates = exactRates;
            ExactDemand = exactDemand;
            ExactCredit = exactCredit;
            GrossDemand = grossDemand;
            ByproductCredit = byproductCredit;
            Materials = materials;
        }

        // 再生の割当が収まらなかったとき、最後の解を未収束として出す
        // Show the last solution as not converged when the regeneration assignment did not settle
        internal DemandSolution AsNotConverged() => new(DemandSolveStatus.NotConverged, RunRate, MachineCounts, GrossDemand, ByproductCredit, Materials, ExactRates, ExactDemand, ExactCredit);
    }
}
```

`DemandSolver.cs`:
- 15 行目のシグネチャを `internal static DemandSolution Solve(IReadOnlyList<PlanTarget> targets, ProcessTable table, RegenerationFlows regeneration)` にする（クラスは `public static` のまま）。
- `Accumulate` の `var gross = new Dictionary<MaterialKey, double>();`・`var credit = new Dictionary<MaterialKey, double>();`・`foreach (var target in targets) Add(gross, ...);` の 3 行を次にする（`ownRecipeCredit` 等の宣言はそのまま）:

```csharp
                // 目標と再生工程の入力は需要、再生の戻す量は副産物と同じく充当として数える（起点は RegenerationFlows の 1 か所）
                // Targets and regeneration inputs count as demand, regeneration returns as credit like by-products (seeded in one place in RegenerationFlows)
                var (seedDemand, seedCredit) = regeneration.SeedTotals(targets);
                var gross = seedDemand.ToDictionary(pair => pair.Key, pair => pair.Value.Runs);
                var credit = seedCredit.ToDictionary(pair => pair.Key, pair => pair.Value.Runs);
```

（`ToDictionary` は挿入順を保つので、`gross.Keys` から作る探索順は今までどおり目標の順で始まる。）

- `TryBalance` を次に置き換える:

```csharp
            bool TryBalance(out DemandSolution solution)
            {
                solution = null;
                if (!CyclicRecipeBalance.TrySolve(targets, regeneration, order, table, out var exactRates, out var recipeCounts)) return false;
                var (flowRates, flowDemand, byproducts, exactCredit) = DemandEquipment.BalanceFlows(targets, regeneration, table, exactRates);
                var balanced = flowRates.ToDictionary(pair => pair.Key, pair => pair.Value.Runs);
                var demand = flowDemand.ToDictionary(pair => pair.Key, pair => pair.Value.Runs);
                if (!Finite(demand) || !Finite(byproducts) || !Finite(balanced)) return false;
                var balancedCounts = DemandEquipment.CountsForBalance(table, flowRates, recipeCounts);
                if (!DemandEquipment.CanDisplay(table, balanced, balancedCounts, byproducts)) return false;
                rate = balanced;
                solution = new DemandSolution(DemandSolveStatus.Converged, balanced, balancedCounts, demand, byproducts, Present(demand, byproducts), flowRates, flowDemand, exactCredit);
                return true;
            }
```

`CyclicRecipeBalance.TrySolve` のシグネチャを `internal static bool TrySolve(IReadOnlyList<PlanTarget> targets, RegenerationFlows regeneration, IReadOnlyList<MaterialKey> order, ProcessTable table, out Dictionary<MaterialKey, MaterialRunRatio> rates, out Dictionary<MaterialKey, double> recipeCounts)` にし、`var demands = targets.GroupBy(...)...;` の 1 行を次にする:

```csharp
            // 群ごとの解は正味の需要で解くので、起点の充当（再生の戻す量）を需要から引く（負の需要は他の群の消費で打ち消される）
            // Groups solve net demand, so subtract the seeded credit (regeneration returns) from demand (negative demand cancels against other groups' consumption)
            var (demands, seedCredit) = regeneration.SeedTotals(targets);
            foreach (var (material, amount) in seedCredit) demands[material] = (demands.TryGetValue(material, out var current) ? current : default) - amount;
```

`DemandEquipment.BalanceFlows` を次に置き換える（戻り値に正確な充当を足す）:

```csharp
        internal static (Dictionary<MaterialKey, MaterialRunRatio> Rates, Dictionary<MaterialKey, MaterialRunRatio> Demand, Dictionary<MaterialKey, double> Credits, Dictionary<MaterialKey, MaterialRunRatio> ExactCredits) BalanceFlows(
            IReadOnlyList<PlanTarget> targets, RegenerationFlows regeneration, ProcessTable table, IReadOnlyDictionary<MaterialKey, MaterialRunRatio> exactRates)
        {
            // 群をまたぐ変換比を保持したまま総需要と副産物を集計（起点の目標・再生は RegenerationFlows の 1 か所）
            // Preserve conversion ratios across components while summing gross demand and by-products (targets and regeneration seeded in RegenerationFlows)
            var (demands, credits) = regeneration.SeedTotals(targets);
            foreach (var (material, rate) in exactRates)
            {
                var recipe = (RecipeProcess)table.Get(material);
                var modifiers = table.ModifiersOf(material);
                foreach (var input in recipe.Recipe.Inputs) Add(demands, input.Material, rate * MaterialRunRatio.FromDouble(input.Amount));
                foreach (var output in recipe.Recipe.Outputs)
                {
                    if (output.Material.Equals(material)) continue;
                    Add(credits, output.Material, rate * MaterialRunRatio.FromDouble(output.Amount) * MaterialRunRatio.FromDouble(modifiers.YieldOf(output.Material)));
                }
            }

            var rates = exactRates.ToDictionary(pair => pair.Key, pair => pair.Value);
            foreach (var (material, demand) in demands)
            {
                if (table.Get(material) is RecipeProcess) continue;
                var remainder = demand - (credits.TryGetValue(material, out var credit) ? credit : default);
                if (remainder.Sign > 0) rates.Add(material, remainder);
            }
            return (rates, demands, credits.ToDictionary(pair => pair.Key, pair => pair.Value.Runs), credits);

            #region Internal

            static void Add(Dictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material, MaterialRunRatio addition)
                => amounts[material] = (amounts.TryGetValue(material, out var current) ? current : default) + addition;

            #endregion
        }
```

テストの呼び出し `DemandSolver.Solve(targets, table)`（`ProductionPlanCalculatorTest.cs:77`、`DemandSolverTest.cs:194`、`ProductionBalanceRegressionTest.cs:27,92`、`ExactMaterialFlowTest.cs:22`）は第 3 引数に `RegenerationFlows.None` を足す。`new DemandSolution(` を他で呼んでいれば（`git grep -n "new DemandSolution(" moorestech_client/Assets/Scripts`）第 9 引数に空の辞書を足す。

- [x] **Step 8: 割当ループを書く**

`Calculation/Regeneration/RegenerationAssignment.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 計画内で余る使用済み品を、作り方が自動の素材の不足を上限に再生レシピへ割り当てる（ADR 0108 追補 2026-12-03・2026-12-04）
    /// Assigns spare spent items to recycling recipes, capped by the shortfall of materials on the automatic route (ADR 0108 addendum 2026-12-03 / 12-04)
    /// </summary>
    internal static class RegenerationAssignment
    {
        internal static RegenerationRuns Assign(ProductionCatalog catalog, ProcessTable table, DemandSolution solution, RegenerationRuns current)
        {
            // 今の再生を除いた収支で、使用済み品の余りと素材の不足を出す
            // Without the current regeneration, find spare spent items and each material's shortfall
            var spare = new Dictionary<MaterialKey, MaterialRunRatio>();
            var need = new Dictionary<MaterialKey, MaterialRunRatio>();
            foreach (var material in solution.Materials)
            {
                var credit = Value(solution.ExactCredit, material) - current.Flows.SupplyOf(material);
                var demand = Value(solution.ExactDemand, material) - current.Flows.DemandOf(material);
                var balance = credit - demand;
                if (balance.Sign > 0) spare[material] = balance;
                else if (balance.Sign < 0) need[material] = demand - credit;
            }

            // 素材は計算の順、再生レシピは自動選定の候補順。1 素材に使用済み品が複数なら先頭から全部、1 つの使用済み品には先の 1 レシピだけ
            // Materials in calculation order, recipes in auto-selection order; several spent items for one material all run from the top, one spent item feeds only the first recipe
            var runs = new List<RegenerationRun>();
            var assignedSpent = new HashSet<MaterialKey>();
            foreach (var material in solution.Materials)
            {
                var standard = table.Get(material);
                // silent-ok: 手動の作り方（裁定 2026-12-04）・供給・循環レシピの代用は再生しない / 箱の作り方・「計算しない」・「循環するレシピで計算」の表示と、使用済み品の余剰
                if (!need.ContainsKey(material) || !table.IsAutoChoice(material) || standard is SuppliedProcess || standard is RecipeProcess { IsAutoCycleFallback: true }) continue;
                var usedRecipes = new HashSet<Guid>();
                if (standard is RecipeProcess chosen) usedRecipes.Add(chosen.Recipe.BaseRecipeGuid);
                foreach (var candidate in ProcessResolver.ListCandidates(catalog, material))
                {
                    if (!need.ContainsKey(material)) break;
                    if (candidate is not RecipeProcess recipe || !usedRecipes.Add(recipe.Recipe.BaseRecipeGuid)) continue;
                    // 素材自身を入力に使うレシピ（触媒・自己投入）は再生に数えない
                    // Recipes that take the material itself as input (catalysts, self-feed) are not regeneration
                    if (recipe.Recipe.Inputs.Any(input => input.Material.Equals(material))) continue;
                    var spent = RecyclingRecipeFilter.SpentInputs(catalog, recipe.Recipe, material);
                    // silent-ok: 計画内で使用済み品が余っていなければ再生しない / 使用済み品は箱に需要0・余剰0で見える
                    if (spent.Count == 0 || !spent.All(spare.ContainsKey)) continue;
                    // silent-ok: 同じ使用済み品は候補順で先の再生レシピに回した（石炭版と木炭版を並べない） / 先の再生工程の箱が見える
                    if (spent.Any(assignedSpent.Contains)) continue;
                    var key = ProcessKey.Regeneration(material, recipe.Recipe.BaseRecipeGuid);
                    var modifiers = table.RegenerationModifiersOf(key, recipe);
                    runs.Add(new RegenerationRun(key, recipe, modifiers, Take(recipe, modifiers, material, spent)));
                    assignedSpent.UnionWith(spent);
                }
            }
            return new RegenerationRuns(runs);

            #region Internal

            MaterialRunRatio Take(RecipeProcess recipe, ProcessModifiers modifiers, MaterialKey material, IReadOnlyCollection<MaterialKey> spent)
            {
                // 不足と、各使用済み品の余りのうち一番小さい回数まで回す（量は RegenerationRun の導出を使う）
                // Run up to the smallest of the shortfall and each spent item's spare (amounts come from RegenerationRun)
                var output = RegenerationRun.OutputPerRun(recipe, modifiers, material);
                var amount = need[material] / output;
                foreach (var input in spent)
                {
                    var limit = spare[input] / RegenerationRun.InputPerRun(recipe, input);
                    if (limit.CompareTo(amount) < 0) amount = limit;
                }
                Subtract(need, material, amount * output);
                foreach (var input in spent) Subtract(spare, input, amount * RegenerationRun.InputPerRun(recipe, input));
                return amount;
            }

            static void Subtract(Dictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material, MaterialRunRatio used)
            {
                var rest = amounts[material] - used;
                if (rest.Sign > 0) amounts[material] = rest;
                else amounts.Remove(material);
            }

            #endregion
        }

        private static MaterialRunRatio Value(IReadOnlyDictionary<MaterialKey, MaterialRunRatio> amounts, MaterialKey material) => amounts.TryGetValue(material, out var amount) ? amount : default;
    }
}
```

（`spare` に入る時点で余りは正なので `Take` の回数は正。工程キーの再生レシピは `BaseRecipeGuid` にする〈保存される設定と位置が、レシピのレベル違いが替わっても同じ箱に当たるように〉。`assignedSpent` は ADR 追補の「1 つの使用済み品に再生レシピが複数なら 1 つ」を明示する。素材の不足と使用済み品の余りを先のレシピが使い切るので今の形では結果は変わらないが、使用済み品を 2 つ食う再生レシピが混ざっても 2 つ並ばないことをコードで保つ。）

`Calculation/Regeneration/RegenerationBalance.cs`:

```csharp
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;
using UnityEngine;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 需要を解く→余った使用済み品を再生に割り当てる→再生込みで解き直す、を割当が変わらなくなるまで回す
    /// Solve demand, assign spare spent items to regeneration and re-solve with it until the assignment stops changing
    /// </summary>
    internal static class RegenerationBalance
    {
        private const int MaxRounds = 8;

        internal static (DemandSolution Solution, RegenerationRuns Regeneration) Solve(ProductionCatalog catalog, IReadOnlyList<PlanTarget> targets, ProcessTable table)
        {
            var runs = RegenerationRuns.None;
            for (var round = 0; round < MaxRounds; round++)
            {
                var solution = DemandSolver.Solve(targets, table, runs.Flows);
                // silent-ok: 未収束は DemandSolver がログ済み / 画面上部の未収束の帯
                if (solution.Status == DemandSolveStatus.NotConverged) return (solution, runs);
                var next = RegenerationAssignment.Assign(catalog, table, solution, runs);
                if (next.SameAs(runs)) return (solution, runs);
                runs = next;
            }

            Debug.LogWarning($"[RegenerationBalance] regeneration assignment did not settle in {MaxRounds} rounds; showing the last one as not converged");
            return (DemandSolver.Solve(targets, table, runs.Flows).AsNotConverged(), runs);
        }
    }
}
```

- [x] **Step 9: 結果の型に工程の識別子を足す**

`ProcessResult.cs`（`ProcessResult` クラス）:
- `public MaterialKey EquipmentOwner { get; }` を `public ProcessKey ModuleOwner { get; }`（モジュールの持ち主の工程。通常工程は持ち主の素材の `StandardProcessKey`、再生工程は自分のキー）に替え、2 つのコンストラクタの引数 `MaterialKey equipmentOwner` も `ProcessKey moduleOwner` にする（名前を替えて全使用箇所をコンパイルエラーにする）。
- プロパティに足す: `public ProcessKey Key { get; }` と `public bool IsRegeneration => Key is RegenerationProcessKey;`
- public コンストラクタの本体の先頭に `Key = ProcessKey.Standard(process.Material);` を足す。
- 既存の internal コンストラクタ（`MaterialRunRatio` 版）の直後に足す（再生の値は呼び出し側に固定値を並べず、割当の結果から出す）:

```csharp
        // 再生工程用。値は割当の結果から出す。不足分を上限に割り当てるので余剰は無く、目標は通常工程が持つ
        // For regeneration processes, derived from the assignment; it is capped by the shortfall so has no surplus, and targets belong to the standard process
        internal ProcessResult(RegenerationRun run, double machineCount, ProcessPower power)
            : this(run.Process, run.Key, run.Returned, run.Returned, 0d, machineCount, run.Modifiers, power, false)
        {
            Key = run.Key;
        }
```

`PlanEdge.cs`:
- `PlanEdgeKind` に `Regeneration,` を足す（`Byproduct` の後）。
- `PlanEdge` の `From`/`To` を `public ProcessKey FromProcess { get; }` / `public ProcessKey ToProcess { get; }` に改名し、2 つのコンストラクタの引数 `MaterialKey from, MaterialKey to` を `ProcessKey from, ProcessKey to` にする。
- 要約コメントを「工程の箱から箱への流れ（入力は 供給側→使う側、副産物は 作る側→副産物、再生は 再生工程→素材の通常工程）」／“Flow between process boxes (inputs supplier→consumer, by-products producer→by-product, regeneration regeneration process→the material's standard process)” にする。

`ProductionPlanResult` の `TryGetProcess` の 2 つ（Task 4 で足した工程キー版を含む）を次にする:

```csharp
        // 工程キーが一致する工程（通常・再生とも）
        // The process whose key matches (standard or regeneration)
        public bool TryGetProcess(ProcessKey key, out ProcessResult process)
        {
            process = Processes.FirstOrDefault(p => p.Key.Equals(key));
            return process != null;
        }

        // 素材の通常工程だけを返す（作り方の候補と「計算しない」は通常工程のもの）
        // Returns only the material's standard process (route candidates and supply belong to it)
        public bool TryGetProcess(MaterialKey material, out ProcessResult process) => TryGetProcess(ProcessKey.Standard(material), out process);
```

- [x] **Step 10: 計算機で再生工程と矢印を出す**

`ProductionPlanCalculator.cs` を次に置き換える:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Catalog;

namespace Client.Ui.State.ProductionPlanner.Calculation
{
    /// <summary>
    /// 工程別の台数と動力／矢印別のベルト本数
    /// Machine counts and power by process / Belt counts by edge
    /// </summary>
    public static class ProductionPlanCalculator
    {
        public static ProductionPlanResult Calculate(ProductionCatalog catalog, ProductionPlanSnapshot plan)
        {
            var table = new ProcessTable(catalog, plan);
            var (solution, regeneration) = RegenerationBalance.Solve(catalog, plan.Targets, table);
            var hasBelt = table.TryGetBelt(out var belt);
            var targets = new HashSet<MaterialKey>(plan.Targets.Select(t => MaterialKey.Item(t.ItemGuid)));

            var owners = solution.RunRate.Keys.Where(key => table.Get(key) is RecipeProcess)
                .ToDictionary(key => ((RecipeProcess)table.Get(key)).Recipe, key => key);
            // 再生工程は、戻す先の素材の通常工程の直後に並べる
            // Regeneration processes follow the standard process of the material they restore
            var processes = new List<ProcessResult>();
            foreach (var material in solution.Materials)
            {
                processes.Add(BuildProcess(material));
                foreach (var run in regeneration.Runs.Where(run => run.Key.Material.Equals(material))) processes.Add(BuildRegeneration(run));
            }
            return new ProductionPlanResult(solution.Status, processes, BuildEdges(), SumPower());

            #region Internal

            ProcessResult BuildProcess(MaterialKey material)
            {
                // 作った量は 稼働量×1 回の出力（取り方などは稼働量そのもの）。余剰は 作った量＋副産物と再生の充当−需要
                // Produced is run rate × output per craft (or the run rate itself); surplus is produced + by-product and regeneration credit − demand
                var process = table.Get(material);
                var runRate = Value(solution.RunRate, material);
                var demand = solution.ExactDemand.TryGetValue(material, out var exactDemand)
                    ? exactDemand : MaterialRunRatio.FromDouble(Value(solution.GrossDemand, material));
                var modifiers = table.ModifiersOf(material);
                var produced = process is RecipeProcess r ? Flow(material, runRate, r.Recipe.OutputPerCraft(material), modifiers.YieldOf(material)) : Flow(material, runRate, 1d, 1d);
                var surplus = Math.Max(0d, produced.Runs + Value(solution.ByproductCredit, material) - demand.Runs);
                var count = Value(solution.MachineCounts, material);
                var owner = process is RecipeProcess active && owners.TryGetValue(active.Recipe, out var source) ? source : material;
                return new ProcessResult(process, ProcessKey.Standard(owner), produced, demand, surplus, count, modifiers, Power(process, count, modifiers), targets.Contains(material));
            }

            ProcessResult BuildRegeneration(RegenerationRun run)
            {
                // 台数と動力は再生の設定のモジュールで数える（量は RegenerationRun の導出）
                // Count machines and drive with the regeneration settings' modules (amounts come from RegenerationRun)
                var count = run.Runs.MachineCount(run.Process.Recipe.CycleTicks(run.Modifiers.TimeMultiplier));
                return new ProcessResult(run, count, Power(run.Process, count, run.Modifiers));
            }

            List<PlanEdge> BuildEdges()
            {
                var flows = new List<(ProcessKey from, ProcessKey to, MaterialRunRatio amount, PlanEdgeKind kind)>();
                foreach (var material in solution.Materials)
                {
                    if (table.Get(material) is not RecipeProcess recipe) continue;
                    var runRate = Value(solution.RunRate, material);
                    if (runRate <= 0d) continue;
                    var modifiers = table.ModifiersOf(material);
                    var self = ProcessKey.Standard(material);
                    foreach (var input in recipe.Recipe.Inputs) flows.Add((ProcessKey.Standard(input.Material), self, Flow(material, runRate, input.Amount, 1d), PlanEdgeKind.Input));
                    foreach (var output in recipe.Recipe.Outputs)
                    {
                        if (!output.Material.Equals(material)) flows.Add((self, ProcessKey.Standard(output.Material), Flow(material, runRate, output.Amount, modifiers.YieldOf(output.Material)), PlanEdgeKind.Byproduct));
                    }
                }
                // 再生は 入力→再生工程→素材の通常工程。素材以外の出力は副産物として流す
                // Regeneration flows inputs -> regeneration -> the material's standard process; other outputs flow as by-products
                foreach (var run in regeneration.Runs)
                {
                    foreach (var (input, perMinute) in run.Inputs()) flows.Add((ProcessKey.Standard(input), run.Key, perMinute, PlanEdgeKind.Input));
                    foreach (var (output, perMinute) in run.Outputs())
                    {
                        var kind = output.Equals(run.Key.Material) ? PlanEdgeKind.Regeneration : PlanEdgeKind.Byproduct;
                        flows.Add((run.Key, ProcessKey.Standard(output), perMinute, kind));
                    }
                }
                return flows.GroupBy(flow => (flow.from, flow.to, flow.kind))
                    .Select(group => Edge(group.Key.from, group.Key.to, group.Aggregate(default(MaterialRunRatio), (total, flow) => total + flow.amount), group.Key.kind)).ToList();
            }

            MaterialRunRatio Flow(MaterialKey owner, double runs, double units, double yieldMultiplier)
            {
                if (!solution.ExactRates.TryGetValue(owner, out var exact)) return MaterialRunRatio.FromDouble(ProcessMachineMath.MultiplyFlow(runs, units * yieldMultiplier));
                return exact * MaterialRunRatio.FromDouble(units) * MaterialRunRatio.FromDouble(yieldMultiplier);
            }

            PlanEdge Edge(ProcessKey from, ProcessKey to, MaterialRunRatio perMinute, PlanEdgeKind kind)
            {
                // アイテムの矢印だけ本数を算出。運ぶ素材は入力なら出どころ、副産物と再生なら行き先
                // Count belts on item edges only; the carried material is the source for inputs and the destination otherwise
                var carried = kind == PlanEdgeKind.Input ? from.Material : to.Material;
                EdgeBeltLoad load = carried.Kind == MaterialKind.Fluid ? FluidLoad.Instance
                    : hasBelt ? new ItemBeltLoad(ProcessMachineMath.Ceiling(perMinute.EquipmentCountForCapacity(belt.ItemsPerMinute, 1d)))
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

            double Value(IReadOnlyDictionary<MaterialKey, double> map, MaterialKey material) => map.TryGetValue(material, out var value) ? value : 0d;

            ProcessPower Power(ResolvedProcess process, double count, ProcessModifiers modifiers)
            {
                // 電力は切り上げた台数で数える（稼働率で割り引かない。裁定「切り上げた台数で数える」）
                // Drive is counted on the rounded-up machine count (not discounted by utilisation; ruling "count rounded-up machines")
                if (!ProcessMachineMath.TryGetMachine(process, out var machine)) return ProcessPower.None;
                var ceiling = ProcessMachineMath.Ceiling(count);
                return machine.Power.ForMachines(ceiling, modifiers.PowerMultiplier);
            }

            #endregion
        }
    }
}
```

- [x] **Step 11: 改名で壊れたテストの呼び出しを追従させる**

`EquipmentOwner` の改名: `ProductionBalanceRegressionTest.cs:102` と `ProductionPlanMachineEditTest.cs:26` の `Assert.AreEqual(Ingot, byproduct.EquipmentOwner)` を `Assert.AreEqual(ProcessKey.Standard(Ingot), byproduct.ModuleOwner)` に、`ProductionPlannerTablesTest.cs:128` の `new ProcessResult(target.Process, target.Process.Material, …)` の第 2 引数を `ProcessKey.Standard(target.Process.Material)` にする（`using Client.Game.InGame.ProductionPlan.Model;` が無ければ足す）。`ProcessSettingsBuilderTest.cs:124` の `settings.EquipmentOwner` は VM の素材の欄なので変えない。

`PlanEdge.From`/`.To` を使うテスト（`ExactMaterialFlowTest.cs:51,92,110`、`ProductionPlanCalculatorTest.cs:62,117,120,121,135,139,146`、`ProductionPlannerTablesTest.cs:102,105,129`）は、素材と比べている箇所を `edge.FromProcess.Material`／`edge.ToProcess.Material` に、`new PlanEdge(...)` の素材引数を `ProcessKey.Standard(素材)`（`ProductionPlannerTablesTest.cs:105` は `edge.ToProcess, edge.FromProcess`）に直す。期待値は変えない（通常工程だけの計画では意味が同じ）。`using Client.Ui.State.ProductionPlanner.Calculation;` が無いファイルには足す。

Run: `git grep -n -e "\.From\b" -e "\.To\b" -- moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner moorestech_client/Assets/Scripts/Client.Tests/Ui`
Expected: `PlanEdge` の旧名（`edge.From`・`edge.To` など）を使う行が、テストでは 0 件（`ProcessModifiers.From(` など `PlanEdge` 以外の `From` は対象外）。`ViewModel` 側の残りは Step 14〜17 で直し、Step 18 でまとめてコンパイルする。

- [x] **Step 12: v8 の実マスタで再生を確かめるテストを書く**

`Calculation/V8/ProductionPlanV8RegenerationTest.cs`（`[Explicit]`。`ProductionPlanV8ConvergenceTest` と同じ準備）:

```csharp
using System;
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
    /// v8 実マスタ全解放で、ゼオライト・銅板・金属シリコンの使用済み品が再生に回り新規が 0 になることを確かめる
    /// With the real v8 master fully unlocked, checks spent zeolite, copper plate and metal silicon inputs go to regeneration and new production is 0
    /// </summary>
    [Explicit("v8 の実マスタを読む確認。MOORES_PP_V8_SERVER_DIR を設定して手で流す")]
    public class ProductionPlanV8RegenerationTest
    {
        private const string ServerDirVariable = "MOORES_PP_V8_SERVER_DIR";
        private static readonly MaterialKey OxygenTank = MaterialKey.Item(Guid.Parse("019e06db-bdad-745a-af33-fc1a063a2c5c"));
        private static readonly MaterialKey Zeolite = MaterialKey.Item(Guid.Parse("019e06dc-7e71-755a-b346-7a6d8089d28b"));
        private static readonly MaterialKey GrapheneSheet = MaterialKey.Item(Guid.Parse("01a16297-4724-73b9-82c3-2e77120be77d"));
        private static readonly MaterialKey CopperPlate = MaterialKey.Item(Guid.Parse("019e0a92-1907-707a-8625-630d86a076ee"));
        private static readonly Guid ZeoliteCoalRegen = Guid.Parse("019e071b-b53c-747b-af55-da721506c90f");
        private static readonly Guid CopperRegen = Guid.Parse("01a167e9-21ee-7339-b7b6-351ad1775730");
        private static readonly MaterialKey SiliconDieLv1 = MaterialKey.Item(Guid.Parse("019e3c26-9808-765d-ace7-ea1845a7e072"));
        private static readonly MaterialKey MetalSilicon = MaterialKey.Item(Guid.Parse("019e3c14-9157-75df-be7c-ed1e41ad212a"));
        private static readonly MaterialKey FailedWafer = MaterialKey.Item(Guid.Parse("019e3ec7-f417-751f-9d89-2490baa12a36"));
        private static readonly MaterialKey FailedDie = MaterialKey.Item(Guid.Parse("019e3ec8-189d-7391-8ea2-45e69b3c21bb"));
        private static readonly Guid FailedWaferRegen = Guid.Parse("01a17349-9327-763a-9219-5a24a98c75fe");
        private static readonly Guid FailedDieRegen = Guid.Parse("01a17349-9327-763a-9219-5a25906aa6ff");

        [TearDown]
        public void RestoreTestMaster()
        {
            // 後続のテストが forUnitTest のマスタを前提にするので戻す
            // Later tests assume the forUnitTest master, so restore it
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
        }

        [Test]
        public void v8のゼオライトと銅板は使用済みを再生に回す()
        {
            var catalog = LoadV8Catalog();

            // 酸素タンク毎分 6: 使用済みゼオライト 12 個を石炭版の再生（15 秒 5 個）で 2.4 回。木炭版の再生レシピもあるが再生工程は 1 つ（ADR 追補）
            // Oxygen tank 6/min: 12 spent zeolite through the coal regen (5 per 15 s) at 2.4 crafts; the charcoal regen exists too but only one process runs (ADR addendum)
            var oxygen = ProductionPlanCalculator.Calculate(catalog, Plan(OxygenTank, 6));
            Assert.AreEqual(DemandSolveStatus.Converged, oxygen.Status);
            var zeoliteRegen = oxygen.Processes.Single(p => p.IsRegeneration && p.Key.Material.Equals(Zeolite));
            Assert.AreEqual(ProcessKey.Regeneration(Zeolite, ZeoliteCoalRegen), zeoliteRegen.Key);
            Assert.AreEqual(12d, zeoliteRegen.ProducedPerMinute, 1e-9);
            Assert.IsTrue(oxygen.TryGetProcess(Zeolite, out var newZeolite));
            Assert.AreEqual(0d, newZeolite.ProducedPerMinute, 1e-9);

            // グラフェン毎分 10: 使用済み銅板 10 枚を電気炉 3 秒の再生で 10 回
            // Graphene 10/min: 10 spent copper plates through the 3 s electric-furnace regen at 10 crafts
            var graphene = ProductionPlanCalculator.Calculate(catalog, Plan(GrapheneSheet, 10));
            Assert.AreEqual(DemandSolveStatus.Converged, graphene.Status);
            var copperRegen = graphene.Processes.Single(p => p.IsRegeneration && p.Key.Material.Equals(CopperPlate));
            Assert.AreEqual(ProcessKey.Regeneration(CopperPlate, CopperRegen), copperRegen.Key);
            Assert.AreEqual(10d, copperRegen.ProducedPerMinute, 1e-9);
            Assert.AreEqual(10d * 61d / 1200d, copperRegen.MachineCount, 1e-9);
        }

        [Test]
        public void v8のシリコンは失敗ウェハの再生だけで足り失敗ダイは全部余る()
        {
            var catalog = LoadV8Catalog();

            // シリコンダイLv1 毎分 300: 完成パターンウェハ 1 枚を切る。金属シリコンの需要 10、失敗ウェハは露光 3 段で 3 枚、失敗ダイは 300 個
            // Silicon die Lv1 300/min: cut one finished pattern wafer; metal silicon demand 10, three exposure steps give 3 failed wafers, and 300 failed dies
            var result = ProductionPlanCalculator.Calculate(catalog, Plan(SiliconDieLv1, 300));
            Assert.AreEqual(DemandSolveStatus.Converged, result.Status);

            // 候補順で先の失敗ウェハ（1 枚→5 個、4 秒）が 2 回で需要 10 を満たし、失敗ダイ（60 個→1 個）は回らない
            // The failed wafer regen comes first (1 -> 5, 4 s) and covers the 10 in 2 crafts, so the failed die regen (60 -> 1) never runs
            Assert.IsTrue(result.TryGetProcess(ProcessKey.Regeneration(MetalSilicon, FailedWaferRegen), out var waferRegen));
            Assert.AreEqual(10d, waferRegen.ProducedPerMinute, 1e-9);
            Assert.AreEqual(2d * 81d / 1200d, waferRegen.MachineCount, 1e-9);
            Assert.IsFalse(result.TryGetProcess(ProcessKey.Regeneration(MetalSilicon, FailedDieRegen), out _), "需要が残らないので失敗ダイの再生工程は出ない");
            Assert.IsTrue(result.TryGetProcess(MetalSilicon, out var newSilicon));
            Assert.AreEqual(0d, newSilicon.ProducedPerMinute, 1e-9);

            // 余りは失敗ウェハ 1 枚と失敗ダイ 300 個
            // Leftovers: 1 failed wafer and all 300 failed dies
            Assert.IsTrue(result.TryGetProcess(FailedWafer, out var wafer));
            Assert.AreEqual(1d, wafer.SurplusPerMinute, 1e-9);
            Assert.IsTrue(result.TryGetProcess(FailedDie, out var die));
            Assert.AreEqual(300d, die.SurplusPerMinute, 1e-9);
        }

        private static ProductionCatalog LoadV8Catalog()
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
            return ProductionCatalogFromMaster.Build(unlock, 1, new FixedCraftCapLookup(), new Client.Tests.Ui.State.ItemMove.FixedMaxStackLookup(64));
        }

        private static ProductionPlanSnapshot Plan(MaterialKey target, double perMinute)
            => new(Guid.NewGuid(), "v8", new[] { new PlanTarget(target.Guid, perMinute) }, AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());
    }
}
```

- [x] **Step 13: VM のテストを書く**

`RegenerationViewModelTest.cs`:

```csharp
using System;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Client.Ui.State.ProductionPlanner.ViewModel.Graph;
using Client.Ui.State.ProductionPlanner.ViewModel.Tables;
using NUnit.Framework;
using UnityEngine;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;
using static Client.Tests.Ui.State.ProductionPlanner.Calculation.Regeneration.RegenerationCatalogFixture;

namespace Client.Tests.Ui.State.ProductionPlanner.ViewModel
{
    /// <summary>
    /// 再生工程がグラフ・合算一覧・ツリーに通常工程と別の箱・行で出ることを確かめる
    /// Verifies regeneration processes appear as boxes and rows separate from the standard process in the graph, merged list and tree
    /// </summary>
    public class RegenerationViewModelTest
    {
        [Test]
        public void グラフに再生の箱が素材の左に別キーで出て素材の箱の毎分は再生分を含む()
        {
            var graph = PlanGraphBuilder.Build(Context(true, Array.Empty<PlanNodePosition>()));

            var regen = graph.Nodes.Single(n => n.IsRegeneration);
            var standard = graph.Nodes.Single(n => n.ProcessKey.Equals(ProcessKey.Standard(Zeolite)));
            Assert.AreEqual(Zeolite.ToNodeKey(), standard.Key, "通常工程のキーは素材のキーのまま");
            Assert.AreNotEqual(standard.Key, regen.Key);
            Assert.Less(regen.TreePosition.x, standard.TreePosition.x, "再生工程は素材の左（入力と同じ向き）");
            Assert.AreEqual(12d, standard.RegeneratedPerMinute, 1e-9);
            Assert.AreEqual(12d, standard.AvailablePerMinute, 1e-9, "作った 0 ＋副産物 0 ＋再生 12");
            Assert.AreEqual(0d, regen.RegeneratedPerMinute, 1e-9);
            Assert.AreEqual(12d, regen.AvailablePerMinute, 1e-9);
            Assert.IsTrue(standard.IsSelected);
            Assert.IsFalse(regen.IsSelected, "素材を選んでも再生の箱は強調しない");
            CollectionAssert.Contains(standard.PreviousKeys, regen.Key);
            Assert.IsTrue(graph.Edges.Any(e => e.FromKey == regen.Key && e.ToKey == standard.Key));
        }

        [Test]
        public void 保存済みの位置は通常工程にも再生工程にも当たる()
        {
            // 裁定 2026-12-04「設定と位置を持たせる」。通常と再生の位置は工程キーで分かれる
            // Ruling 2026-12-04: both keep positions, separated by process key
            var standardSaved = new Vector2(900f, 900f);
            var regenSaved = new Vector2(-700f, 300f);
            var regenKey = ProcessKey.Regeneration(Zeolite, ZeoliteRegenRecipe);
            var graph = PlanGraphBuilder.Build(Context(false, new[] { new PlanNodePosition(ProcessKey.Standard(Zeolite), standardSaved), new PlanNodePosition(regenKey, regenSaved) }));

            Assert.AreEqual(standardSaved, graph.Nodes.Single(n => n.ProcessKey.Equals(ProcessKey.Standard(Zeolite))).TreePosition);
            Assert.AreEqual(regenSaved, graph.Nodes.Single(n => n.ProcessKey.Equals(regenKey)).TreePosition);
        }

        [Test]
        public void 合算一覧とツリーに再生の行が出る()
        {
            var context = Context(false, Array.Empty<PlanNodePosition>());

            var merged = MergedListRowsBuilder.Build(context.Result);
            Assert.AreEqual(12d, merged.Single(r => r.Process.IsRegeneration).Process.ProducedPerMinute, 1e-9);
            Assert.AreEqual(12d, merged.Single(r => !r.Process.IsRegeneration && r.Material.Equals(Zeolite)).RegeneratedPerMinute, 1e-9);
            Assert.AreEqual(12d, merged.Single(r => !r.Process.IsRegeneration && r.Material.Equals(Zeolite)).AvailablePerMinute, 1e-9);

            var tree = PlanTreeBuilder.Build(context.Result, context.Plan.Targets, out var truncated).ToList();
            Assert.IsFalse(truncated);
            var regenRow = tree.Single(r => r.IsRegeneration);
            var parent = tree[tree.IndexOf(regenRow) - 1];
            Assert.AreEqual(Zeolite, parent.Material, "再生の行はゼオライトの行の子");
            Assert.AreEqual(parent.Depth + 1, regenRow.Depth);
            Assert.AreEqual(12d, regenRow.PerMinute, 1e-9);
            Assert.AreEqual(2.4d * 301d / 1200d, regenRow.MachineCount, 1e-9);
            Assert.IsFalse(regenRow.IsByproductSource, "再生の行は副産物の供給元と書かない");
            Assert.IsTrue(tree.Any(r => r.Material.Equals(SpentZeolite) && r.Depth == regenRow.Depth + 1 && r.IsCycle), "使用済みは酸素の副産物へ戻る循環で止まる");
        }

        private static PlanContext Context(bool selectZeolite, PlanNodePosition[] positions)
        {
            var catalog = ZeoliteLine();
            var plan = new ProductionPlanSnapshot(Guid.Parse("00000000-0000-0000-0000-00000000d101"), "zeolite", new[] { Target(OxygenTank, 6) }, AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), positions);
            return new PlanContext(plan, ProductionPlanCalculator.Calculate(catalog, plan), catalog, selectZeolite, Zeolite, false);
        }
    }
}
```

- [x] **Step 14: 副産物と再生の受け取りを工程キーで数える**

`ProductionByproductFlow.cs` を次に置き換える:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel
{
    internal sealed class ProductionByproductFlow
    {
        private readonly ILookup<ProcessKey, PlanEdge> _byproductsByRecipient;
        private readonly ILookup<ProcessKey, PlanEdge> _regenerationByRecipient;

        public ProductionByproductFlow(ProductionPlanResult result)
        {
            _byproductsByRecipient = result.Edges.Where(edge => edge.Kind == PlanEdgeKind.Byproduct).ToLookup(edge => edge.ToProcess);
            _regenerationByRecipient = result.Edges.Where(edge => edge.Kind == PlanEdgeKind.Regeneration).ToLookup(edge => edge.ToProcess);
        }

        // 素材の供給元の矢印（副産物と再生）
        // Supplier arrows into a material (by-products and regeneration)
        public IEnumerable<PlanEdge> SuppliesTo(ProcessKey recipient) => _byproductsByRecipient[recipient].Concat(_regenerationByRecipient[recipient]);

        public double ReceivedPerMinute(ProcessResult process)
        {
            // 矢印は副産物の全産出を持つ。受取は需要を満たした分だけ
            // Edges report gross by-product output; receipts cover demand only
            return Math.Min(process.DemandPerMinute, _byproductsByRecipient[process.Key].Sum(edge => edge.PerMinute));
        }

        // 再生は不足分を上限に割り当て済みなので、矢印の量がそのまま受け取った量
        // Regeneration is already capped by the shortfall, so the arrow amount is what was received
        public double RegeneratedPerMinute(ProcessResult process) => _regenerationByRecipient[process.Key].Sum(edge => edge.PerMinute);

        // 箱と合算一覧の毎分（作った量＋受け取った副産物＋再生で戻った量）の足し算はここだけ
        // The per-minute on boxes and merged rows (produced + received by-products + regenerated) is summed only here
        public double AvailablePerMinute(ProcessResult process) => process.ProducedPerMinute + ReceivedPerMinute(process) + RegeneratedPerMinute(process);
    }
}
```

- [x] **Step 15: グラフの VM と自動配置を工程キーにする**

`PlanGraphViewModel.cs` の `PlanGraphNodeViewModel` を次にする（辺・グラフの型は変えない）:

```csharp
    public sealed class PlanGraphNodeViewModel
    {
        public MaterialKey Material => Result.Process.Material;
        public ProcessKey ProcessKey => Result.Key;
        public bool IsRegeneration => Result.IsRegeneration;
        public ProcessResult Result { get; }
        public double ReceivedByproductPerMinute { get; }
        public double RegeneratedPerMinute { get; }
        public double AvailablePerMinute { get; }
        public Vector2 TreePosition { get; }
        public IReadOnlyList<string> PreviousKeys { get; }
        public bool IsSelected { get; }
        public string Key => Result.Key.ToNodeKey();

        internal PlanGraphNodeViewModel(ProcessResult result, Vector2 treePosition, IReadOnlyList<string> previousKeys, bool isSelected, double receivedByproductPerMinute, double regeneratedPerMinute, double availablePerMinute)
        {
            Result = result;
            TreePosition = treePosition;
            PreviousKeys = previousKeys;
            IsSelected = isSelected;
            ReceivedByproductPerMinute = receivedByproductPerMinute;
            RegeneratedPerMinute = regeneratedPerMinute;
            AvailablePerMinute = availablePerMinute;
        }
    }
```

`PlanGraphBuilder.cs` を次に置き換える:

```csharp
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Graph
{
    /// <summary>
    /// 計算結果から箱と矢印を生成／移動済みの箱は保存位置を使用
    /// Build nodes and edges from the result / Keep saved positions for moved nodes
    /// </summary>
    public static class PlanGraphBuilder
    {
        public static MaterialKey? SelectedMaterial(PlanContext context) =>
            context.TryGetSelectedProcess(out var material) ? material : null;

        public static IReadOnlyDictionary<ProcessKey, UnityEngine.Vector2> Positions(PlanContext context) =>
            PlanGraphAutoLayout.Layout(context.Result, context.Plan.Targets, context.Plan.NodePositions);

        public static PlanGraphViewModel Build(PlanContext context)
        {
            var result = context.Result;
            var positions = Positions(context);
            var selected = SelectedMaterial(context);

            // 前段キーは流入辺の始点
            // Use incoming edge sources as predecessor keys.
            var byproducts = new ProductionByproductFlow(result);
            var incoming = result.Edges.ToLookup(edge => edge.ToProcess, edge => edge.FromProcess.ToNodeKey());
            var nodes = new List<PlanGraphNodeViewModel>();
            foreach (var process in result.Processes)
            {
                // 選択は Task 6 で工程キーにする。ここでは素材の選択を通常工程に当てる
                // Selection becomes a process key in Task 6; here the material selection highlights the standard process
                var key = process.Key;
                var previous = incoming[key].Distinct().ToList();
                var isSelected = selected.HasValue && key.Equals(ProcessKey.Standard(selected.Value));
                nodes.Add(new PlanGraphNodeViewModel(process, positions[key], previous, isSelected, byproducts.ReceivedPerMinute(process), byproducts.RegeneratedPerMinute(process), byproducts.AvailablePerMinute(process)));
            }
            var edges = result.Edges.Select(e => new PlanGraphEdgeViewModel(e.FromProcess.ToNodeKey(), e.ToProcess.ToNodeKey(), e.PerMinute, e.Belt)).ToList();
            return new PlanGraphViewModel(nodes, edges, result.Status);
        }
    }
}
```

`PlanGraphAutoLayout.cs` を次に置き換える:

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
    /// 原料を左、目標を右に配置／同じ列は上から並べる
    /// Place raw materials on the left and targets on the right / Stack each column from the top
    /// </summary>
    public static class PlanGraphAutoLayout
    {
        public const float ColumnWidth = 280f;
        private const float RowHeight = 150f;

        internal static IReadOnlyDictionary<ProcessKey, Vector2> Layout(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets, IReadOnlyList<PlanNodePosition> saved)
        {
            // 依存グラフの強連結成分を同じ列に畳み、循環を跨ぐ辺だけで深さを求める
            // Collapse strongly connected components to a single column before applying inter-component constraints.
            var keys = result.Processes.Select(p => p.Key).ToList();
            var upstream = keys.ToDictionary(k => k, _ => new List<ProcessKey>());
            var downstream = keys.ToDictionary(k => k, _ => new List<ProcessKey>());
            foreach (var edge in result.Edges)
            {
                if (!upstream.ContainsKey(edge.FromProcess) || !upstream.ContainsKey(edge.ToProcess))
                    throw new InvalidOperationException($"Missing production process on edge {edge.FromProcess} → {edge.ToProcess}");
                var (left, right) = FlowsRight(edge) ? (edge.FromProcess, edge.ToProcess) : (edge.ToProcess, edge.FromProcess);
                upstream[right].Add(left);
                downstream[left].Add(right);
            }
            var visited = new HashSet<ProcessKey>();
            var finish = new List<ProcessKey>();
            foreach (var key in keys) Visit(key);
            var component = new Dictionary<ProcessKey, int>();
            var count = 0;
            for (var i = finish.Count - 1; 0 <= i; i--)
                if (!component.ContainsKey(finish[i])) Assign(finish[i], count++);

            var depth = new int[count];
            var targetGroups = new HashSet<int>(targets.Select(t => component[ProcessKey.Standard(MaterialKey.Item(t.ItemGuid))]));
            for (var pass = 0; pass < count; pass++)
            {
                var changed = false;
                foreach (var edge in result.Edges)
                {
                    var input = FlowsRight(edge);
                    var (left, right) = input ? (component[edge.FromProcess], component[edge.ToProcess]) : (component[edge.ToProcess], component[edge.FromProcess]);
                    var wanted = depth[right] + (input ? 1 : -1);
                    if (left == right || targetGroups.Contains(left) || wanted <= depth[left]) continue;
                    depth[left] = wanted;
                    changed = true;
                }
                if (!changed) break;
            }

            // 保存位置は通常・再生のどちらの工程にもそのまま当てる。残りは列ごとに見つかった順で上から置く（Y 上向きなので下へ行くほど負）
            // Saved positions apply to standard and regeneration processes alike; the rest go top-down per column in discovery order (Y up, so lower rows are negative)
            var positions = saved.Where(node => component.ContainsKey(node.Process)).ToDictionary(node => node.Process, node => node.Position);
            var reserved = positions.Values.ToArray();
            foreach (var column in keys.GroupBy(k => depth[component[k]]))
            {
                var row = 0;
                foreach (var key in column)
                {
                    if (positions.ContainsKey(key)) continue;
                    Vector2 candidate;
                    do candidate = new Vector2(-column.Key * ColumnWidth, -row++ * RowHeight);
                    while (reserved.Any(point => Mathf.Abs(point.x - candidate.x) < ColumnWidth && Mathf.Abs(point.y - candidate.y) < RowHeight));
                    positions.Add(key, candidate);
                }
            }
            return positions;

            #region Internal

            // 入力と再生は出どころが左、副産物は作る側が左
            // Inputs and regeneration put the source on the left; by-products put the producer on the left
            static bool FlowsRight(PlanEdge edge) => edge.Kind != PlanEdgeKind.Byproduct;

            void Visit(ProcessKey key)
            {
                if (!visited.Add(key)) return;
                foreach (var next in upstream[key]) Visit(next);
                finish.Add(key);
            }

            void Assign(ProcessKey key, int id)
            {
                if (!component.TryAdd(key, id)) return;
                foreach (var next in downstream[key]) Assign(next, id);
            }

            #endregion
        }
    }
}
```

- [x] **Step 16: ツリーと合算一覧・モジュールの引き継ぎを工程キーにする**

`PlanTreeRow.cs` の `IsByproductSource` の下に足す:

```csharp
        public bool IsRegeneration => Process.IsRegeneration;
```

`MergedListRow.cs` を次にする:

```csharp
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Tables
{
    public sealed class MergedListRow
    {
        public ProcessResult Process { get; }
        public double ReceivedByproductPerMinute { get; }
        public double RegeneratedPerMinute { get; }
        public double AvailablePerMinute { get; }
        public MaterialKey Material => Process.Process.Material;

        internal MergedListRow(ProcessResult process, double receivedByproductPerMinute, double regeneratedPerMinute, double availablePerMinute)
        {
            Process = process;
            ReceivedByproductPerMinute = receivedByproductPerMinute;
            RegeneratedPerMinute = regeneratedPerMinute;
            AvailablePerMinute = availablePerMinute;
        }
    }
}
```

`MergedListRowsBuilder.cs:19` を `.Select(p => new MergedListRow(p, byproducts.ReceivedPerMinute(p), byproducts.RegeneratedPerMinute(p), byproducts.AvailablePerMinute(p))).ToList();` にする。

`PlanTreeBuilder.cs` の `Build` メソッド（18〜128 行目。`OutputUnits` 以下の private static は変えない）を次に置き換える:

```csharp
        public static IReadOnlyList<PlanTreeRow> Build(ProductionPlanResult result, IReadOnlyList<PlanTarget> targets, out bool truncated)
        {
            var rows = new List<PlanTreeRow>();
            var path = new HashSet<ProcessKey>();
            var processes = result.Processes.ToDictionary(p => p.Key);
            var inputsByConsumer = result.Edges.Where(edge => edge.Kind == PlanEdgeKind.Input).ToLookup(edge => edge.ToProcess);
            var byproducts = new ProductionByproductFlow(result);
            var atLimit = false;
            for (var i = 0; i < targets.Count && !atLimit; i++)
            {
                AddRow(ProcessKey.Standard(MaterialKey.Item(targets[i].ItemGuid)), Ratio.FromDouble(targets[i].PerMinute), null, false, Array.Empty<bool>(), i < targets.Count - 1);
            }
            truncated = atLimit;
            return rows;

            #region Internal

            void AddRow(ProcessKey key, Ratio perMinute, MaterialKey? suppliedMaterial, bool isRecycled, IReadOnlyList<bool> ancestorHasNext, bool hasNext)
            {
                // 上限に達した後で次の行があれば、末尾の案内を表示する
                // Report truncation to the view only if there is a row past the limit.
                if (rows.Count == MaxRows)
                {
                    atLimit = true;
                    return;
                }

                var process = processes[key];
                var material = key.Material;
                // 自工程の出力から再投入する分は、別の供給設備を使わない
                // Internally recycled output doesn't require additional supply equipment.
                if (isRecycled)
                {
                    rows.Add(new PlanTreeRow(ancestorHasNext, hasNext, process, perMinute.Runs, 0d, true, false, true));
                    return;
                }

                // 計算結果の丸め前の流量で、副産物・再生と直接生産の取り分を求める
                // Allocate by-products, regeneration and direct production using the solver's unrounded flows.
                var primaryRecycled = RecycledFlow(key, material, process.ExactProducedPerMinute);
                var netOutput = Positive(process.ExactProducedPerMinute - primaryRecycled);
                var supplies = byproducts.SuppliesTo(key).Select(edge =>
                {
                    var produced = edge.ExactPerMinute;
                    var recycled = RecycledFlow(edge.FromProcess, material, produced);
                    return (from: edge.FromProcess, recycled, available: Positive(produced - recycled));
                }).ToArray();
                var externalDemand = Positive(process.ExactDemandPerMinute - primaryRecycled
                    - supplies.Aggregate(default(Ratio), (total, supply) => total + supply.recycled));
                var available = supplies.Aggregate(default(Ratio), (total, supply) => total + supply.available);
                var direct = Minimum(netOutput, Positive(externalDemand - available));
                var branchDemand = Minimum(perMinute, externalDemand);
                var branchDirect = suppliedMaterial.HasValue ? perMinute : Portion(branchDemand, direct, externalDemand);
                var byproductAmount = suppliedMaterial.HasValue ? default : Portion(branchDemand, Minimum(externalDemand, available), externalDemand);
                var suppliers = supplies.Where(supply => byproductAmount.Sign > 0 && supply.available.Sign > 0).ToArray();

                // 画面用に丸めるのは行を作る時だけ。子には換算前の比を保って渡す
                // Round for display at the row boundary only; keep the exact conversion in each child branch.
                var output = suppliedMaterial ?? material;
                var recipe = process.Process as RecipeProcess;
                var units = recipe == null ? Ratio.FromDouble(1d) : OutputUnits(process, recipe, output) - Ratio.FromDouble(recipe.Recipe.InputPerCraft(output));
                var hasDirectShare = branchDirect.Sign > 0 && units.Sign > 0;
                var isCycle = path.Contains(key) || (!hasDirectShare && suppliers.Length > 0 && suppliers.All(supply => path.Contains(supply.from)));
                var count = hasDirectShare ? MachineCount(process, branchDirect, units) : 0d;
                var displayed = suppliedMaterial.HasValue ? Portion(branchDirect, OutputUnits(process, recipe, material), units) : perMinute;
                // 再生工程は供給元でも「副産物の供給元」とは書かない（札は「再生」）
                // A regeneration supplier is not labelled as a by-product source (its badge says "Recycled")
                rows.Add(new PlanTreeRow(ancestorHasNext, hasNext, process, displayed.Runs, count, isCycle, suppliedMaterial.HasValue && !process.IsRegeneration, false));
                // silent-ok: 循環を見つけた枝はここで終える / プレイヤーに該当行の循環表示が出る
                if (isCycle) return;

                path.Add(key);
                var inputs = hasDirectShare && recipe != null ? InputBranches(process, recipe) : new List<(MaterialKey material, Ratio units, bool recycled)>();
                var childAncestors = ancestorHasNext.Append(hasNext).ToArray();
                for (var i = 0; i < suppliers.Length && !atLimit; i++)
                {
                    var amount = Portion(byproductAmount, suppliers[i].available, available);
                    AddRow(suppliers[i].from, amount, material, false, childAncestors, i < suppliers.Length - 1 || inputs.Count > 0);
                }
                for (var i = 0; i < inputs.Count && !atLimit; i++)
                {
                    var input = inputs[i];
                    AddRow(ProcessKey.Standard(input.material), Portion(branchDirect, input.units, units), null, input.recycled, childAncestors, i < inputs.Count - 1);
                }
                path.Remove(key);
            }

            Ratio RecycledFlow(ProcessKey producer, MaterialKey material, Ratio output)
            {
                var input = inputsByConsumer[producer].Where(edge => edge.FromProcess.Material.Equals(material))
                    .Aggregate(default(Ratio), (total, edge) => total + edge.ExactPerMinute);
                return Minimum(input, output);
            }

            List<(MaterialKey material, Ratio units, bool recycled)> InputBranches(ProcessResult process, RecipeProcess recipe)
            {
                var branches = new List<(MaterialKey, Ratio, bool)>();
                foreach (var edge in inputsByConsumer[process.Key])
                {
                    // 部分的に再投入できる場合は、外部に要求する不足分の枝を残す
                    // Preserve a separate external branch for any shortfall after internal recycling.
                    var inputMaterial = edge.FromProcess.Material;
                    var input = Ratio.FromDouble(recipe.Recipe.InputPerCraft(inputMaterial));
                    var reused = Minimum(input, OutputUnits(process, recipe, inputMaterial));
                    if (reused.Sign > 0) branches.Add((inputMaterial, reused, true));
                    if (reused.Sign == 0 || input.CompareTo(reused) > 0) branches.Add((inputMaterial, input - reused, false));
                }
                return branches;
            }

            #endregion
        }
```

`ProductionPlanMachineEdit.cs`（`EquipmentOwner` の 7 か所。ここで扱う工程はすべて通常工程なので、持ち主は `ModuleOwner.Material` で素材に戻す。`ProcessKey` と `MaterialKey` を `Equals` で比べない）:
- `Apply` の `var originalOwner = current.EquipmentOwner;` → `var originalOwner = current.ModuleOwner.Material;`
- `Apply` の `if (!resolution.TryGetProcess(material, out var chosen) || chosen.EquipmentOwner.Equals(material))` → `if (!resolution.TryGetProcess(material, out var chosen) || chosen.ModuleOwner.Equals(ProcessKey.Standard(material)))`
- `Apply` の `var newOwner = chosen.EquipmentOwner;` → `var newOwner = chosen.ModuleOwner.Material;`
- `TransferRecipeModules`（private 版）の `owners` と `foreach` を次にし、両方が使う「引き継ぎの対象の行か」の判定をメソッド末尾の `#region Internal` のローカル関数 `IsCarrier` 1 つにする（`#region Internal` が無ければ足す）:

```csharp
            var owners = previous.Processes.Where(IsCarrier).ToDictionary(row => ((RecipeProcess)row.Process).Recipe, row => row.ModuleOwner.Material);
            foreach (var row in resolution.Processes)
            {
                if (!IsCarrier(row) || !owners.TryGetValue(((RecipeProcess)row.Process).Recipe, out var owner) || owner.Equals(row.ModuleOwner.Material)) continue;
                var recipe = (RecipeProcess)row.Process;
                edited = FitOwner(edited, row.ModuleOwner.Material, recipe, before.GetProcessSetting(owner).ModuleItemGuids, catalog);
                // 選び直した素材が別の機械を動かす場合は、その機械向けの装着を残す
                // Retain modules fitted to a different machine chosen for the previous material.
                if (resolution.TryGetProcess(owner, out var other) && other.ModuleOwner.Equals(ProcessKey.Standard(owner)) &&
                    ProcessMachineMath.TryGetMachine(other.Process, out _)) continue;
```

```csharp
            // 動いている通常のレシピ工程だけが引き継ぎの対象。再生工程は自分のキーでモジュールを持ち、作り方の付け替えでは引き継がない（同じレシピが通常工程にも出ると重複キーになるため外す）
            // Only running standard recipe processes carry modules; regeneration keeps its own key and is not carried over (a shared recipe would duplicate a key)
            static bool IsCarrier(ProcessResult row) => !row.IsRegeneration && row.Process is RecipeProcess && 0d < row.MachineCount;
```

（`foreach` の残りの行は変えない。`using Client.Game.InGame.ProductionPlan.Model;` は既にある。）

`ProductionPlanEdits.cs` の `CycleModuleEdit.Apply` の `var owner = process.EquipmentOwner;` 以下の 3 行を次にする（通常・再生のどちらの持ち主でも同じ道で読み書きする。引数は Task 6 で工程キーにする）:

```csharp
            var owner = process.ModuleOwner;
            var modules = ModuleSlotCycle.Next(plan.ModulesOf(owner), _index, slots, machine.AllowQualityModule, catalog.Modules);
            return ProductionPlanEditing.SetModules(plan, owner, modules);
```

`ProcessSettingsBuilder.cs`（3 か所）:
- `var modules = context.Plan.GetProcessSetting(current.EquipmentOwner).ModuleItemGuids;` → `var modules = context.Plan.ModulesOf(current.ModuleOwner);`
- `new ProcessSettingsViewModel(material, current.EquipmentOwner, …)` → `new ProcessSettingsViewModel(material, current.ModuleOwner.Material, …)`
- `Preview` の `preview.GetProcessSetting(output.EquipmentOwner).ModuleItemGuids` → `preview.ModulesOf(output.ModuleOwner)`

Run: `git grep -n "EquipmentOwner" -- moorestech_client/Assets/Scripts`
Expected: `ProcessSettingsViewModel`（VM の素材の欄）と `ProcessSettingsBuilderTest.cs:124` だけ。

- [x] **Step 17: グラフの画面の型を追従させる**

`PlanGraphTabView.cs` の `UpdateRetainedNodes` の選択と位置を工程キーにする（再生の箱の押下の扱いは Task 6）:

```csharp
                node.Card.EnableInClassList("plan-node-card--selected", selected.HasValue && model.ProcessKey.Equals(ProcessKey.Standard(selected.Value)));
```

```csharp
                var position = positions[model.ProcessKey];
```

（`using Client.Ui.State.ProductionPlanner.Calculation;` が無ければ足す。）

`ProductionPlannerViewModelFactory.cs` の `HasSameInputs`:
- 2 行目の件数の比較に `|| plan.RegenerationSettings.Count != previous.RegenerationSettings.Count` を足す。
- 最後の `return true;` の直前に足す:

```csharp
            // 再生の設定（モジュール）も計算の入力。替えたら計算し直す
            // Regeneration settings (modules) are calculation inputs too; recalculate when they change
            for (var i = 0; i < plan.RegenerationSettings.Count; i++)
            {
                var current = plan.RegenerationSettings[i];
                var old = previous.RegenerationSettings[i];
                if (!current.Key.Equals(old.Key) || !current.ModuleItemGuids.SequenceEqual(old.ModuleItemGuids)) return false;
            }
```

（箱の位置は計算に効かないので比べない。既存どおり。）

- [x] **Step 18: コンパイルし、生産計画のテストを全部通す**

Run: `uloop compile --project-path ./moorestech_client`
Expected: ErrorCount 0。残るエラーが `From`/`To`・`EdgesTo`・`Positions` の旧い使い方なら、このタスクの規則（素材と比べる箇所は `.Material`、工程を指す箇所は `ProcessKey`）で直す。

Run: `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^(?!.*\.Calculation\.V8).*(ProductionPlan|PlanGraph|PlanTree|MergedList|RawMaterial|ProcessResolver|DemandSolver|ExactMaterialFlow|ProductionBalance|ProcessSettings|ModuleSlot|TargetPicker|Regeneration|ProductionNumberText)"`
Expected: PASS（`[Explicit]` の V8 は除く）。既存テストで期待値が変わる件は無い見込み（planning 時に、使用済み品が出て再生候補がある形を列挙して確かめた: `RegenCycle` を通る既存件は目標がインゴットで使用済み品が出ない／`TankCycle` は満タンが循環レシピの代用なので再生しない／`WetSmeltWithSlag`・`Splitter`・`ProductionBalanceRegressionTest` の手組みは使用済み品が素材へ戻る道を持たない／`ExactMaterialFlowTest` の大量投入は 1 回目で未収束なので再生しない／自己投入レシピ〈入力に素材自身〉は再生候補から外す）。落ちたら期待値を書き換えず、その形がこの列挙から漏れていた理由を確かめてから直す。

Run（v8 の実マスタ）: `.moorestech-external-revisions.json` の master ピン（今は `9d349f90`）の worktree `/Users/sakastudio/hermes-agent/data/worktrees/moorestech_master/pin-9d349f90` を `MOORES_PP_V8_SERVER_DIR=<その worktree>/server_v8` として Editor に渡して起動し直し（渡し方は `docs/development/macmini/unity-editor.md`）、`uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Calculation\.V8"`
Expected: `ProductionPlanV8RegenerationTest` と `ProductionPlanV8ConvergenceTest`（全品目の未収束 0 件）が PASS。この 2 件は負の需要を通した全品目の確認がここにしか無いので、未実行のままこのタスクを完了にしない。未収束が出たら品目名をメッセージから拾い、`[RegenerationBalance]` の警告が出ているかを `uloop get-logs --project-path ./moorestech_client --log-type Warning` で確かめる。

- [x] **Step 19: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Graph/PlanGraphTabView.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/ProductionPlannerTablesTest.cs
git commit -m "生産計画の計算で、計画内で出る使用済み品を再生工程に回し不足分だけ新規で作る

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

（Unity が作った新規ファイル・フォルダの `.meta` も同じコミットに入れる。`git status --short` で Task 5 の分の未追跡が残っていないことを確かめる。）

### Task 6: 再生工程に「再生」の札を付け、押すとモジュールの設定が開き、動かした位置を保存する

選択・モジュール・箱の移動のコマンドを工程キーにし、再生の箱・行を押すと右の列に「素材名・再生の札・モジュールの枠」だけの設定を出す。グラフの箱を動かすと通常・再生とも工程キーで位置を保存する。毎分の表示は Task 5 の `AvailablePerMinute`（VM の 1 か所）を出すだけにする。

**Files:**
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ProductionPlannerSession.cs:27-28,48,63-74`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionPlannerViewModel.cs:65-87`（`PlanContext`）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionPlannerViewModelFactory.cs:28-35`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Graph/PlanGraphBuilder.cs`（選択）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/IProductionPlannerCommands.cs:19,30,32`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlannerCommands.cs:47-50,74,76`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlanEdits.cs`（`CycleModuleEdit`・`MoveNodeEdit`）
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Side/ProcessSettingsBuilder.cs:24,39`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Side/RegenerationSettingsViewModel.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/Side/RegenerationSettingsBuilder.cs`
- Create: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Side/ProcessModuleSlots.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Side/ProcessSettingsSection.cs:46-130`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Graph/PlanGraphTabView.cs:35,46-66,88-96,136-143`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Graph/PlanNodeCard.cs:44-57`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Graph/PlanGraph.uss`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Tables/MergedListTabView.cs:63-72`
- Modify: `moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner/Tables/PlanTreeTabView.cs:59-73`
- Modify（呼び出しの追従のみ）: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/RecordingProductionPlannerCommands.cs:20,40,42`、`.../Client.Tests/Ui/Screens/ProductionPlanner/PlanGraphTabViewTest.cs:109-110,134-137,151`、`.../Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlannerCommandsTest.cs:129`、`PlanContext` を作る 7 ファイル（`PlanGraphBuilderTest`・`TargetPickerRowsBuilderTest`・`ProductionPlanCalculatorTest`・`ProductionPlanModuleTest`・`ProcessSettingsBuilderTest`・`ProductionPlannerTablesTest`・`ProductionPlannerScreenTestKit`）と Task 5 の `RegenerationViewModelTest`
- Modify: `CONTEXT.md`（用語「工程」と新語「再生工程」）
- Create: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/RegenerationGraphTabViewTest.cs`

**Interfaces:**
- Consumes: Task 4 の `ProcessKey`・`RegenerationProcessKey`・`ProductionPlanSnapshot.ModulesOf/TryGetNodePosition(ProcessKey, …)`・`ProductionPlanEditing.SetModules/SetNodePosition(plan, ProcessKey, …)`、Task 5 の `ProcessResult.Key/IsRegeneration/ModuleOwner`・`ProductionPlanResult.TryGetProcess(ProcessKey, …)`・`PlanGraphNodeViewModel.ProcessKey/IsRegeneration/AvailablePerMinute`・`PlanTreeRow.IsRegeneration`・`MergedListRow.AvailablePerMinute`・`RegenerationCatalogFixture`、Task 2 の `LocalizationKeys.Ui.ProductionPlanner.Recycled`
- Produces:
  - `IProductionPlannerCommands.SelectProcess(ProcessKey)`・`CycleModule(ProcessKey, int)`・`MoveNode(ProcessKey, Vector2)`（`ChooseCandidate`・`ChooseAuto`・`SetEndpoint` は通常工程だけなので素材のまま）
  - `ProductionPlannerSession.TryGetSelectedProcessKey(out ProcessKey)`・`PlanContext.TryGetSelectedProcessKey(out ProcessKey)`（旧 `TryGetSelectedProcess` は消す）、`PlanGraphBuilder.SelectedProcess(PlanContext)`（旧 `SelectedMaterial` は消す）
  - `RegenerationSettingsViewModel`・`RegenerationSettingsBuilder.TryBuild(PlanContext, out RegenerationSettingsViewModel)`
  - グラフの再生の箱の名前 `plan-node-<素材キー>/regeneration:<再生レシピの BaseRecipeGuid N形式>`、札のクラス `plan-node-card__recycled`（Task 7 の録画が探す）、右の列の再生の札 `production-planner-process-recycled`

- [x] **Step 1: グラフの L1 テストを書く**

`RegenerationGraphTabViewTest.cs`（実マスタの先頭 3 品目・3 ブロックで、目標が素材を使用済みにし、再生が素材へ戻す形を組む。表示素材の解決に実マスタが要るため。再生の機械は枠 2 にしてモジュールの枠を出す）:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Tests.Ui.Screens.GrabOverlay;
using Client.Tests.Ui.State.ProductionPlanner.Commands;
using Client.Tests.Ui.TestDoubles;
using Client.Ui.Foundation.Input.OsCursor;
using Client.Ui.Foundation.Layers;
using Client.Ui.Foundation.Stage;
using Client.Ui.Screens.ProductionPlanner;
using Client.Ui.Screens.ProductionPlanner.Graph;
using Client.Ui.Screens.ProductionPlanner.Side;
using Client.Ui.State.Modal;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using Client.Ui.State.ProductionPlanner.ViewModel;
using Core.Master;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using Fixture = Client.Tests.Ui.State.ProductionPlanner.Calculation.ProductionCatalogFixture;
using Kit = Client.Tests.Ui.Screens.ProductionPlanner.ProductionPlannerScreenTestKit;

namespace Client.Tests.Ui.Screens.ProductionPlanner
{
    /// <summary>
    /// グラフの再生の箱に「再生」の札が出て、素材の箱の毎分に再生分が入り、再生の箱を押すとモジュールだけの設定が開き、動かすと位置を送ることを確かめる（L1）
    /// Verifies the regeneration box shows the "Recycled" badge, the material box includes it in its rate, tapping it opens module-only settings and dragging sends its position (L1)
    /// </summary>
    public class RegenerationGraphTabViewTest : ScreenTestHost
    {
        private Texture2D _texture;
        private ProductionPlannerSession _session;
        private ProductionPlannerView _view;
        private FakeProductionPlanEditSender _sender;
        private ProductionCatalog _catalog;
        private ProductionPlanSnapshot _plan;
        private MaterialKey _material;
        private RegenerationProcessKey _regenKey;

        [SetUp]
        public void SetUp()
        {
            _texture = new Texture2D(4, 4) { hideFlags = HideFlags.DontSave };
            var materials = new ProductionMaterialPresenter(Kit.LoadMasterAndContent(_texture));
            var cursor = new UiOsCursorRequestStack(new FakeUiOsCursorApplier(), new FakeUiScreenPointer(1f));
            BuildPlan();
            _session = new ProductionPlannerSession();
            _session.SetShown(true);
            _sender = new FakeProductionPlanEditSender();
            var store = new ClientProductionPlanStore();
            store.Apply(new[] { ProductionPlanWireWriter.ToWire(_plan) });
            var list = new ProductionPlannerPlanListCommands(store, _session, _sender, new ModalRequestService(), Toaster);
            var commands = new ProductionPlannerCommands(store, _session, _sender, list, new FixedCatalogLookup(_catalog), Toaster);
            _view = new ProductionPlannerView(commands, materials, cursor);
            _view.AddSection(new PlanGraphTabView(_view.TabContent(ProductionPlannerTab.Graph), commands, materials, cursor));
            _view.AddSection(new ProcessSettingsSection(_view.SideColumn, commands, materials, cursor));
            _view.Render(ViewModel(null));
            _view.SetShown(true);
            UiLayerStack.Build(rootVisualElement).GetLayer(UiLayer.OverlayPanel, UiFamily.Stage).Add(_view);
            simulate.FrameUpdate();
            simulate.FrameUpdate();
        }

        [TearDown]
        public void TearDown()
        {
            UnityEngine.Object.DestroyImmediate(_texture);
        }

        [Test]
        public void 再生の箱に札が出て素材の箱の毎分は再生分を含む()
        {
            var regen = _view.Q($"plan-node-{_regenKey.ToNodeKey()}");
            Assert.IsNotNull(regen);
            Assert.IsNotNull(regen.Q<Label>(className: "plan-node-card__recycled"));
            var standard = _view.Q($"plan-node-{_material.ToNodeKey()}");
            Assert.IsNull(standard.Q<Label>(className: "plan-node-card__recycled"));
            var rates = standard.Query<Label>(className: "plan-node-card__per-minute").ToList().Select(l => l.text).ToList();
            Assert.IsTrue(rates.Any(t => t.EndsWith("60/min")), "掘る 0 ＋ 再生 60（前例: ProductionPlannerTablesTest の EndsWith）");
        }

        [Test]
        public void 再生の箱を押すとモジュールだけの設定が開く()
        {
            var center = _view.Q($"plan-node-{_regenKey.ToNodeKey()}").worldBound.center;
            simulate.MouseDown(center, MouseButton.LeftMouse);
            simulate.MouseUp(center, MouseButton.LeftMouse);
            simulate.FrameUpdate();
            Assert.IsTrue(_session.TryGetSelectedProcessKey(out var selected));
            Assert.AreEqual(_regenKey, selected);

            // 画面の VM は工場が作るので、同じ選択で描き直す（前例: PlanGraphTabViewTest）
            // The factory builds the screen VM, so re-render with the same selection (precedent: PlanGraphTabViewTest)
            _view.Render(ViewModel(selected));
            simulate.FrameUpdate();
            var process = _view.Q("production-planner-process");
            Assert.AreEqual(DisplayStyle.Flex, process.resolvedStyle.display);
            Assert.IsNotNull(process.Q("production-planner-process-recycled"));
            Assert.AreEqual(2, process.Query(className: "plan-side__module-slot").ToList().Count);
            Assert.IsNull(process.Q("production-planner-stop-here"), "再生では「計算しない」を出さない");
            Assert.IsNull(process.Q("production-planner-candidate-auto"), "再生では作り方を選ばない");
            Assert.IsTrue(_view.Q($"plan-node-{_regenKey.ToNodeKey()}").ClassListContains("plan-node-card--selected"));
        }

        [Test]
        public void 再生の箱を動かすと再生の工程キーで位置を送る()
        {
            var card = _view.Q($"plan-node-{_regenKey.ToNodeKey()}");
            var center = card.worldBound.center;
            var delta = new Vector2(30f, 20f);
            simulate.MouseDown(center, MouseButton.LeftMouse);
            simulate.MouseMove(center + delta);
            simulate.MouseUp(center + delta, MouseButton.LeftMouse);

            Assert.AreEqual(1, _sender.Updates.Count);
            Assert.IsTrue(_sender.Updates.Single().TryGetNodePosition(_regenKey, out _), "再生の箱の位置は再生の工程キーで保存する");
            Assert.IsFalse(_sender.Updates.Single().TryGetNodePosition(ProcessKey.Standard(_material), out _), "素材の通常の箱の位置には書かない");
        }

        private void BuildPlan()
        {
            // 先頭3品目: 使用済み・素材・目標。目標1回で素材2個を使用済みにし、再生は使用済み2個→素材2個。素材は採掘もできる
            // First three items: spent, material, target; one target craft spends 2 material, regen turns 2 spent into 2 material, the material is also mined
            var items = MasterHolder.ItemMaster.GetItemAllIds().Take(3).Select(MasterHolder.ItemMaster.GetItemGuid).ToArray();
            var blocks = MasterHolder.BlockMaster.Blocks.Data.Take(3).Select(b => b.BlockGuid).ToArray();
            var spent = MaterialKey.Item(items[0]);
            _material = MaterialKey.Item(items[1]);
            var target = MaterialKey.Item(items[2]);
            var regenRecipe = Guid.Parse("00000000-0000-0000-0000-00000000b201");
            _regenKey = ProcessKey.Regeneration(_material, regenRecipe);
            var recipes = new[]
            {
                Fixture.BuildRecipe(Guid.Parse("00000000-0000-0000-0000-00000000b202"), Machine(blocks[2], 30, 0), 2, new[] { Fixture.Amount(_material, 2) }, new[] { Fixture.Amount(target, 1), Fixture.Amount(spent, 2) }),
                Fixture.BuildRecipe(regenRecipe, Machine(blocks[1], 40, 2), 2, new[] { Fixture.Amount(spent, 2) }, new[] { Fixture.Amount(_material, 2) }),
            };
            _catalog = new ProductionCatalog(recipes, new[] { new ProductionSource(Machine(blocks[0], 50, 0), _material, 60) }, new[] { new ProductionBelt(blocks[0], 0, 120) }, Array.Empty<ProductionModule>(), 1, new HashSet<Guid>(items));
            _plan = new ProductionPlanSnapshot(Kit.PlanGuid, "Regen", new[] { new PlanTarget(target.Guid, 30) }, AutoBeltChoice.Instance, Array.Empty<PlanProcessSetting>(), Array.Empty<PlanRegenerationSetting>(), Array.Empty<PlanNodePosition>());

            #region Internal

            ProductionMachine Machine(Guid blockGuid, double watts, int slots) => new(blockGuid, MasterHolder.BlockMaster.GetBlockId(blockGuid), 0, new ElectricPowerSpec(watts), slots, false);

            #endregion
        }

        private ProductionPlannerViewModel ViewModel(ProcessKey selected)
        {
            var context = new PlanContext(_plan, ProductionPlanCalculator.Calculate(_catalog, _plan), _catalog, selected, false);
            return new ProductionPlannerViewModel(new[] { new PlanListEntry(Kit.PlanGuid, "Regen", true) }, context, ProductionPlannerTab.Graph);
        }

        private sealed class FixedCatalogLookup : IProductionCatalogLookup
        {
            private readonly ProductionCatalog _catalog;

            public FixedCatalogLookup(ProductionCatalog catalog)
            {
                _catalog = catalog;
            }

            public ProductionCatalog GetCurrent() => _catalog;
        }
    }
}
```

（目標毎分 30 → 素材 60・使用済み 60 → 再生 30 回で素材 60。素材の通常工程は採掘で、掘る量は 0。`using` が足りない・余るときはコンパイルエラーに従って `PlanGraphTabViewTest`・`ProductionPlannerSideColumnTest` と同じものに揃える。モジュールの枠の数は `ProductionPlanMachineEdit.CappedSlots` を通るので機械の枠 2 のまま。）

`RegenerationViewModelTest`（Task 5）の `Context(bool selectZeolite, …)` は `new PlanContext(plan, …, selectZeolite ? ProcessKey.Standard(Zeolite) : null, false)` にし、最初のテストの末尾に足す:

```csharp
            // 再生の工程キーを選ぶと再生の箱だけが強調される
            // Selecting the regeneration key highlights only the regeneration box
            var context = Context(false, Array.Empty<PlanNodePosition>());
            var regenSelected = new PlanContext(context.Plan, context.Result, context.Catalog, regen.ProcessKey, false);
            var nodes = PlanGraphBuilder.Build(regenSelected).Nodes;
            Assert.IsTrue(nodes.Single(n => n.IsRegeneration).IsSelected);
            Assert.IsFalse(nodes.Single(n => n.ProcessKey.Equals(ProcessKey.Standard(Zeolite))).IsSelected);
```

- [x] **Step 2: テストが落ちることを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `TryGetSelectedProcessKey` が無いのでコンパイルエラー

- [x] **Step 3: 選択とコマンドを工程キーにする**

選択の未選択は「工程キーが無い（`null`）」の 1 つの形だけで表し、`bool` との二重持ちをやめる（型レビュー 5-A）。型を替えた名前は全部替える（7-2）。

`ProductionPlannerSession.cs`:
- フィールド `private bool _hasProcess;` と `private MaterialKey _process;` を消し、`private ProcessKey _selectedProcessKey; // null は未選択` を足す。
- `ResolvePlan` の `_hasProcess = false;` を `_selectedProcessKey = null;` にする。
- `SelectProcess`・`TryGetSelectedProcess` を次にする:

```csharp
        internal void SelectProcess(ProcessKey processKey)
        {
            _selectedProcessKey = processKey;
            _onChanged.OnNext(Unit.Default);
        }

        public bool TryGetSelectedProcessKey(out ProcessKey processKey)
        {
            processKey = _selectedProcessKey;
            return processKey != null;
        }
```

（名前を替えるのは、`out var` で受けて `MaterialKey` と比べていた箇所を黙って偽にしないため。）

`PlanContext`（`ProductionPlannerViewModel.cs`）:
- フィールド `_hasSelectedProcess` と `_selectedProcess` を消し、`private readonly ProcessKey _selectedProcessKey; // null は未選択` を足す。
- コンストラクタを `public PlanContext(ProductionPlanSnapshot plan, ProductionPlanResult result, ProductionCatalog catalog, ProcessKey selectedProcessKey, bool showPower)`（引数 5 つ。`selectedProcessKey` は未選択なら `null`）にし、本体の 2 行を `_selectedProcessKey = selectedProcessKey;` にする。
- `TryGetSelectedProcess` を次に替える:

```csharp
        internal bool TryGetSelectedProcessKey(out ProcessKey processKey)
        {
            processKey = _selectedProcessKey;
            return processKey != null;
        }
```

`ProductionPlannerViewModelFactory.cs`: 28 行目の `var hasProcess = session.TryGetSelectedProcess(out var process);` を `var selectedProcessKey = session.TryGetSelectedProcessKey(out var processKey) ? processKey : null;`、35 行目を `var context = new PlanContext(selected, _result, catalog, selectedProcessKey, session.ShowPower);` にする。

`PlanGraphBuilder.cs` の `SelectedMaterial` を次に替え、`Build` の `var selected = SelectedMaterial(context);` を `var selected = SelectedProcess(context);`、強調を `var isSelected = key.Equals(selected);` にする（Task 5 で入れた「選択は Task 6 で工程キーにする」のコメント 2 行は「選んだ工程キーと一致する箱だけを強調する」／“Highlight only the box whose key matches the selection” に替える）:

```csharp
        public static ProcessKey SelectedProcess(PlanContext context) =>
            context.TryGetSelectedProcessKey(out var process) ? process : null;
```

`IProductionPlannerCommands.cs`:

```csharp
        void SelectProcess(ProcessKey process);
```

```csharp
        void CycleModule(ProcessKey process, int index);
```

```csharp
        void MoveNode(ProcessKey process, Vector2 treePosition);
```

`ProductionPlannerCommands.cs`:

```csharp
        public void SelectProcess(ProcessKey process)
        {
            if (TryGetSelected(out _)) _session.SelectProcess(process);
        }
```

```csharp
        public void CycleModule(ProcessKey process, int index) => Edit(new CycleModuleEdit(process, index)).Forget();
```

```csharp
        public void MoveNode(ProcessKey process, Vector2 treePosition) => Edit(new MoveNodeEdit(process, treePosition)).Forget();
```

`ProductionPlanEdits.cs` の `CycleModuleEdit` を次にする:

```csharp
    internal sealed class CycleModuleEdit : PlanEdit
    {
        private readonly ProcessKey _process;
        private readonly int _index;

        internal CycleModuleEdit(ProcessKey process, int index)
        {
            _process = process;
            _index = index;
        }

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalogLookup, out UiCommandRejectReason reason)
        {
            // 通常・再生のどちらも、今の計算でその工程の機械の枠を確かめ、持ち主の工程へ保存する
            // For standard and regeneration alike, check the machine slots in the current calculation and save to the owning process
            var catalog = catalogLookup.GetCurrent();
            reason = UiCommandRejectReason.ProductionPlanInvalid;
            var result = ProductionPlanCalculator.Calculate(catalog, plan);
            if (!result.TryGetProcess(_process, out var process) || !ProcessMachineMath.TryGetMachine(process.Process, out var machine)) return null;
            var slots = ProductionPlanMachineEdit.CappedSlots(machine);
            if (_index < 0 || slots <= _index) return null;
            var owner = process.ModuleOwner;
            var modules = ModuleSlotCycle.Next(plan.ModulesOf(owner), _index, slots, machine.AllowQualityModule, catalog.Modules);
            return ProductionPlanEditing.SetModules(plan, owner, modules);
        }
    }
```

`MoveNodeEdit` を次にする:

```csharp
    internal sealed class MoveNodeEdit : PlanEdit
    {
        private readonly ProcessKey _process;
        private readonly Vector2 _position;

        internal MoveNodeEdit(ProcessKey process, Vector2 position)
        {
            _process = process;
            _position = position;
        }

        internal override ProductionPlanSnapshot Apply(ProductionPlanSnapshot plan, IProductionCatalogLookup catalog, out UiCommandRejectReason reason)
        {
            // 通常・再生とも、今の計算にある工程の位置だけを保存する
            // Save positions only for processes in the current calculation, standard or regeneration
            reason = UiCommandRejectReason.ProductionPlanInvalid;
            var graph = ProductionPlanCalculator.Calculate(catalog.GetCurrent(), plan);
            if (!graph.TryGetProcess(_process, out _)) return null;
            var edited = ProductionPlanEditing.SetNodePosition(plan, _process, _position);
            if (edited.NodePositions.Count <= global::Game.ProductionPlan.ProductionPlanValidator.MaxProcesses) return edited;
            reason = UiCommandRejectReason.ProductionPlanNodePositionsFull;
            return ProductionPlanEditing.RemoveUnusedPosition(edited, graph);
        }
    }
```

（`null` を返す 2 か所は既存どおり呼び出し側の `ProductionPlanEditReporter` が理由つきでログとトーストに出す。`ProductionPlanEdits.cs` は今 188 行あり、この変更で 200 行を超えたら `CycleModuleEdit`・`MoveNodeEdit` を同じフォルダの `ProductionPlanLayoutEdits.cs`〈`internal sealed class` 2 つ〉へ移す。`wc -l` で確かめる。）

`ProcessSettingsBuilder.cs`（通常工程を選んだときだけ組む）:
- 24 行目の条件を `context.TryGetSelectedProcessKey(out var selected) && ProcessKey.Standard(_settings.Material).Equals(selected)` にする。
- 39 行目を次の 2 行にし、以下の `material` はそのまま使う:

```csharp
            // silent-ok: 工程を押していない・再生工程を押した（RegenerationSettingsBuilder が組む）・計画の再計算で消えた / 右の列は設定の区画を隠すか再生の設定を出す
            if (!context.TryGetSelectedProcessKey(out var selected) || selected is not StandardProcessKey standard || !context.Result.TryGetProcess(standard.Material, out var current)) return false;
            var material = standard.Material;
```

`ViewModel/Side/RegenerationSettingsViewModel.cs`:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    /// <summary>
    /// 再生工程の設定の VM（素材と再生レシピ・モジュールの枠だけ。作り方の候補と供給は持たない）
    /// VM for regeneration settings (material, recycling recipe and module slots only; no route candidates or supply)
    /// </summary>
    public sealed class RegenerationSettingsViewModel
    {
        public RegenerationProcessKey Key { get; }
        public int ModuleSlotCount { get; }
        public bool AllowQualityModule { get; }
        public IReadOnlyList<Guid> ModuleItemGuids { get; }

        internal RegenerationSettingsViewModel(RegenerationProcessKey key, int moduleSlotCount, bool allowQualityModule, IReadOnlyList<Guid> moduleItemGuids)
        {
            Key = key;
            ModuleSlotCount = moduleSlotCount;
            AllowQualityModule = allowQualityModule;
            ModuleItemGuids = moduleItemGuids;
        }
    }
}
```

`ViewModel/Side/RegenerationSettingsBuilder.cs`:

```csharp
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.State.ProductionPlanner.Calculation;
using Client.Ui.State.ProductionPlanner.Commands;

namespace Client.Ui.State.ProductionPlanner.ViewModel.Side
{
    /// <summary>
    /// 押した再生工程の設定の VM を組む（裁定 2026-12-04「設定と位置を持たせる」）
    /// Builds the VM for the selected regeneration process's settings (ruling 2026-12-04)
    /// </summary>
    public static class RegenerationSettingsBuilder
    {
        public static bool TryBuild(PlanContext context, out RegenerationSettingsViewModel settings)
        {
            settings = null;
            // silent-ok: 再生工程を押していない・再計算で消えた / 右の列は通常の設定を出すか区画を隠す
            if (!context.TryGetSelectedProcessKey(out var selected) || selected is not RegenerationProcessKey key || !context.Result.TryGetProcess(key, out var process)) return false;

            // 枠の数は通常の設定と同じ頭打ち（送った列がサーバーで拒否されない）
            // The slot count shares the standard settings' cap (the sent list is never rejected by the server)
            var hasMachine = ProcessMachineMath.TryGetMachine(process.Process, out var machine);
            var slots = hasMachine ? ProductionPlanMachineEdit.CappedSlots(machine) : 0;
            settings = new RegenerationSettingsViewModel(key, slots, hasMachine && machine.AllowQualityModule, context.Plan.ModulesOf(key));
            return true;
        }
    }
}
```

- [x] **Step 4: 右の列に再生の設定を出す**

`Client.Ui/Screens/ProductionPlanner/Side/ProcessModuleSlots.cs`（`ProcessSettingsSection.Render` のローカル関数 `ModuleSlots` をそのまま出し、通常・再生の両方から使う）:

```csharp
using System;
using System.Collections.Generic;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Ui.Components.Controls;
using Client.Ui.Components.Slots;
using Client.Ui.Foundation.Text;
using Client.Ui.State.ProductionPlanner;
using Client.Ui.State.ProductionPlanner.Catalog;
using Client.Ui.State.ProductionPlanner.Commands;
using UniRx;
using UnityEngine.UIElements;

namespace Client.Ui.Screens.ProductionPlanner.Side
{
    /// <summary>
    /// 工程のモジュールの枠の列。押すたび空と各モジュールを巡回する（通常・再生の工程の設定が共有）
    /// Module slot row of a process; each press cycles empty and each module (shared by standard and regeneration settings)
    /// </summary>
    internal static class ProcessModuleSlots
    {
        internal static VisualElement Create(ProcessKey process, int slotCount, bool allowQualityModule, IReadOnlyList<Guid> modules, ProductionCatalog catalog, ProductionMaterialPresenter materials, IProductionPlannerCommands commands, CompositeDisposable subscriptions)
        {
            var slots = new VisualElement();
            slots.AddToClassList("plan-side__module-slots");
            for (var slot = 0; slot < slotCount; slot++)
            {
                var guid = slot < modules.Count ? modules[slot] : Guid.Empty;
                var button = new FormButton($"production-planner-module-{slot}", UiText.Empty, FormButtonVariant.Subtle);
                button.AddToClassList("plan-side__module-slot");
                if (catalog.TryGetModule(guid, out var module) && module.WorksOn(allowQualityModule))
                {
                    var icon = new GameIcon { pickingMode = PickingMode.Ignore };
                    icon.AddToClassList("plan-side__icon");
                    icon.SetIcon(materials.ItemIcon(module.ItemId), GameIconFallback.IdText);
                    button.Add(icon);
                }
                else if (guid != Guid.Empty)
                {
                    button.SetLabel(UiText.FromVerbatim($"⚠ {guid}"));
                }
                var index = slot;
                subscriptions.Add(button.OnClicked.Subscribe(_ => commands.CycleModule(process, index)));
                slots.Add(button);
            }
            return slots;
        }
    }
}
```

（`ProductionMaterialPresenter`・`GameIcon`・`FormButton` の名前空間は `ProcessSettingsSection.cs` の `using` に合わせる。足りなければコンパイルエラーの指す名前空間を足す。）

`ProcessSettingsSection.cs`:
- `Render` の `var shown = _settings.TryBuild(context, out var settings);` から `if (!shown) return;` までを次にする:

```csharp
            var shown = _settings.TryBuild(context, out var settings);
            var regenerationShown = RegenerationSettingsBuilder.TryBuild(context, out var regeneration);
            UiDisplay.SetShown(_root, shown || regenerationShown);
            // 再生工程は素材名・札・モジュールの枠だけ（作り方と「計算しない」は再生レシピで決まるので出さない）
            // A regeneration process shows only the material, badge and module slots (route and supply are fixed by the recycling recipe)
            if (regenerationShown)
            {
                _body.Add(Label(_materials.Name(MaterialRefResolver.Resolve(regeneration.Key.Material)), "plan-side__process-title"));
                var badge = Label(new UiText(LocalizationKeys.Ui.ProductionPlanner.Recycled), "plan-side__process-title");
                badge.name = "production-planner-process-recycled";
                _body.Add(badge);
                if (0 < regeneration.ModuleSlotCount) _body.Add(ProcessModuleSlots.Create(regeneration.Key, regeneration.ModuleSlotCount, regeneration.AllowQualityModule, regeneration.ModuleItemGuids, context.Catalog, _materials, _commands, _subscriptions));
                return;
            }
            // silent-ok: 工程を押していない / 区画を隠したのが見えている
            if (!shown) return;
```

- 末尾の `if (0 < settings.ModuleSlotCount) _body.Add(ModuleSlots());` を `if (0 < settings.ModuleSlotCount) _body.Add(ProcessModuleSlots.Create(ProcessKey.Standard(material), settings.ModuleSlotCount, settings.AllowQualityModule, settings.ModuleItemGuids, context.Catalog, _materials, _commands, _subscriptions));` にし、ローカル関数 `ModuleSlots` を消す（`Label` は残す）。`Label` の戻り値の型 `LocalizedLabel` に `name` を付けられない場合は、`badge` を `new LocalizedLabel(...)` で作って同じクラスを付ける。

（ファイルは 130 行前後になる。）

- [x] **Step 5: グラフ・合算一覧・ツリーに札と毎分を出し、押下を工程キーで送る**

`PlanGraph.uss` の `.plan-node-card__cycle` の規則の直後に足す:

```css
/* 再生工程の札（使用済み品を素材へ戻す工程） */
/* Badge of a regeneration process (turns spent items back into the material) */
.plan-node-card__recycled {
    color: var(--mantine-color-green-text);
    font-size: var(--mantine-font-size-xs);
}
```

`PlanNodeCard.cs`:
- `if (machine != null) card.Add(Text(materials.MachineName(machine), "plan-node-card__machine-name"));` の直後に足す:

```csharp
            // 再生工程は機械名の下に「再生」の札（判定は工程キーの型）
            // Regeneration processes get a "Recycled" badge under the machine name (judged by the process key type)
            if (node.IsRegeneration) card.Add(Text(new UiText(LocalizationKeys.Ui.ProductionPlanner.Recycled), "plan-node-card__recycled"));
```

- 毎分の行を `card.Add(Text(ProductionNumberText.PerMinute(node.AvailablePerMinute), "plan-node-card__per-minute"));` にする（足し算は VM の `ProductionByproductFlow.AvailablePerMinute` だけ）。

`PlanGraphTabView.cs`:
- フィールド `private readonly Dictionary<string, MaterialKey> _materialsByNodeKey = new();` を `private readonly Dictionary<string, ProcessKey> _processesByNodeKey = new();` にする。
- コンストラクタの購読とローカル関数を次にする:

```csharp
            // タップで工程選択、移動で位置保存（通常・再生とも工程キーで送る）
            // Tap to select a process, move to save its position (both standard and regeneration by process key)
            _graph.OnNodeTapped.Subscribe(key =>
            {
                if (TryGetProcess(key, out var process)) commands.SelectProcess(process);
            });
            _graph.OnNodeMoved.Subscribe(move =>
            {
                if (TryGetProcess(move.Key, out var process)) commands.MoveNode(process, move.TreePosition);
            });
```

```csharp
            bool TryGetProcess(string key, out ProcessKey process)
            {
                if (_processesByNodeKey.TryGetValue(key, out process)) return true;
                Debug.LogWarning($"[ProductionPlanner] node '{key}' is not in the rendered plan");
                return false;
            }
```

- `Render` の `_materialsByNodeKey.Clear();` を `_processesByNodeKey.Clear();`、ループ内の `_materialsByNodeKey.Add(key, node.Material);` を `_processesByNodeKey.Add(key, node.ProcessKey);` にする。
- `UpdateRetainedNodes` の `var selected = PlanGraphBuilder.SelectedMaterial(context);` を `var selected = PlanGraphBuilder.SelectedProcess(context);`、強調の行を `node.Card.EnableInClassList("plan-node-card--selected", model.ProcessKey.Equals(selected));` にする。

`MergedListTabView.cs` の行の組み立てを次にする（63〜72 行目の該当部分。`ReceivedByproductPerMinute` の内訳の行は残す）:

```csharp
                var material = row.Material;
                var process = row.Process.Key;
                element.RegisterCallback<ClickEvent>(_ => _commands.SelectProcess(process));
                element.Add(ProcessMachineCell.MaterialCell(material, _materials));
                element.Add(ProcessMachineCell.Create(row.Process, row.Process.MachineCount, _materials));
                var rates = new VisualElement { pickingMode = PickingMode.Ignore };
                rates.Add(ProcessMachineCell.Label(ProductionNumberText.PerMinute(row.AvailablePerMinute), "plan-table__per-minute"));
                if (row.Process.IsRegeneration) rates.Add(ProcessMachineCell.Label(new UiText(LocalizationKeys.Ui.ProductionPlanner.Recycled), "plan-table__per-minute"));
```

`PlanTreeTabView.cs` の `CreateRow`:
- `var material = row.Material;` と `element.RegisterCallback<ClickEvent>(_ => _commands.SelectProcess(material));` を `var process = row.Process.Key;` と `element.RegisterCallback<ClickEvent>(_ => _commands.SelectProcess(process));` にする。
- `if (row.IsByproductSource) ...` の直前に足す:

```csharp
                if (row.IsRegeneration) item.Add(ProcessMachineCell.Label(new UiText(LocalizationKeys.Ui.ProductionPlanner.Recycled), "plan-table__per-minute"));
```

テストの追従:
- `RecordingProductionPlannerCommands.cs`: `SelectProcess(ProcessKey process) => Record($"selectProcess:{process.ToNodeKey()}")`、`CycleModule(ProcessKey process, int index) => Record($"modules:{process.ToNodeKey()}:{index}")`、`MoveNode(ProcessKey process, Vector2 treePosition) => Record($"move:{process.ToNodeKey()}:{treePosition}")`（通常工程の `ToNodeKey()` は素材と同じなので、記録の文字列を比べる既存テストは変わらない）。
- `PlanGraphTabViewTest.cs:109-110`・`136-137`: `Assert.IsTrue(_session.TryGetSelectedProcessKey(out var selected)); Assert.AreEqual(ProcessKey.Standard(target.Material), selected);`。`:134` は Task 4 で `ProcessKey.Standard(target.Material)` になっているので変えない。
- `ProductionPlannerCommandsTest.cs:129`: `_commands.MoveNode(ProcessKey.Standard(Dust), Vector2.one);`
- `new PlanContext(…)` は引数が 6 つから 5 つになる。4・5 番目の `false, default` は `null`、`true, 素材` は `ProcessKey.Standard(素材)`、`selectIngot, Ingot`（`ProcessSettingsBuilderTest.cs:145`）は `selectIngot ? ProcessKey.Standard(Ingot) : null`、`false, first`（`TargetPickerRowsBuilderTest.cs:36`）は `null`、`selectTarget, ingot`（`ProductionPlannerScreenTestKit.cs:86`）は `selectTarget ? ProcessKey.Standard(ingot) : null` にする（`git grep -n "PlanContext("` で全件〈完全修飾で書かれた `ProductionPlanCalculatorTest.cs:143` の `false, default` は `null`、`ProductionPlanModuleTest.cs:154` の `true, Ingot` は `ProcessKey.Standard(Ingot)`〉。Task 5 の `RegenerationViewModelTest` も含む）。

Run: `git grep -n -e "TryGetSelectedProcess(" -e "SelectedMaterial(" -e "_materialsByNodeKey" -- moorestech_client/Assets/Scripts`
Expected: 0 件

- [x] **Step 6: 用語集を更新する**

`CONTEXT.md` の「### 生産計画」:
- 「**工程**:」の本文末尾の「共通素材は消費先が複数でも1工程に合算される。」の後に「ただし使用済み品から素材を戻す再生工程は、その素材の工程とは別に並ぶ。」を足す。
- 「**余剰**:」の項の後に足す:

```markdown
**再生工程**:
計画内で副産物として出る使用済み品・失敗品を、再生レシピで素材へ戻す工程。作り方が「自動」の素材にだけ入り、その素材の需要のうち副産物で足りない分と、出た使用済み品の量の小さい方まで回り、残りの不足だけを自動選定の工程で作る。1 つの素材に戻せる使用済み品が複数あれば自動選定と同じ候補順で全部に割り当て、1 つの使用済み品に再生レシピが複数あれば候補順の 1 つだけを使う。素材と再生レシピの組で 1 つの箱になり、モジュールの設定と箱の位置を持つ（作り方は選べない）。画面では「再生」の札が付く。
_Avoid_: リサイクル工程（ツリーの「自工程への再投入」と紛れる）
```

- [x] **Step 7: コンパイルしテストを通す**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "^(?!.*\.Calculation\.V8).*(ProductionPlanner|PlanGraph|PlanTree|MergedList|Regeneration|ProcessSettings|TargetPicker|ProductionPlanModule|ProductionPlanCalculator)"`
Expected: ErrorCount 0 / PASS

- [x] **Step 8: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner moorestech_client/Assets/Scripts/Client.Ui/Screens/ProductionPlanner CONTEXT.md moorestech_client/Assets/Scripts/Client.Tests/Ui
git commit -m "生産計画の再生工程に「再生」の札を付け、押すとモジュールの設定が開き、動かした位置を保存する

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

（Unity が作った `.meta` も同じコミットに入れる。`git status --short` で未追跡が残っていないことを確かめる。）

### Task 7: unityプレイ録画テスト（見るだけの入口・ゼオライトの再生・再生の箱のモジュールと位置・台数の小数・文言）

L1 では、実入力でレシピビューアから開く通し・実マスタ（v8）の再生の数値・画面上の札と文言・再生の箱のモジュールと位置がサーバーを往復して残ることが確かめられない。プレイテスト DSL で通す。

**Files:**
- Create: `.agents/skills/unity-playmode-recorded-playtest/scenarios/uitk/production-planner/uitk-production-planner-view-recycle.cs`

**Interfaces:**
- Consumes: `PlaytestRunner.Run`・`PlaytestDriver`（`PressKey`・`ClickUi`・`UntilUiElement`・`WaitUiState`・`Until`・`Screenshot`・`Note`・`Assert`・`RunOnServer`）、`PlaytestItemOps.ResolveItemId(string)`、`PlaytestUiElementOps.FindUi(string)`、`ClientProductionPlanStore`、Task 3 の testid `recipe-viewer-open-plan`、Task 4 の `ProcessKey.Regeneration`・`ProductionPlanSnapshot.ModulesOf/TryGetNodePosition(ProcessKey, …)`、Task 6 の札のクラス `plan-node-card__recycled`・右の列の `production-planner-process-recycled`・枠 `production-planner-module-0`
- Produces: 録画・スクショ 7 枚・`result.json`

- [x] **Step 1: シナリオを書く**

```csharp
// 生産計画: 0件で「生産計画を開く」→酸素タンクを目標に足す→ゼオライトの再生の箱と台数の小数→再生の箱にモジュールを付けて動かす→合算一覧・ツリー→開き直しても目標は増えず再生の位置とモジュールが残る
// Production planner: "Open production plan" with no plans -> add oxygen tanks -> zeolite regeneration box and short decimals -> set a module on and move the regeneration box -> merged list and tree -> reopening adds no target and keeps its position and module
// run-scenario.sh ./moorestech_client <このファイル> で流す
// Run with run-scenario.sh ./moorestech_client <this file>
using System;
using System.Linq;
using Client.Game.InGame.Context;
using Client.Game.InGame.ProductionPlan;
using Client.Game.InGame.ProductionPlan.Model;
using Client.Game.InGame.UI.UIState;
using Client.Playtest;
using Client.Playtest.Input;
using Client.Playtest.Operations;
using Client.Playtest.Operations.Ui;
using Core.Master;
using Cysharp.Threading.Tasks;
using Game.Context;
using Game.UnlockState;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

// v8（ピン 9d349f90）の品目と機械レシピ。酸素は空気タンク＋ゼオライト2→酸素タンク＋使用済み2、再生（石炭版）は使用済み5＋石炭→ゼオライト5
// v8 (pin 9d349f90) items and machine recipes: oxygen uses air tank + 2 zeolite -> oxygen tank + 2 spent; coal regen turns 5 spent + coal into 5 zeolite
var oxygenTank = Guid.Parse("019e06db-bdad-745a-af33-fc1a063a2c5c");
var airTank = Guid.Parse("019e06db-dbb8-7524-a83d-5b895be8d70b");
var zeolite = Guid.Parse("019e06dc-7e71-755a-b346-7a6d8089d28b");
var spentZeolite = Guid.Parse("019e06dc-a179-750d-963a-222a9ca449c0");
var coal = Guid.Parse("f882df45-5651-4aec-b871-a9f885a5f75f");
var oxygenRecipe = Guid.Parse("019e06ff-d6cf-73d7-b749-3e037468b165");
var newZeoliteRecipe = Guid.Parse("019e0717-40fb-73fc-abbf-570b8e5e5995");
var regenRecipe = Guid.Parse("019e071b-b53c-747b-af55-da721506c90f");
// 速度モジュール Lv1（再生の機械ふいご付き精錬炉は枠 4）
// Speed module Lv1 (the regeneration machine, the bellows smelter, has 4 slots)
var speedModule = Guid.Parse("01a167f3-bd9a-72ec-8b7a-cd188d0d5272");

var options = new PlaytestRunOptions { Record = true };
return PlaytestRunner.Run("uitk-production-planner-view-recycle", options, async p =>
{
    // 背景Editorでも注入入力が届くよう焦点無視へ切り替える（前例 uitk-production-planner）
    // Ignore focus so injected input reaches a background Editor (precedent uitk-production-planner)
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

    // 酸素とゼオライトの機械・レシピ・品目を解放する（解放はクライアントへイベントで届く）
    // Unlock the oxygen and zeolite machines, recipes and items (unlocks reach the client as events)
    await p.RunOnServer("酸素とゼオライトの系列を解放する", () =>
    {
        var unlock = ServerContext.GetService<IGameUnlockStateDataController>();
        foreach (var recipe in new[] { oxygenRecipe, newZeoliteRecipe, regenRecipe })
        {
            unlock.UnlockMachineRecipe(recipe);
            unlock.UnlockBlock(MasterHolder.MachineRecipesMaster.MachineRecipes.Data.First(r => r.MachineRecipeGuid == recipe).BlockGuid);
        }
        foreach (var item in new[] { oxygenTank, airTank, zeolite, spentZeolite, coal, speedModule }) unlock.UnlockItem(MasterHolder.ItemMaster.GetItemId(item));
        unlock.UnlockItem(PlaytestItemOps.ResolveItemId("砕いた石材"));
    });
    var clientUnlock = ClientDIContext.DIContainer.DIContainerResolver.Resolve<IGameUnlockStateData>();
    await p.Until(() => clientUnlock.MachineRecipeUnlockStateInfos.TryGetValue(regenRecipe, out var info) && info.IsUnlocked, 10f, "再生レシピの解放がクライアントへ届く");
    // モジュールは解放済みの品目だけが工程の候補に入る（ProductionCatalogFromMaster.BuildModules）
    // Only unlocked module items enter the catalog (ProductionCatalogFromMaster.BuildModules)
    await p.Until(() => clientUnlock.ItemUnlockStateInfos.TryGetValue(MasterHolder.ItemMaster.GetItemId(speedModule), out var info) && info.IsUnlocked, 10f, "速度モジュールの解放がクライアントへ届く");

    // 1. 品目を選ばずに「生産計画を開く」→ 0 件の案内
    // 1. "Open production plan" without picking an item -> the empty-state hint
    p.Note("品目を選ばずに生産計画を開く（0件）");
    await p.PressKey(Key.Tab);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 15f);
    await p.ClickUi("recipe-viewer-open-plan");
    await p.WaitUiState(UIStateEnum.ProductionPlanner, 10f);
    await p.UntilUiElement("production-planner-no-plan", 10f);
    p.Assert(store.Plans.Value.Count == 0, "開いただけでは計画を作らない");
    await p.Screenshot("01-empty");
    await p.PressKey(Key.Escape);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 10f);

    // 2. 酸素タンクを目標に足す（毎分10）→ ゼオライトの再生の箱
    // 2. Add oxygen tanks as a target (10/min) -> the zeolite regeneration box
    p.Note("酸素タンクを目標に足し、ゼオライトの再生の箱を見る");
    var oxygenItem = MasterHolder.ItemMaster.GetItemId(oxygenTank);
    await p.ClickUi($"item-list-cell-{oxygenItem.AsPrimitive()}");
    await p.ClickUi("recipe-viewer-add-to-plan");
    await p.WaitUiState(UIStateEnum.ProductionPlanner, 10f);
    await p.Until(() => store.Plans.Value.Count == 1 && store.Plans.Value[0].Targets.Count == 1, 10f, "サーバーから計画が 1 件戻る");
    var regenProcess = ProcessKey.Regeneration(MaterialKey.Item(zeolite), regenRecipe);
    var regenKey = regenProcess.ToNodeKey();
    await p.UntilUiElement($"plan-node-{regenKey}", 10f);
    var regenCard = Root().Q($"plan-node-{regenKey}");
    p.Assert(regenCard.Q<Label>(className: "plan-node-card__recycled") != null, "再生の箱に「再生」の札が出る");
    var count = regenCard.Q<Label>(className: "plan-node-card__count").text;
    p.Assert(count.Contains("1.01"), $"再生 4 回/分 × 301 ティック ÷ 1200 = 1.0033… は「2台（1.01）」と出る（実際: {count}）");
    p.Assert(Root().Q($"plan-node-{MaterialKey.Item(zeolite).ToNodeKey()}") != null, "ゼオライトの通常の箱も残る（新規 0）");
    await p.Screenshot("02-graph-regeneration");

    // 3. ゼオライトの通常の箱を押す → 候補ボタン「自動」
    // 3. Tap the standard zeolite box -> the "Auto" candidate button
    p.Note("ゼオライトの工程の設定（自動の文言）");
    await p.ClickUi($"plan-node-{MaterialKey.Item(zeolite).ToNodeKey()}");
    await p.UntilUiElement("production-planner-candidate-auto", 10f);
    await p.Screenshot("03-process-settings");

    // 3b. 再生の箱を押す → モジュールの枠だけの設定。枠 0 を押してモジュールを付け、箱を左ドラッグで動かす
    // 3b. Tap the regeneration box -> module-only settings; press slot 0 to set a module, then left-drag the box
    p.Note("再生の箱にモジュールを付けて動かす");
    await p.ClickUi($"plan-node-{regenKey}");
    await p.UntilUiElement("production-planner-process-recycled", 10f);
    p.Assert(Root().Q("production-planner-candidate-auto") == null, "再生の設定に作り方の候補は出ない");
    await p.ClickUi("production-planner-module-0");
    await p.Until(() => 0 < store.Plans.Value[0].ModulesOf(regenProcess).Count, 10f, "再生のモジュールが計画に保存される");
    await p.HoverUi($"plan-node-{regenKey}");
    var regenStart = Root().Q($"plan-node-{regenKey}").worldBound.center;
    SemanticInput.MouseButtonDown(0);
    await UniTask.DelayFrame(3);
    await SemanticInput.MouseGlideTo(SemanticInput.CurrentMousePosition() + new Vector2(0f, 160f), 0.5f);
    await UniTask.DelayFrame(3);
    SemanticInput.MouseButtonUp(0);
    await p.Until(() => store.Plans.Value[0].TryGetNodePosition(regenProcess, out _), 10f, "再生の箱の位置が計画に保存される");
    p.Assert(!store.Plans.Value[0].TryGetNodePosition(ProcessKey.Standard(MaterialKey.Item(zeolite)), out _), "ゼオライトの通常の箱の位置には書かない");
    var regenMoved = Root().Q($"plan-node-{regenKey}").worldBound.center;
    p.Assert(regenMoved.y > regenStart.y + 40f, "再描画後も再生の箱が下へ動いた位置に残る");
    // 開き直しで視点が戻っても比べられるよう、ゼオライトの通常の箱からの相対位置を控える
    // Keep the offset from the standard zeolite box so it compares even if reopening resets the view
    var regenOffset = regenMoved - Root().Q($"plan-node-{MaterialKey.Item(zeolite).ToNodeKey()}").worldBound.center;
    p.Note($"再生の箱: {regenStart} → {regenMoved}");
    await p.Screenshot("03b-regeneration-settings");

    // 4. 合算一覧とツリーにも再生の行
    // 4. The merged list and tree also show the regeneration row
    p.Note("合算一覧とツリー");
    await p.ClickUi("production-planner-tab-merged");
    await p.UntilUiElement("production-planner-merged-total", 5f);
    await p.Screenshot("04-merged");
    await p.ClickUi("production-planner-tab-tree");
    await p.UntilUiElement("production-planner-tree-rows", 5f);
    await p.Screenshot("05-tree");

    // 5. 閉じて「生産計画を開く」で開き直しても目標は増えない
    // 5. Close and reopen with "Open production plan"; the target count stays the same
    p.Note("開き直しても目標は増えない");
    await p.PressKey(Key.Escape);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 10f);
    await p.ClickUi("recipe-viewer-open-plan");
    await p.WaitUiState(UIStateEnum.ProductionPlanner, 10f);
    await p.WaitSeconds(0.5f);
    p.Assert(store.Plans.Value.Count == 1 && store.Plans.Value[0].Targets.Count == 1, "見るだけの入口は目標を足さない");
    await p.ClickUi("production-planner-tab-graph");
    await p.UntilUiElement($"plan-node-{regenKey}", 10f);
    p.Assert(store.Plans.Value[0].TryGetNodePosition(regenProcess, out _) && 0 < store.Plans.Value[0].ModulesOf(regenProcess).Count, "開き直しても再生の位置とモジュールが残る");
    var reopenedOffset = Root().Q($"plan-node-{regenKey}").worldBound.center - Root().Q($"plan-node-{MaterialKey.Item(zeolite).ToNodeKey()}").worldBound.center;
    p.Assert(Vector2.Distance(reopenedOffset, regenOffset) < 2f, $"開き直しても再生の箱は動かした位置に出る（相対 {regenOffset} → {reopenedOffset}）");
    await p.Screenshot("06-reopen");
    await p.PressKey(Key.Escape);
    await p.WaitUiState(UIStateEnum.PlayerInventory, 10f);

    #region Internal

    VisualElement Root() => Client.Ui.Foundation.Root.GameUiRoot.Instance.GetRootElement();

    #endregion
});
```

使う機械・レシピ・品目は Step 1 の冒頭の GUID（ピン 9d349f90 の `moorestechAlphaMod_8` で確かめた）。開始時の解放状態に依らないよう、3 レシピとその機械（`MachineRecipes` の `BlockGuid`）と 6 品目をサーバーで解放する。空気タンク・砕いた石材・石炭を作る系列は解放しないので、それらは未解放か採掘の箱で止まる（再生の確認には足りる）。`MaterialKey`・`ProcessKey` はどちらも `Client.Game.InGame.ProductionPlan.Model`。ドラッグは既存の `uitk-production-planner.cs` の手順 2 と同じ。「台数 1.01」はモジュールを付ける前に確かめる（速度モジュールで台数が変わるため）。

- [x] **Step 2: マスタのピン worktree を用意して流す**

Run:

```bash
ls /Users/sakastudio/hermes-agent/data/worktrees/moorestech_master/pin-9d349f90 >/dev/null || git -C /Users/sakastudio/hermes-agent/data/repos/moorestech_master worktree add /Users/sakastudio/hermes-agent/data/worktrees/moorestech_master/pin-9d349f90 9d349f901b529f321085e9b037349c29c8634927
SKILL=.agents/skills/unity-playmode-recorded-playtest
SCRATCH="$PWD/moorestech_client/PlaytestResults/scratch"
mkdir -p "$SCRATCH" && cp "$SKILL/scenarios/uitk/production-planner/uitk-production-planner-view-recycle.cs" "$SCRATCH/"
uloop control-play-mode --project-path ./moorestech_client --action stop
"$SKILL/scripts/run-scenario.sh" ./moorestech_client "$SCRATCH/uitk-production-planner-view-recycle.cs"
```

Expected: `result.json` が成功、スクショ 7 枚と録画ができる。録画とスクショを見て、① 01 でパネル上部に「生産計画を開く」があり 0 件の案内が「計画がありません。…」、② 02 でゼオライトの左に「再生」の札つきの箱があり台数が「2台（1.01）」、ゼオライトの箱の毎分が 20、使用済みゼオライトに余剰が出ていない、③ 03 で候補ボタンが「自動」だけ・見出しが「工程の設定」、③b 03b で右の列が「ゼオライト・再生・モジュールの枠 4 つ（1 つ目にモジュールのアイコン）」だけで、再生の箱が下へ動き、台数が 1.01 から減っている、④ 04・05 に再生の行と札、⑤ 06 で計画が 1 件のまま・再生の箱が動かした位置にある、を目で確かめる。言語が英語で出たら同じ箇所を英語の文言（Open production plan・Recycled・Auto・Process settings）で確かめる。mac mini の Editor が埋まっていれば `~/bin/winunity play feat/planner-view-recycle .agents/skills/unity-playmode-recorded-playtest/scenarios/uitk/production-planner/uitk-production-planner-view-recycle.cs`（push 済みであること）。作ったワールドは作業の終わりに `list-work-saves.sh` で探して消す。

- [x] **Step 3: 既存の生産計画の録画も流し直す**

Run: `cp "$SKILL/scenarios/uitk/production-planner/uitk-production-planner.cs" "$SCRATCH/" && "$SKILL/scripts/run-scenario.sh" ./moorestech_client "$SCRATCH/uitk-production-planner.cs"`
Expected: 成功（既存の流れ〈追加・ドラッグ・計算しない・4 タブ・右短押しと Esc〉が工程キーの導入で壊れていない）。このシナリオが使うマスタのピンが今のピンと違って起動できないときは、その旨を報告に書き、Step 2 の新しいシナリオの成功で代える。

- [x] **Step 4: コミットする**

```bash
git add .agents/skills/unity-playmode-recorded-playtest/scenarios/uitk/production-planner/uitk-production-planner-view-recycle.cs
git commit -m "生産計画の見るだけの入口とゼオライトの再生のunityプレイ録画テストを足す

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

### Task 8: 全ブランチレビュー

- [x] 必ずmoores-code-reviewスキルで全ブランチレビューを実行すること（自動実行・ゴール文言による省略不可）
- [x] レビュー指摘の反映がソースの判定経路・条件式・その評価時点に触れたら、Task 7 の unityプレイ録画テストを反映後のバイナリで再実施してから完了とする（ユニットテスト通過・ログ無音は代替にならない）

### Task 9: PR 作成

- [ ] セッション終了可能状態にすること: pr-createスキルでPRを作成し、masterとのコンフリクトがあればmasterをマージして解消・コンパイル確認のうえpushする（解消の実作業はpr-create経由でopus subagentに委譲される）。全作業がコミット・push済みで、このセッションをそのまま閉じてもPRがマージ可能な状態になっていることを確認して終える。全実装タスク完了＝完了ではない。PR未作成のまま終わるのはplan未完了である。
- [ ] PR 本文の先頭行は報告ページ `https://review.moores.tech/pr/<PR番号>/report/` の h1 見出しだけにし、Task 7 の録画とスクショは `~/hermes-agent/data/services/pr-review/publish/README.md` の手順でそこへ載せる（この環境の pr-create の規約。委譲プロンプトにも引き継ぐ）
- [ ] PR の向き先は master だけ（プレイテスト用リリースブランチには出さない。ADR 0108 追補「届け先」）

---

## 判断記録（ADR）

設計 ADR: `docs/adr/0108-production-planner-screen.md`「## 追補 2026-12-03」／ユーザー裁定: `.decisions/2026-12-03-生産計画は目標を足さずに開く入口を持ち台数の括弧の小数は長い桁を出さない.md`・`.decisions/2026-12-03-生産計画は計画内で出る使用済み品を自動で再生レシピに回し足りない分だけ通常の作り方で補う.md`・`.decisions/2026-12-03-生産計画の文言を見直し機械の自動選択の表示は自動だけにする.md`・`.decisions/2026-12-04-生産計画の再生は自動の素材だけに入れ再生の箱もモジュール設定と位置を保存する.md`（ADR 0108「追補 2026-12-04」）

planning 中に決めたこと（agent前提）:
- **再生は既存ソルバーの外側の割当ループで決める。** ソルバー（`DemandSolver`・`CyclicRecipeBalance`・`DemandEquipment`）には「再生の入力＝追加需要、戻す量＝充当」を符号付きで渡すだけにする。棄却: 再生レシピを連立方程式の列に足す案（`NonnegativeMaterialBalance` は目的関数のない実行可能解探索で、「再生を優先し不足だけ新規」を表せず、列順次第で結果が変わるため）。割当と振動時の収支候補の照合は合計最大 8 回とし、割当が定まらなければ警告ログと再生専用の帯を出す。
- **使用済み品の判定は、既存の `RecyclingRecipeFilter.SpentInputs` に、計画内で実際に併産された候補の入力を加える。** 併産元を辿って再生する素材に戻る入力を回収に回す。再生工程内で一部が戻る入力も、対象素材に由来する通常工程の実併産なら回収原料へ加える。独立した供給元から来る補助原料は、工程内の再投入を差し引いて計算する。 マスタに印は足さない。作り方も採掘元も無い燃料（未解放の石炭など）は「得られない」が素材へ戻らないので使用済み品に数えず、普通の需要として未解放の箱に出す（数えると燃料が未解放なだけで再生が黙って外れるため）。自動選定の `FeedsWithoutConsuming` の判定は変えない。v8 では使用済みゼオライト・使用済み銅板・失敗ウェハの再生が当たる。失敗ダイも使用済み品と判定されるが、シリコンダイの連鎖（完成パターンウェハ 1 枚あたり金属シリコンの需要 10・失敗ウェハ 3・失敗ダイ 300）では候補順で先の失敗ウェハの再生 2 回で需要が尽き、失敗ダイの再生は 0 回で 300 個すべて余剰になる（`ProductionPlanV8RegenerationTest` と録画で確かめる）。
- **使用済み品の余りは「副産物の充当（再生分を除く）−需要（再生分を除く）」、素材の不足は「需要−副産物の充当」。** 主産物として作った分は余りに数えない（ADR の「計画内で副産物として出る使用済み品」に合わせる）。
- **規則 1（R6・裁定 2026-12-04）: 1 つの素材に戻せる使用済み品が複数あるとき（金属シリコン ← 失敗ウェハ／失敗ダイ）は、自動選定の候補順に先頭から割り当て、需要の残りがある限り全部を回す。** 1 つだけにすると、テスト用の形のように先の候補で需要が尽きないとき後の使用済み品が余剰のまま残るため（v8 実マスタのシリコンダイの連鎖では先の失敗ウェハで尽き、失敗ダイは 0 回）。テスト: `RegenerationCalculatorTest.再生レシピが複数あれば候補順に割り当て需要を超えない`。
- **規則 2（R7・裁定 2026-12-04）: 1 つの使用済み品に再生レシピが複数あるとき（使用済みゼオライト ← 石炭版／木炭版）は、同じ候補順の 1 つだけを使う。** 割当で `assignedSpent` に使った使用済み品を記録し、2 本目の再生レシピを飛ばす（今は余りと不足を先のレシピが使い切るので結果は同じだが、規則をコードで明示する）。
- **再生は作り方が「自動」の素材だけ（R9・裁定 2026-12-04）。** 手で選んだ素材は選んだ作り方で全量を作り、使用済み品は余剰に出る（`ProcessTable.IsAutoChoice`）。供給（計算しない）・循環レシピで代用（`IsAutoCycleFallback`）も再生しない。通常工程と同じ再生レシピ（`BaseRecipeGuid` が同じ）は再生に重ねない。棄却: 手で選んだ素材にも再生を入れる旧案（手で選んだ量と再生の量が食い違い、利用者の選択が黙って減るため）。
- **再生工程もモジュールの設定と箱の位置を持ち、セーブする（R11〜R13・裁定 2026-12-04）。** 棄却: セーブ形式を変えず、再生の箱を押しても開かず位置も保存しない旧案（動かした箱が再計算のたびに戻り、再生の機械台数をモジュールで減らせないため）。
  - セーブは通常の欄とは別の一覧 `regenerationProcesses`・`regenerationNodePositions` に置く。棄却: 通常の欄に「再生レシピ」の nullable 欄を足す案（通常の設定に意味の無い欄が同居し、validator の一意性が素材＋レシピの組になって通常工程の検査が弱まるため）。
  - 工程数の上限（`MaxProcesses` 512）は通常と再生の合計で数える（1 計画の重さの上限なので、欄を分けても総量で縛る）。
  - 再生のキーは素材＋再生レシピの `BaseRecipeGuid`。レシピのレベル違いが替わっても同じ設定・位置に当たるようにするため。
  - 使われなくなった再生の設定・位置は通常工程の設定と同じく残す（自動に戻せばそのまま効く）。位置が上限に達したときだけ `RemoveUnusedPosition` が使われていない位置を消す。帰結: 使われない再生の設定が上限の枠を食う（上限 512 に対し実際の計画は数十工程なので今は問題にならない）。
  - 版 13→14 の変換は実ロード（DI → `LoadOrInitialize`）を通す CombinedTest `ProductionPlanRegenerationMigrationLoadTest` で確かめる。棄却: 共有の利用者セーブに `load_test.cs` を当てる案（利用者のワールドを変換してしまうため）。
- **工程の識別は判別子つきの型 `ProcessKey`（抽象）＋ `StandardProcessKey`・`RegenerationProcessKey`（sealed）にする（型レビュー 5-B）。** 役割の列挙と nullable のレシピを 1 つの型に同居させると「通常なのにレシピがある」形が作れるため、派生型で表せない形を消す。前例: `PlanMachineChoice`。置き場は保存されるモデル側（`Client.Game/InGame/ProductionPlan/Model`）。`PlanEdge.From/To` は `FromProcess/ToProcess`、`ProcessResult.EquipmentOwner`（素材）は `ModuleOwner`（工程キー）、選択の取り出しは `TryGetSelectedProcessKey` に改名し、`MaterialKey`（struct）と `ProcessKey`（class）の `Equals` が object 版に落ちて黙って偽になる箇所を全部コンパイルエラーにする。通常工程の `ToNodeKey()` は素材のキーのまま（保存位置・既存 testid・既存録画が変わらない）。
- **再生工程の `ProcessResult` は専用のコンストラクタで `RegenerationRun` から作る（5-B）。** 呼び出し側に「需要＝作った量・余剰 0・目標でない」の固定値を並べない。
- **画面の再生の判定は工程キーの型（`is RegenerationProcessKey`）だけで行う（5-I）。** ノードキーの文字列を見ない。
- **流量の導出と毎分の足し算はそれぞれ 1 か所にする（検査 6）。** 再生 1 回あたりの入出力（モジュールの生産性込み）は `RegenerationRun`（`InputPerRun`・`OutputPerRun`・`Inputs()`・`Outputs()`・`Returned`）だけが出し、割当・グラフの矢印・`ProcessResult` はそれを使う。箱と合算一覧の毎分（作った量＋受け取った副産物＋再生で戻った量）は `ProductionByproductFlow.AvailablePerMinute` だけが足す。
- **型レビュー 5-C の 2 件は現状維持。** ツリーの行の `IsByproductSource`（複数条件を畳んだ bool）と、`PlanGraphTabView` の節点キーを引けないときの失敗理由を分けない警告（旧 `TryGetMaterial`、本計画で `TryGetProcess` に改名）は変えない。分けても呼び出し側の分岐が増えるだけで、ログには節点のキーが残るため。
- **画面の選択の未選択は工程キーが `null` の 1 つの形で表す（型レビュー 5-A）。** `ProductionPlannerSession` と `PlanContext` の「選んだか（bool）＋選んだもの」の二重持ちをやめ、`_selectedProcessKey`（`null` は未選択）だけにする。`TryGetSelectedProcessKey` が `null` でないかを返すので、呼び出し側は今までどおり Try で読む。
- **型を替えた選択の名前は全部替える（検査 7-2）。** `_process`・`_selectedProcess`・`selectedProcess` → `_selectedProcessKey`・`selectedProcessKey`。再生の MessagePack の `{ get; set; }` は既存の `ProductionPlanPartsMessagePack` 等と同じ形（MessagePack のデシリアライズ用）なので前例どおり残す。
- **再生の流量の足し込み・遡る探索・再生のキーの不正形の判定は、それぞれ 1 か所にする（検査 6 の採用分）。** ソルバー 3 か所（`DemandSolver`・`CyclicRecipeBalance`・`DemandEquipment.BalanceFlows`）は `RegenerationFlows.SeedTotals` だけで目標と再生を足し込む。`RecyclingRecipeFilter` の `LeadsBackTo` と `UnobtainableInputs` は探索 `Walk` を共有する。validator の `CheckRegenerationProcesses`・`CheckRegenerationNodes` は `TryRegenerationKey` を共有する。`TransferRecipeModules` の「引き継ぎの対象の行か」はローカル関数 `IsCarrier` 1 つ。検査 6 のそれ以外の指摘は現状維持。
- **画面の工場（`ProductionPlannerViewModelFactory.HasSameInputs`）は再生の設定（キーとモジュール）も計算の入力として比べる。** 比べないと再生のモジュールを替えても前の計算が使い回される（反証の検査で見つかった）。箱の位置は計算に効かないので比べない。
- **5-E は現状維持: 再生のキーの `Guid.Empty` の検査は受け側の validator だけで行う。** クライアントの型は計算から作るので Empty にならず、外から来る値の門は validator 1 つで足りるため。
- **5-G は現状維持: `ProcessKey`・`PlanRegenerationSetting` は `Client.Game` に置く。** 既存の保存される計画モデルの型（`PlanProcessSetting`・`PlanNodePosition`）と同じ層にするため。
- **セーブと画面で区切りが違う（新しいパターン）。** セーブ・転送は通常の欄と再生の欄の 2 つの一覧、クライアントのモデルは箱の位置を 1 つの一覧（`PlanNodePosition.Process` が工程キー）で持ち、`ProductionPlanSnapshotConverter`・`ProductionPlanWireWriter` の 2 か所だけで相互に写す。セーブの形は通常の欄の意味を変えずに足すため、画面は通常と再生を同じ箱として扱うため。
- **使われなくなった再生の設定が上限 512 の枠を食う件は、今回は掃除しない。** 上限に届いたときの拒否は既存の validator のログに出る。位置だけは既存どおり上限で `RemoveUnusedPosition` が消す。
- **`load_test.cs` を共有セーブに当てず CombinedTest（`ProductionPlanRegenerationMigrationLoadTest`）で代える件は、配置の検査で問題なしと確認済み。**
- **200 行を超えたらファイルを分ける分岐（`ProductionPlanEdits.cs`・`ProductionPlanValidator.cs`）は、実装時に `wc -l` の行数で決める。**
- **「生産計画を開く」は既存の `EnsureList` と `Open` を使い回す（C）。** `Open(Guid)` から遷移と失敗トーストを `RequestPlannerTransition()` に切り出し、`Open` と `OpenPlanner` の両方がそれを呼ぶ。閲覧と目標追加は同じ入口で順番を待ち、最後の操作で画面を開く。
- **新規が 0 の通常工程の箱も消さずに出す。** 副産物で賄われる素材の箱と同じ扱い（「0台」の箱が残る）。ツリーでは「素材の行 → 子に再生の行 → 孫に使用済み品と燃料」と並べる。
- **再生工程の札は文言キー `recycled`（再生）、コードの語は `Regeneration`。** ツリーの既存の `IsRecycled`（自工程への再投入）と紛れないよう、コード側は別の語にする。
- **台数の括弧は「1 桁 → 2 桁 → 整数＋0.01」。** 2 桁にするのは 1 桁で切り上げ台数と食い違うときだけ。1e15 以上の巨大値は従来どおり全桁。
- **文言の英語・ドイツ語・韓国語も ADR の日本語と同じ意味に揃える。** `stopHere` は ADR では英語のみの直しだが、ドイツ語・韓国語も旧英語の意味（「別ラインから供給」）だったので同じ意味に直す。CSV は引用符なしなので値にカンマを入れない（`beltLockedFixed` の英語は「locked; calculated with auto」）。
- **「生産計画を開く」は、計画の一覧が未取得なら取り寄せてから遷移する。** 画面のモデルは一覧が揃わず 0 件のとき「取得失敗」の画面を出すため（前例: `AddTargetAndOpen` の `EnsureList`）。取得失敗はトースト＋ストアのエラーログ。
- **Task の切り方: 保存されるモデルとセーブ（Task 4）→ 計算と型で依存する VM・モジュール引き継ぎ・グラフの型追従（Task 5）→ 選択とコマンドの工程キー化・右の列の再生の設定・札と毎分・用語集（Task 6）。** 計算が再生の設定（モジュール）を読むので、モデルを先に入れる。各タスクの終わりでコンパイル・テスト・コミットして緑にする（`PlanEdge`・`EquipmentOwner` の改名はビュー側まで直さないとコンパイルが通らないので Task 5 に含める。Task 4 の間は箱の位置は通常工程にだけ当て、`TryGetProcess(ProcessKey)` は通常工程にだけ当たる）。
- **v8 の実マスタの 2 件（`Calculation.V8`）は Task 5 で必ず流す。** 負の需要を通した全品目の未収束 0 件の確認はそこにしか無いため、未実行での完了は不可。
- **「生産計画を開く」はレシピビューアのパネル上部（パネル内の流れの先頭）に置く。** 既存の寸法の L1 が落ちたら、期待値を変えずにパネルの外の上部へ移し、新しい `RecipeViewerOpenPlanTest` の「パネル内にある」Assert も「パネルの上端より上にある」に替える（Task 3 Step 7・検査 7-3）。
- **0 件の画面は ADR 追補どおり既存の案内文（「新しい計画」かレシピビューアの「生産計画に追加」で作れる）を出し、「＋目標を追加」は出さない。** 0 件では目標を足す先の計画が無いため（検査 7-1）。
- **録画テストは必要（ランタイムの UI と実マスタの計算・セーブを往復する再生の設定と位置に触れる）。** 新しいシナリオ 1 本と既存の生産計画のシナリオの流し直し。

### 実装時に確認した再生の収支

- 再生前の通常工程の発見順を各回へ渡し、後から需要に入った使用済み品へ共有設備の持ち主が移らないようにする。実装の初回検証で v8 の69品目中20品目が未収束となり、この補正後は0件。
- 素材ごとに前回の割当を取り消して選び直し、採用した全入出力をすぐ反映する。他の再生が使う補助原料も需要に含め、同じ需要を二重に満たさない。回収原料は通常工程由来の余りから取り、補助原料は使える再生由来の余りを先に充てる。両方の使い道がある副産物を二重に配らず、別の通常工程の副産物に依存する補助原料は残量までに抑える。

### 全ブランチレビューで確認した条件

- 設備が他の目標のために作った併産物は、目標の並び順にかかわらず回収に使える。複数の素材が同じ使用済み品を求めるときは、使える候補を機械・レシピの優先順で割り当てる。
- 一部が工程内で戻る使用済み品が2種類ある計画では、採取候補の未解放・片方ずつ・両方解放の全4通りで再生と新規生産が毎分0.5、採取と再投入の表示は0。通常工程から実際に出た回収量で決まることを確認した。
- 再投入を差し引いた外部入出力は再生工程で一度求め、在庫、供給元の割当、ツリーで使う。矢印は実際の入出力を表示する。
- 版13の再生欄に不正な値が混じるセーブでも、正常な計画を読み込んで原本を退避する。計画一覧そのものの形式が壊れている場合は移行を拒む。

### unityプレイ録画テストで確認した表示

- 日本語の循環説明は自然幅289pxで欄162pxからはみ出し、同列の箱は約28px重なった。折り返しと行間隔を調整した結果、説明は幅159pxの欄に145pxで収まり、同じ箱の間隔は約72px。
- 空のモジュール枠は枠付きの共通部品で表示する。通常工程のレシピ式は候補ボタンの幅で折り返し、同じ機械でも材料と生成量を読める。
- 新規録画32件、既存録画25件が合格。位置と速度モジュールを保持したまま目標を増やさず開けることを、実ゲームで確かめた。
