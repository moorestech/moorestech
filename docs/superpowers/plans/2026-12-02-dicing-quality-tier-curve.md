# ダイシング上位品質モジュールのLv別逓減 Implementation Plan

> **For the controller session (実装を担うsubagentはこのブロックを無視してよい):** このplanの実行は moores-subagent-driven-development スキルが担う。実行モード（規模ゲート未満の単一subagent実装モード／閾値超のタスクごと派遣）は同スキルの規模ゲートに従って決める。ステップはチェックボックス（`- [ ]`）記法で書く。

**Goal:** ダイシングで LvK の表への近づき度を LvK 以上の品質モジュールの効きから逓減カーブで決め、上位 Lv を1個入れたときの確率の跳ねを抑える。

**Architecture:** `MachineModuleEffect` は品質効果を装着順に保持し、LvK 以上の合計を返す。`CleanRoomRoleRates.Dicing` は表とその Lv 以上の効果合計を束ね、`ChipYieldFormula.DicingRates` へ渡す。式は w_K を算出し、各 Lv の表を (w_K − w_{K+1}) ÷ w_1 で混ぜて「十分入れた状態の表」を作り、w_1 でモジュール無しの表と混ぜる。抽選と機械UIは CleanRoomRoleRates を共有する。

**Tech Stack:** Unity C# / NUnit / uloop

## Requirements

- R1: LvK の表への近づき度は LvK 以上の品質モジュールの効き合計 q_K から w_K = 1 − exp(−q_K × 部屋倍率 ÷ qualityApproachScale) で決まり、1個ごとに伸び幅が小さくなる。最終確率には下位表の上位チップ枠も寄与する。受け入れ: 品質Lv1×9（v8・クラスC）の k 個を Lv2 に替えたとき Lv2 チップ（ウェハー1枚あたり）が k=0..9 で単調増加し、増分が単調非増加。k=1 で約21.25%。
- R2: 同じ Lv だけを入れたときの値は今と同じ。受け入れ: 既存の ChipYieldSaturationCurveTest・CleanRoomRoleRatesTest の期待値が変わらず通る。
- R3: 品質ゲート（入れた最高 Lv より上の表は出ない）と、抽選記録の `qualityTier`（最高 Lv）は変えない。セーブ形式は変えない。
- R4: 表のある最上位 Lv の w にはそれより上の Lv のモジュールも含める（`QualityShiftAtOrAboveTier` が上を含む合計なので自動で満たす）。
- R5: ダイ表の良品合計と各Lv以上の累積率を、下位表のそれぞれの最高値と比較する。Lv2以降の表は該当Lvの単独率も直下の表と比較する。許容差を超える低下とfloatの丸め幅を超える良品合計100%超過を検出し、レシピ・対象の表・確率を示して起動を止める。
- R6: 旧Mod DLLが呼ぶ `DicingRates` の公開引数型を保つ。
- やらないこと: 露光（EUV）の品質の効き方、損失率の式、表の数値、マスタ・スキーマの変更。

## Global Constraints

- AGENTS.md のコメント規約（日英2行）、200行/ファイル、`Func<>`禁止、partial禁止、デフォルト引数禁止。
- 汎用基盤（MachineModuleEffect）にはダイシングの語彙を入れない。Lv 別合計の問い合わせだけを足す。

## 設計検査記録

- 配置検査（spec-architecture-review Phase 1〜2.5）: 実施済み / 違反0件・修正0件 / 既存の唯一の入口 CleanRoomRoleRates と共通集計 MachineModuleEffect への追加で前例どおり
- Phase 2.6（型閉包・重複・ADR矛盾）: 実施済み / 強0・弱0・第3バケツ0 / 発火なし

---

### Task 1: Lv別に逓減する式と配線・テスト

