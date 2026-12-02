# ダイシング上位品質モジュールのLv別逓減 Implementation Plan

> **For the controller session (実装を担うsubagentはこのブロックを無視してよい):** このplanの実行は moores-subagent-driven-development スキルが担う。実行モード（規模ゲート未満の単一subagent実装モード／閾値超のタスクごと派遣）は同スキルの規模ゲートに従って決める。ステップはチェックボックス（`- [ ]`）記法で書く。

**Goal:** ダイシングで LvK のチップの伸びを「LvK 以上の品質モジュールの効き」の逓減カーブで決め、上位 Lv を1個入れただけで表がまるごと切り替わる跳ねをなくす。

**Architecture:** `MachineModuleEffect` が Lv 別の品質効果合計を持ち、「LvK 以上の合計」を返す。`CleanRoomRoleRates.Dicing` が Lv ごとの近づき度 w_K を出し、`ChipYieldFormula.TierMixedFullModuleRates` が各 Lv の表を (w_K − w_{K+1}) ÷ w_1 で混ぜて「十分入れた状態の表」を作り、既存の `ChipYieldFormula.DicingRates`（モジュール無しとの混ぜ方・損失）へ w_1 と一緒に渡す。抽選と機械UIは CleanRoomRoleRates を共有するので両方に効く。

**Tech Stack:** Unity C# / NUnit / uloop

## Requirements

- R1: LvK のチップの伸びは LvK 以上の品質モジュールの効き合計 q_K から w_K = 1 − exp(−q_K × 部屋倍率 ÷ qualityApproachScale) で決まり、1個ごとに伸び幅が小さくなる。受け入れ: 品質Lv1×9（v8・クラスC）の k 個を Lv2 に替えたとき Lv2 チップ（ウェハー1枚あたり）が k=0..9 で単調増加し、増分が単調非増加。k=1 で約21.3%。
- R2: 同じ Lv だけを入れたときの値は今と同じ。受け入れ: 既存の ChipYieldSaturationCurveTest・CleanRoomRoleRatesTest の期待値が変わらず通る。
- R3: 品質ゲート（入れた最高 Lv より上の表は出ない）と、抽選記録の `qualityTier`（最高 Lv）は変えない。セーブ形式は変えない。
- R4: 表のある最上位 Lv の w にはそれより上の Lv のモジュールも含める（`QualityShiftAtOrAboveTier` が上を含む合計なので自動で満たす）。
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
  - `public float MachineModuleEffect.QualityShiftAtOrAboveTier(int tier)` — tier 以上の品質モジュールの EffectValue×個数の合計（下限0）。
  - `public static double[] ChipYieldFormula.TierMixedFullModuleRates(IReadOnlyList<double> approachWeightAtOrAboveTier, IReadOnlyList<IReadOnlyList<float>> tierLevelRates, IReadOnlyList<float> tierFailedRates, out double mixedFailedRate)` — 添字0が Lv1。w_1 が0なら最下位 Lv の表をそのまま返す（重み0で使われない）。
  - `ChipYieldFormula.DicingRates` の十分入れた側の表の型を `IReadOnlyList<double> fullModuleLevelRates, double fullModuleFailedRate` に変える（他の引数は同じ）。

- [ ] **Step 1: MachineModuleEffect に Lv 別合計を持たせる**

Aggregate の Quality 分岐で `qualityByTier[module.Tier] += module.EffectValue * count`（`Dictionary<int, float>`）を集め、コンストラクタで `_qualityShiftByTier` に保持する。

```csharp
// tier以上の品質効果合計
// Summed quality effect of modules at or above the tier
public float QualityShiftAtOrAboveTier(int tier)
{
    var sum = 0f;
    foreach (var (moduleTier, effect) in _qualityShiftByTier) if (tier <= moduleTier) sum += effect;
    return Math.Max(sum, 0f);
}
```

- [ ] **Step 2: ChipYieldFormula に表の混ぜ合わせを足し、DicingRates の十分入れた側を double にする**

```csharp
public static double[] TierMixedFullModuleRates(IReadOnlyList<double> approachWeightAtOrAboveTier, IReadOnlyList<IReadOnlyList<float>> tierLevelRates, IReadOnlyList<float> tierFailedRates, out double mixedFailedRate)
{
    var tierCount = tierLevelRates.Count;
    var levelCount = tierLevelRates[0].Count;
    var mixed = new double[levelCount];
    mixedFailedRate = 0d;
    var lowestWeight = approachWeightAtOrAboveTier[0];
    for (var tierIndex = 0; tierIndex < tierCount; tierIndex++)
    {
        var upperWeight = tierIndex + 1 < tierCount ? approachWeightAtOrAboveTier[tierIndex + 1] : 0d;
        // silent-ok: 品質モジュール無しは十分入れた側の重みが0で表は使われない / 機械UIにはモジュール無しの表がそのまま出る
        var share = lowestWeight <= 0d ? (tierIndex == 0 ? 1d : 0d) : (approachWeightAtOrAboveTier[tierIndex] - upperWeight) / lowestWeight;
        for (var level = 0; level < levelCount; level++) mixed[level] += tierLevelRates[tierIndex][level] * share;
        mixedFailedRate += tierFailedRates[tierIndex] * share;
    }
    return mixed;
}
```

