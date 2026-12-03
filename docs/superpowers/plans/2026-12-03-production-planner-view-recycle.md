# 生産計画: 見るだけの入口・使用済み品の自動再生・台数の小数・文言の見直し Implementation Plan

> **For the controller session (実装を担うsubagentはこのブロックを無視してよい):** このplanの実行は moores-subagent-driven-development スキルが担う。実行モード（規模ゲート未満の単一subagent実装モード／閾値超のタスクごと派遣）は同スキルの規模ゲートに従って決める。ステップはチェックボックス（`- [ ]`）記法で書く。

**Goal:** 生産計画を目標を足さずに開く入口を作り、計画内で出る使用済み品を自動で再生レシピに回して不足分だけ通常の作り方で補い、台数の括弧の小数を短くし、生産計画の文言を直す。

**Architecture:** 計算はクライアントだけ（`Client.Ui.State/ProductionPlanner/Calculation`）。再生は既存ソルバーの外側の割当ループ（`RegenerationBalance`）で決め、ソルバーには「再生が要る入力（需要）と戻す量（供給）」を符号付きの追加流量として渡すだけにする。結果の工程は `ProcessKey`（素材＋役割＋再生レシピ）で識別し、1 素材に「通常」と「再生」の 2 工程が並べるようにする。セーブ形式・サーバーは変えない（再生工程は毎回計算で出し、保存しない）。

**Tech Stack:** Unity 6000.3 / C# / UI Toolkit（`Client.Ui`）/ UniRx / NUnit（`Client.Tests`、L1 は `ScreenTestHost`）/ プレイテスト DSL（`unity-playmode-recorded-playtest`）

## Requirements

設計の正本: `docs/adr/0108-production-planner-screen.md` の「## 追補 2026-12-03」と `.decisions/2026-12-03-*.md` の 3 件。

ユーザー原文（逐語）:
1. 「生産計画の表示するだけのUIがないからどうにかして」
2. 「あとリサイクルアイテムは自動でリサイクルの方を選択するようにしてほしい」
3. 「割り切れない表示も変」
4. （スクショ: 機械の候補ボタン「自動（解放済みで最新）」と工程の札「自動で選ばれる」を見せて）「この文言も　自動　だけでいい。　「自動で選ばられる」も変。全体的に生産計画の変な文言をなおして」