**Files:**
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/Machine/Module/MachineModuleEffect.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/CleanRoom/Machine/Yield/ChipYieldFormula.cs`
- Modify: `moorestech_server/Assets/Scripts/Game.Block/Blocks/CleanRoom/Machine/OutputRewrite/CleanRoomRoleRates.cs`
- Modify: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/CleanRoomYield/ChipYieldFormulaTest.cs`
- Modify: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/CleanRoomYield/ChipYieldSaturationCurveTest.cs`
- Modify: `moorestech_server/Assets/Scripts/Tests/UnitTest/Game/CleanRoomYield/CleanRoomRoleRatesTest.cs`

**Interfaces:**
- Produces:
  - `internal float MachineModuleEffect.QualityShiftAtOrAboveTier(int tier)` — tier 以上の品質モジュールの EffectValue×個数の合計（下限0）。
  - `internal static double[] ChipYieldFormula.TierMixedFullModuleRates(IReadOnlyList<(IReadOnlyList<float> levelRates, float failedRate, double approachWeight)> weightedTiers, out double mixedFailedRate)` — 添字0が Lv1。w_1 が0なら最下位 Lv の表をそのまま返す（重み0で使われない）。
  - `ChipYieldFormula.DicingRates` の十分入れた側の表の型を `IReadOnlyList<double> fullModuleLevelRates, double fullModuleFailedRate` に変える（他の引数は同じ）。

- [x] **Step 1: MachineModuleEffect に装着順の品質効果を持たせる**

Aggregate の Quality 分岐で初めてリストを確保し、`(tier, effectValue * count)` を装着順に格納する。品質無しは共有の空配列を使う。`QualityShift` は全 Lv を対象に同じ集計を呼び出す。

```csharp
internal float QualityShiftAtOrAboveTier(int tier)
{
    var sum = 0f;
    foreach (var (moduleTier, effect) in _qualityShifts) if (tier <= moduleTier) sum += effect;
    return Math.Max(sum, 0f);
}
```

- [x] **Step 2: ChipYieldFormula に表の混ぜ合わせを足し、DicingRates の十分入れた側を double にする**

```csharp
internal static double[] TierMixedFullModuleRates(
    IReadOnlyList<(IReadOnlyList<float> levelRates, float failedRate, double approachWeight)> weightedTiers,
    out double mixedFailedRate)
```

内部の `DicingRates` は各表に束ねた品質効果から近づき度を求め、上記の関数で表を混ぜてから既存の損失と振り分けを計算する。

- [x] **Step 3: CleanRoomRoleRates.Dicing を差し替える**

役割から各 Lv の表を取得し、その Lv 以上の品質効果の合計と束ねて `ChipYieldFormula.DicingRates` へ渡す。`qualityTier = Math.Min(HighestQualityModuleTier, DieLevelCount)` は抽選記録に使う。

- [x] **Step 4: テスト**

- ChipYieldFormulaTest: Tier1Levels/Tier1Failed/tier2Levels を double にして既存の期待値のまま通す。`TierMixedFullModuleRates` の検査を足す（重み[1,0,...]で Lv1 表そのもの、[0.8,0.4,0..]で Lv1:Lv2 表が 1:1、全0で Lv1 表）。
- ChipYieldSaturationCurveTest: 補助関数で Lv 別個数（`(int tier, int count)[]`）から装着スロットを組み、`MachineModuleEffect.Aggregate` と `CleanRoomRoleRates.Dicing` に通す。新テスト `ReplacingLowerTierWithUpperRaisesUpperLevelWithShrinkingGainsTest`: クラスC・Lv1×(9−k)+Lv2×k で Lv2 チップ（ウェハー1枚あたり）が k=0..9 で厳密に増え、増分が非増加、k=1 で 0.2125±5e-4、k=9 で 0.6563±5e-4。Lv3 でも同じ（Lv2×9 から Lv3 へ）。
- CleanRoomDieTableRegressionTest: 良品合計と各Lv以上の合計率、上位表の対応Lvの単独率の低下を検出する。段数に応じた許容差の累積、累積率の比較境界、丸め幅を超える良品率100%超過も確認する。
- CleanRoomRoleRatesTest: 新テスト `MixedTierModulesMixTablesByWeightGapTest`: クラスA(倍率1・損失0)・TestQualityModule(Lv1, 1.0)×1 + TestQualityFractionalModule(Lv2, 0.4)×1 → [0.378894, 0.273148, 0.032968, 0.314990]、qualityTier 2。

- [x] **Step 5: コンパイルとテスト**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "CleanRoom|ChipYield|MachineModule"`
結果はコンパイルエラー0件、対象テスト325件成功・失敗0件・スキップ0件。Unity の結果 XML で混在時の応答、逓減カーブ、ダイ表の比較境界、旧Mod DLLの公開APIを確認した。

- [x] **Step 6: コミット**

### Task 2: 必ずmoores-code-reviewスキルで全ブランチレビューを実行すること（自動実行・ゴール文言による省略不可）

### Task 3: セッション終了可能状態にすること

pr-createスキルでPRを作成し、masterとのコンフリクトがあればmasterをマージして解消・コンパイル確認のうえpushする。全作業がコミット・push済みで、このセッションをそのまま閉じてもPRがマージ可能な状態になっていることを確認して終える。

## 判断記録（ADR）

- 設計: docs/adr/0110-dicing-quality-tiers-saturate-per-tier.md、.decisions/2026-12-02-ダイシングの上位品質モジュールはLv別に逓減しながら効かせる.md
- unityプレイ録画テストは入れない: 変わるのはダイシングの確率の数値だけで、抽選・機械UIの経路・入力・表示の仕組みは変えない。確率は抽選と表示が共有する CleanRoomRoleRates のユニットテストで確かめる（agent前提）。
- 実装はこのセッションで行う（§1.7 対象外の小さな変更）。