- [ ] **Step 3: CleanRoomRoleRates.Dicing を差し替える**

```csharp
var dieTables = role.Dicing.QualityTierDieTables;
var topTier = role.DieLevelCount;
var weights = new double[topTier];
var tierLevelRates = new IReadOnlyList<float>[topTier];
var tierFailedRates = new float[topTier];
for (var tier = 1; tier <= topTier; tier++)
{
    weights[tier - 1] = ChipYieldFormula.ApproachWeight(moduleEffect.QualityShiftAtOrAboveTier(tier), classYield.QualityMultiplier, role.Dicing.QualityApproachScale);
    tierLevelRates[tier - 1] = dieTables[tier].LevelRates;
    tierFailedRates[tier - 1] = dieTables[tier].FailedRate;
}
var fullModuleRates = ChipYieldFormula.TierMixedFullModuleRates(weights, tierLevelRates, tierFailedRates, out var fullModuleFailedRate);
var levelRates = ChipYieldFormula.DicingRates(noModuleTable.LevelRates, noModuleTable.FailedRate, fullModuleRates, fullModuleFailedRate, classYield.DieLossRate, role.Dicing.MaxLossReduction, weights[0], out var lossRate, out var failedRate);
```

`qualityTier = Math.Min(HighestQualityModuleTier, DieLevelCount)` は抽選記録用にそのまま残す。

- [ ] **Step 4: テスト**

- ChipYieldFormulaTest: Tier1Levels/Tier1Failed/tier2Levels を double にして既存の期待値のまま通す。`TierMixedFullModuleRates` の検査を足す（重み[1,0,...]で Lv1 表そのもの、[0.8,0.4,0..]で Lv1:Lv2 表が 1:1、全0で Lv1 表）。
- ChipYieldSaturationCurveTest: 補助関数を Lv 別個数（`(int tier, int count)[]`）から本番と同じ順（ApproachWeight→TierMixedFullModuleRates→DicingRates）で計算する形にし、既存テストを通す。新テスト `ReplacingLv1WithLv2RaisesLv2WithShrinkingGainsTest`: クラスC・Lv1×(9−k)+Lv2×k で Lv2 チップ（ウェハー1枚あたり）が k=0..9 で厳密に増え、増分が非増加、k=1 で 0.2130±5e-4、k=9 で 0.6556±5e-4。Lv3 でも同じ（Lv2×9 から Lv3 へ）。
- CleanRoomRoleRatesTest: 新テスト `MixedTierModulesMixTablesByWeightGapTest`: クラスA(倍率1・損失0)・TestQualityModule(Lv1, 1.0)×1 + TestQualityFractionalModule(Lv2, 0.4)×1 → [0.378894, 0.273148, 0.032968, 0.314990]、qualityTier 2。

- [ ] **Step 5: コンパイルとテスト**

Run: `uloop compile --project-path ./moorestech_client` → `uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "CleanRoom|ChipYield|MachineModule"`
Expected: ErrorCount 0 / 全PASS

- [ ] **Step 6: コミット**

### Task 2: 必ずmoores-code-reviewスキルで全ブランチレビューを実行すること（自動実行・ゴール文言による省略不可）

### Task 3: セッション終了可能状態にすること

pr-createスキルでPRを作成し、masterとのコンフリクトがあればmasterをマージして解消・コンパイル確認のうえpushする。全作業がコミット・push済みで、このセッションをそのまま閉じてもPRがマージ可能な状態になっていることを確認して終える。

## 判断記録（ADR）

- 設計: docs/adr/0110-dicing-quality-tiers-saturate-per-tier.md、.decisions/2026-12-02-ダイシングの上位品質モジュールはLv別に逓減しながら効かせる.md
- unityプレイ録画テストは入れない: 変わるのはダイシングの確率の数値だけで、抽選・機械UIの経路・入力・表示の仕組みは変えない。確率は抽選と表示が共有する CleanRoomRoleRates のユニットテストで確かめる（agent前提）。
- 実装はこのセッションで行う（§1.7 対象外の小さな変更）。