要件（1 行 1 要件・受け入れ基準つき）:
- R1 見るだけの入口: レシピビューアのパネル上部に、品目を選んでいなくても押せる「生産計画を開く」（testid `recipe-viewer-open-plan`）がある。受け入れ: 未選択・選択中のどちらでも見え、押すと目標を足さず `UIStateEnum.ProductionPlanner` へ遷移する（送信 0 件）。遷移を断られたら `ProductionPlanRequestFailed` のトーストが出る。
- R2 開いた画面: 選択中の計画（無ければ先頭）を出す。計画が 0 件なら既存の案内文（`production-planner-no-plan`）が出る。受け入れ: 録画テストで 0 件の画面と、1 件ある画面を開き直して目標の数が増えないこと。
- R3 自動再生: 計画内で副産物として出る使用済み品は、素材の再生レシピに自動で回り、その素材の需要のうち副産物で足りない分を上限に再生する。受け入れ: 酸素タンク毎分 6（v8 のゼオライトの形）でゼオライトの再生工程が毎分 12 を作り、通常のゼオライト工程は毎分 0、使用済みゼオライトの余剰は 0。
- R4 不足分だけ新規: 再生で足りない分だけ通常の自動選定の作り方で作る。受け入れ: 酸素タンク毎分 6＋ゼオライト毎分 3 で、再生 12・新規 3。
- R5 再生の上限: 再生は計画内で出た使用済み品の量と素材の需要の小さい方を超えない。使い切れない使用済み品は余剰と出る。受け入れ: 金属シリコンの形（失敗ウェハ 1・失敗ダイ 300）で、失敗ダイの再生は 2 回だけ回り、失敗ダイの余剰が毎分 180。
- R6 再生レシピの選び方: 1 素材に再生レシピが複数あるときは既存の自動選定の候補順（sortPriority 大→同機械なら毎分出力が多い方→GUID）で先頭から使用済み品を割り当てる。受け入れ: シリコンの形で失敗ウェハの再生が先、失敗ダイの再生が後。
- R7 新規の自動選定は従来どおり: 「新規」の作り方の自動選定は循環する再生レシピを飛ばす（`AutoProcessSelection` を変えない）。受け入れ: 既存の `ProcessResolverTest`・`DemandSolverTest` が無修正で通る。
- R8 二重計上しない: 素材を「このアイテムを計算しない」（供給）にした・全候補が循環して循環レシピで代用している・手動で再生レシピを選んだ、のいずれも再生工程を足さない（手動で再生レシピを選んだ場合の未収束は従来どおり）。受け入れ: 各ケースのテストで `IsRegeneration` の工程が 0 件。
- R9 表示: 再生工程はグラフの箱・合算一覧の行・ツリーの行に「再生」の札（`ui.productionPlanner.recycled`）つきで出る。通常工程の箱の毎分は「作った量＋受け取った副産物＋再生で戻った量」。受け入れ: L1 で札と毎分の値を確かめる。
- R10 台数の小数: 括弧の中は通常小数 1 桁、1 桁に丸めると切り上げ台数と食い違うときは 2 桁、2 桁でも整数に丸まるときは「整数＋0.01」。受け入れ: 2.0100000000000002→「3 machines (2.01)」、2.0000001→「3 machines (2.01)」、1.0033333333333334→「2 machines (1.01)」、0.602→「1 machines (0.6)」。
- R11 文言: ADR 追補の表どおりに日本語を直し、英語・ドイツ語・韓国語も同じ意味に揃える。新規キー `openPlan`（生産計画を開く）と `recycled`（再生）を足す。受け入れ: CSV の該当行が表の値になり、`LocalizationKeys.Ui.ProductionPlanner.OpenPlan` と `.Recycled` がコンパイルで生成される。

やらないこと（スコープ境界と帰結）:
- セーブ形式・サーバー（`Game.ProductionPlan` の validator・wire）は変えない。サーバーの validator が工程設定と箱の位置を素材ごとに一意で要求するため、**再生工程の箱は位置を保存できず、押しても工程の設定は開かない**（押す・動かすはログに出して無視。動かした箱は次の再計算で自動配置へ戻る）。再生にモジュールは付かない（`ProcessModifiers.None` で数える）。保存したくなったらセーブ版上げ一式の別 PR。
- 再生レシピにマスタの印は足さない。再生かどうかは既存の `RecyclingRecipeFilter`（入力がその素材を食う工程でしか賄えない）で判定する。
- 「新しい計画」が無い 0 件の画面に「＋目標を追加」は出さない（既存の案内文のまま）。ADR の「空の画面と＋目標を追加」とずれるが、0 件では足す先の計画が無いため。判断記録に残す。
- プレイテスト用リリースブランチには入れない（master への PR だけ）。

## Global Constraints

- 1 ファイル 200 行未満。1 ディレクトリの .cs は 10 個まで（`Calculation/` 直下は既に 10 個なので、新規は `Calculation/Keys/`・`Calculation/Regeneration/` へ置く）。
- `#region Internal` はメソッド内のローカル関数だけを囲う。主要な処理の前に日本語 1 行＋英語 1 行のコメント。
- try-catch・`Func<>`・partial・デフォルト引数・単純な getter/setter（`{ get; }` は可）を使わない。イベントは UniRx。
- `.meta` は手で作らない（Unity が作ったものはコミットしてよい）。Prefab・USS 以外の Unity YAML は手で触らない（USS はテキストなので編集してよい）。
- fail-closed の早期 return・無視には `Debug.Log*` を出すか、同じ行か直前の行に `silent-ok: <続行してよい理由> / <誰がどこで気づくか>` を書く。
- 時間は扱わない（計算はティック換算済みの `CycleTicks` を使う。`CycleTicks = 1 + 秒×20`）。
- コンパイル: `uloop compile --project-path ./moorestech_client`。テスト: `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "<正規表現>"`。ドメインリロード中のエラーは 45 秒待って再試行。
- コミットメッセージの末尾は `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`。マージは通常のマージコミット。
- 言語の CSV（`Localization/localization.csv`）を変えたら、`uloop compile` で Editor の SchemaWatcher が書き換える `moorestech_client/Assets/Scripts/Client.Localization/_CompileRequester.cs` を同じコミットに入れる（手で書き換えない）。

## 設計検査記録

- 配置検査（spec-architecture-review Phase 1〜2.5）: 未実施
- Phase 2.6（型閉包・重複・ADR矛盾）: 未実施

---

## 配置表

| 新設・変更 | 置き場 | 理由 |
|---|---|---|
| `ProcessKey`・`ProcessRole` | `Client.Ui.State/ProductionPlanner/Calculation/Keys/ProcessKey.cs` | 計算結果の工程の識別子。`Calculation/` 直下が 10 個のため 1 段下げる |
| `RegenerationFlows`・`RegenerationRun`・`RegenerationRuns`・`RegenerationAssignment`・`RegenerationBalance` | `Client.Ui.State/ProductionPlanner/Calculation/Regeneration/` | 既存ソルバーの外側の割当ループ。名前空間は既存どおり `Client.Ui.State.ProductionPlanner.Calculation` |
| `IProductionPlannerEntryCommands.OpenPlanner` | 既存インターフェイス | レシピビューアからの入口は既にこのインターフェイスが持つ（前例: `AddTargetAndOpen`） |
| 「再生」の札の USS | `Client.Ui/Screens/ProductionPlanner/Graph/PlanGraph.uss` の `.plan-node-card__recycled` | 既存の `.plan-node-card__cycle` と同じ並び |

## 「1 素材 1 工程」に依存する箇所と再生工程の扱い

| 箇所 | 今の前提 | 再生工程の扱い |
|---|---|---|
| `ProductionPlanResult.TryGetProcess(MaterialKey)` | 素材で 1 件 | 通常工程（`ProcessKey.Standard`）だけを返す。設定・モジュール・位置の掃除はすべて通常工程だけを見る |
| `PlanEdge.From/To` | 素材 | `FromProcess/ToProcess`（`ProcessKey`）へ改名。旧名を残すと `edge.From.Equals(MaterialKey)` が object.Equals で黙って常に偽になるため、改名で全使用箇所をコンパイルエラーにして直させる |
| `PlanGraphAutoLayout`・`positions[...]` | 素材キーの辞書 | `ProcessKey` の辞書。保存位置は `ProcessKey.Standard(node.Material)` に当てる。再生の矢印（`PlanEdgeKind.Regeneration`）は入力と同じ向き（再生工程が左、素材が右） |
| 箱の `Key`（`plan-node-{key}`） | `MaterialKey.ToNodeKey()` | `ProcessKey.ToNodeKey()`。通常工程は素材のキーと同じ文字列（保存位置・既存 testid が変わらない）、再生は `<素材キー>/regeneration:<レシピGUID N形式>` |
| `PlanGraphTabView._materialsByNodeKey` | 全箱を素材へ | 通常工程だけ登録。再生の箱は別の集合に入れ、押す・動かすは `Debug.Log` で無視 |
| `PlanTreeBuilder` の `ToDictionary`・`path` | 素材 | `ProcessKey`。素材の供給元は副産物の矢印と再生の矢印の両方 |
| 選択のハイライト | 素材が一致 | `ProcessKey.Standard(選択素材)` と一致する箱だけ |
| `ProductionPlanEditing.RemoveUnusedPosition` | `TryGetProcess(node.Material)` | 変えない（通常工程は素材ごとに必ずある） |
| `ProductionPlanMachineEdit.TransferRecipeModules` の `owners`（`ToDictionary` でレシピ→素材） | 通常工程のみ | 再生工程を `Where(!row.IsRegeneration)` で外す（同じレシピが通常にも再生にも出ると重複キーで落ちるため） |
| `MergedListRowsBuilder`・`RawMaterialRowsBuilder` | 工程ごとに 1 行 | 合算一覧は再生工程も 1 行（台数合計に入る）。原料表は `RecipeProcess` を出さないので変えない |

---

### Task 1: 台数の括弧の小数を短くする

**Files:**
- Modify: `moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/ViewModel/ProductionNumberText.cs:26-40`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/ViewModel/ProductionNumberTextTest.cs:10-16`
- Test: `moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/ProductionPlanner/PlanGraphTabViewTest.cs:68`

**Interfaces:**
- Consumes: なし
- Produces: `public static UiText ProductionNumberText.MachineCount(double exact, double ceiling)`（シグネチャ不変。括弧の中の文字列だけが変わる）

- [ ] **Step 1: テストを書き換える**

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

- [ ] **Step 2: テストが落ちることを確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "ProductionNumberTextTest"`
Expected: 2.0125・2.0100000000000002・2.0000001・0.001・1.0033… の件が FAIL（今は全桁を出す）

- [ ] **Step 3: 実装する**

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

- [ ] **Step 4: コンパイルしテストを通す**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "ProductionNumberTextTest|PlanGraphTabViewTest"`
Expected: ErrorCount 0 / PASS

- [ ] **Step 5: コミットする**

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
- Produces: `LocalizationKeys.Ui.ProductionPlanner.OpenPlan`（生産計画を開く）・`LocalizationKeys.Ui.ProductionPlanner.Recycled`（再生）。Task 3・Task 5 が使う

- [ ] **Step 1: CSV の行を置き換える**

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

- [ ] **Step 2: 古い文言の残りを探す**

Run: `git grep -n -e "Esc or right-click" -e "自動（解放済みで最新）" -e "自動で選ばれる" -e "押した工程の設定" -e "Stop here (supplied" -e "Auto (newest" -e "Selected process" -- ':!docs/adr' ':!docs/superpowers/plans'`
Expected: `ProductionPlannerViewLayoutTest.cs:62`（次の Step で直す）以外は 0 件。ヒットがあれば同じ意味の新しい文言に直す（モックの HTML・用語集を含む）。

- [ ] **Step 3: テストの期待値を直す**

`ProductionPlannerViewLayoutTest.cs:62` を次にする:

```csharp
            StringAssert.EndsWith("Esc / right-click to close", hint.text);
```

- [ ] **Step 4: コンパイルしてキーの生成を確かめる**

Run: `uloop compile --project-path ./moorestech_client` → `git status --short moorestech_client/Assets/Scripts/Client.Localization/_CompileRequester.cs` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "ProductionPlannerViewLayoutTest|LocalizationKey|Localization\."`
Expected: ErrorCount 0 / `_CompileRequester.cs` が変更ありとして出る / PASS。`_CompileRequester.cs` が変わらず新しいキーが生成されないときは、`docs/development/uloop-troubleshooting.md` を読んでから Editor 側の SchemaWatcher のログ（`uloop get-logs --project-path ./moorestech_client --log-type Error`）を確かめる。`_CompileRequester.cs` は手で書き換えない。

- [ ] **Step 5: コミットする**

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
- Produces: `void IProductionPlannerEntryCommands.OpenPlanner()`、`public const string ProductionPlannerEntryCommands.OpenCommandName = "productionPlanner.open"`、testid `recipe-viewer-open-plan`（Task 6 の録画が押す）

- [ ] **Step 1: テストの差し替え部品を足す**

`RecipeScreenFixtures.cs` の `RecordingEntryCommands` を次にする:

```csharp
    public sealed class RecordingEntryCommands : CommandRecorder<ItemId>, IProductionPlannerEntryCommands
    {
        public int OpenCount { get; private set; }

        public void AddTargetAndOpen(ItemId itemId, System.Threading.CancellationToken lifetime) => Record(itemId);
        public void OpenPlanner() => OpenCount++;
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

- [ ] **Step 2: コマンドのテストを書く**

`ProductionPlannerOpenEntryTest.cs`:

```csharp
using System;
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
using static Client.Tests.Ui.State.ProductionPlanner.Commands.ProductionPlannerEntryTestDoubles;

namespace Client.Tests.Ui.State.ProductionPlanner.Commands
{
    /// <summary>
    /// 「生産計画を開く」は目標を足さずに画面へ移り、断られたら知らせることを確かめる
    /// Verifies "Open production plan" moves to the screen without adding a target and reports a refusal
    /// </summary>
    public class ProductionPlannerOpenEntryTest : ScreenTestHost
    {
        private FakeProductionPlanEditSender _sender;

        [SetUp]
        public void SetUp()
        {
            new MoorestechServerDIContainerGenerator().Create(new MoorestechServerDIContainerOptions(TestModDirectory.ForUnitTestModDirectory));
            _sender = new FakeProductionPlanEditSender();
        }

        [Test]
        public void 開くは目標を足さずに生産計画へ遷移する()
        {
            var requester = new RecordingTransitionRequester();
            Build(requester).OpenPlanner();

            CollectionAssert.AreEqual(new[] { UIStateEnum.ProductionPlanner }, requester.Requested);
            Assert.IsEmpty(_sender.Creates);
            Assert.IsEmpty(_sender.Updates);
            Assert.IsEmpty(ShownToasts);
        }

        [Test]
        public void 遷移を断られたら取得失敗を知らせる()
        {
            Build(new RefusingTransitionRequester()).OpenPlanner();

            Assert.IsNotEmpty(ShownToasts);
            Assert.IsEmpty(_sender.Creates);
        }

        private ProductionPlannerEntryCommands Build(Client.Ui.State.Routing.IUiStateTransitionRequester requester)
        {
            var store = new ClientProductionPlanStore(new ListSource(), TimeSpan.FromSeconds(10));
            store.Apply(Array.Empty<ProductionPlanMessagePack>());
            return new ProductionPlannerEntryCommands(store, new ProductionPlannerSession(), _sender, new EntryTestProductionCatalog(new FakeGameUnlockStateData()), requester, Toaster);
        }
    }
}
```

（`FakeProductionPlanEditSender`・`ListSource`・`EntryTestProductionCatalog` は `ProductionPlannerEntryCommandsTest` と同じものを使う。`IUiStateTransitionRequester` の名前空間が違えばコンパイルエラーの指す実際の名前空間に合わせる。）

- [ ] **Step 3: ビューアのテストを書く**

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
            Assert.IsEmpty(entry.Recorded, "目標は足さない");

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

（`RecordingEntryCommands.Recorded` は `CommandRecorder<T>` の記録一覧。名前が違えば `CommandRecorder` の実際の一覧名に合わせる。`Selected`・`CraftVm`・`Material`・`Context` は `RecipeViewerViewTest` と同じ `RecipeScreenFixtures` の静的関数。）

- [ ] **Step 4: テストが落ちることを確かめる**

Run: `uloop compile --project-path ./moorestech_client`
Expected: `OpenPlanner` が無いのでコンパイルエラー（`IProductionPlannerEntryCommands` に無い）

- [ ] **Step 5: インターフェイスとコマンドを実装する**

`IProductionPlannerEntryCommands.cs` の `AddTargetAndOpen` の下に足す:

```csharp
        // 目標を足さずに、選択中（無ければ先頭か 0 件の案内）の計画を開く
        // Open the selected plan (or the first, or the empty-state hint) without adding a target
        void OpenPlanner();
```

`ProductionPlannerEntryCommands.cs` の `CommandName` の下に定数を、`AddTargetAndOpen` の直後にメソッドを足す:

```csharp
        public const string OpenCommandName = "productionPlanner.open";
```

```csharp
        public void OpenPlanner()
        {
            // 計画の選び方は画面側（ProductionPlannerSelection）が決めるので、遷移だけを頼む
            // The screen resolves which plan to show (ProductionPlannerSelection), so only request the transition
            if (_requester.RequestTransition(UIStateEnum.ProductionPlanner)) return;
            _toaster.Report(OpenCommandName, UiCommandRejected.Of(UiCommandRejectReason.ProductionPlanRequestFailed));
        }
```

（遷移の拒否は `UiStateControlTransitionRequester` が自分でログに出す。プレイヤーにはトーストで届く。）

- [ ] **Step 6: ビューアにボタンを足す**

`RecipeViewerView.cs` のコンストラクタで、`panel.Add(_hint);` の直前に足す:

```csharp
            // 品目を選ばなくても今の計画を開ける入口（ADR 0108 追補 2026-12-03）
            // Entry that opens the current plan without picking an item (ADR 0108 addendum 2026-12-03)
            var openPlan = new FormButton("recipe-viewer-open-plan", new UiText(LocalizationKeys.Ui.ProductionPlanner.OpenPlan), FormButtonVariant.Subtle);
            openPlan.AddToClassList("recipe-viewer__open-plan");
            openPlan.OnClicked.Subscribe(_ => _entryCommands.OpenPlanner());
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

- [ ] **Step 7: コンパイルし、新旧のテストを通す**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "ProductionPlannerOpenEntryTest|ProductionPlannerEntryCommandsTest|RecipeViewerOpenPlanTest|RecipeViewerViewTest|RecipeViewerRelayoutHoldTest|ProductionPlannerScreenOpenCloseTest"`
Expected: ErrorCount 0 / PASS。`RecipeViewerViewTest` の寸法の件（パネルの高さ 300・432.983、1 件ならスクロールバーが出ない、追加ボタンと項目の間 17px）は、ボタンがパネル内の流れに入るので落ちる恐れがある。落ちたら期待値を書き換えず、ボタンをパネルの外（`RecipeViewerView` のルートで `Add(panel)` の直前、`Insert(0, openPlan)`）へ移し、USS の `margin-bottom` を残したまま再実行する。その場合は判断記録に「パネルの外の上部へ置いた。理由: 既存寸法の検証を保つため」と 1 行足す。

- [ ] **Step 8: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/IProductionPlannerEntryCommands.cs moorestech_client/Assets/Scripts/Client.Ui.State/ProductionPlanner/Commands/ProductionPlannerEntryCommands.cs moorestech_client/Assets/Scripts/Client.Ui/Screens/Recipe/RecipeViewerView.cs moorestech_client/Assets/Scripts/Client.Ui/Screens/Recipe/RecipeViewer.uss moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Recipe/RecipeScreenFixtures.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlannerEntryTestDoubles.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlannerOpenEntryTest.cs moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Recipe/Viewer/RecipeViewerOpenPlanTest.cs
git add moorestech_client/Assets/Scripts/Client.Tests/Ui/State/ProductionPlanner/Commands/ProductionPlannerOpenEntryTest.cs.meta moorestech_client/Assets/Scripts/Client.Tests/Ui/Screens/Recipe/Viewer/RecipeViewerOpenPlanTest.cs.meta
git commit -m "レシピビューアに目標を足さずに生産計画を開くボタンを足す

Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>"
```

（`.meta` は Unity がコンパイル時に作ったものだけを足す。無ければ 2 行目の `git add` は飛ばす。）
