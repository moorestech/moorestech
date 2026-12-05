# 録画プレイテストをストーリーなしで起動する Implementation Plan

> **For the controller session (実装を担うsubagentはこのブロックを無視してよい):** このplanの実行は moores-subagent-driven-development スキルが担う。実行モード（規模ゲート未満の単一subagent実装モード／閾値超のタスクごと派遣）は同スキルの規模ゲートに従って決める。ステップはチェックボックス（`- [ ]`）記法で書く。

**Goal:** プレイテストの起動入口でストーリー（スキット）の自動発火を止め、録画が操作できるゲーム画面から始まるようにする。ストーリー自体を確かめるシナリオだけが、ファイル内の宣言行でストーリーを流して起動する。

**Architecture:** 既存のデバッグ設定 `DebugConst.SkitPlaySettingsKey`（true で `SkitFireManager.PlaySkit` が発火しない）を、プレイテスト共通の起動準備 `PlaytestBootLifecycle.PrepareCommonBootSession` で隔離 debug cache へ書く。書く値は起動入口 `PlaytestBoot.PrepareAndEnterPlayMode` / `PrepareWorldAndEnterPlayMode` の新しい引数 `playStory` で決まり、`run-scenario.sh` がシナリオファイルの宣言行 `// playtest-boot: play-story` を PlayMode 起動前に読んで渡す。開幕スキットはゲーム初期化（シナリオ投入より前）で発火するため、実行オプション（`PlaytestRunOptions`）では間に合わない。発火には触らず Runner がスキット終了を待ってから録画を始める受け身の案は、途中のチャレンジ達成時・吹き出しのストーリーが残るため、ユーザー裁定「ストーリーを一切流さない」（ADR 0112 の却下案）で退けた。

**Tech Stack:** Unity 6000.3.9f1 / C#（Client.Playtest asmdef, Editor 専用）/ bash（録画プレイテストスキルの scripts）/ NUnit（Client.Tests）

## Requirements

1. 宣言行の無いシナリオを `run-scenario.sh` で実行すると、開幕・途中のチャレンジ達成時・吹き出し会話（背景スキット）のどのストーリーも発火しない。受け入れ: 録画あり実行の result.json Timeline の先頭から、`SkitPresentationStateStore.Instance.GetCurrent()` の Mode が `none`（または null）で UI 状態が `GameScreen`。recording.mp4 の 0.5 秒時点のフレームがゲーム画面（宇宙船・会話ウィンドウが映らない）。
2. 録画しない実行（`Record = false`）も 1 と同じ起動になる。受け入れ: 録画なし実行でも 1 と同じ Mode/UI 状態。
3. シナリオファイルに行 `// playtest-boot: play-story`（行全体がこの文字列。末尾の空白・CR は許す）があるときだけ、ストーリーを流して起動する。受け入れ: `misc/skit-opening-world-hidden.cs` が宣言行付きで成功する。
4. 固定world起動（`PLAYTEST_WORLD_DIRECTORY` 等の3変数）も同じ宣言で決まる（今までは常に止めていた）。受け入れ: `boot-code-test.sh` の world ケース。
5. 開発者の通常の PlayMode（プレイテスト入口を通らない起動）と開発者自身の debug 設定は変わらない。受け入れ: 書き込みは `PlaytestPaths.DebugCacheDirectory`（セッション専用 cache）だけに入る（既存テスト `PrepareWorldBootSession_mapMode別の隔離環境を構成する` の override 検査＋新テスト）。
6. シナリオに書かれた開幕スキップの呼び出し（`p.SkipOpeningSkit()`・`p.SkipOpeningSkitIfPlaying()`・`p.SkipOpeningSkitUntilLeftStory()`・`PlaytestSkitOps.SkipOpeningSkitIfPlaying(...)` の直接呼び出し・`skitStore.TrySkip` の手書きループ）と、自動発火スキットの終わりを待つだけの待機は、宣言行付きのシナリオを除き全て消す。受け入れ: Task 3 の grep が 0 件。
7. 使われなくなった DSL（`PlaytestDriver.SkipOpeningSkit`・`SkipOpeningSkitUntilLeftStory`、`PlaytestSkitOps.SkipOpeningSkit`・`SkipOpeningSkitUntilLeftStory`、対応する `PlaytestSkitDriver` のメソッドと定数）は削除する。`SkipOpeningSkitIfPlaying` は宣言行付きの `uitk/stage2/uitk-hud.cs`・`tutorial-opening-log-challenge.cs` と EditModeInPlayingTest 5 本が使うので残す。ただし DSL の `p.SkipOpeningSkitIfPlaying()` は、ストーリーなしで起動した実行（セッションに記録した起動時の選択で判定）で呼ばれたら待たずに理由つきの例外で落とす（他ブランチから入る古い書き方のシナリオが、ストーリーの代わりに 10 秒の静止を黙って録画するのを防ぐ）。受け入れ: Task 5 Step 6。`PlaytestSkitOps.SkipOpeningSkitIfPlaying` の直呼び（EditModeInPlayingTest）は変えない。
8. スキルの文書（SKILL.md・references・`docs/playtest-dsl.md`）から「`SetupDebugEnvironment` 直後に `SkipOpeningSkit()`」の定型を消し、宣言行の書き方を載せる。
- やらないこと: EditModeInPlayingTest（`PlaytestBoot` を通らない）の開幕スキット扱いは変えない。過去の plan（`docs/superpowers/plans/` の既存ファイル）は書き換えない。ゲーム本体の `SkitFireManager` は変えない。

## Global Constraints

- 1 ファイル 200 行未満（199 行以下）。`PlaytestBootLifecycle.cs` は現在 199 行なので、このplanの変更で行数を増やさない（Task 1 は差し引き 0 行）。`run-scenario.sh` は現在 197 行。
- 1 ディレクトリ 10 ファイルまで。`moorestech_client/Assets/Scripts/Client.Tests/Playtest/` は既に 11 ファイルなので新しいテストファイルを足さず、既存の `PlaytestBootLifecycleTest.cs` に足す。
- デフォルト引数禁止。引数を足したら全呼び出し側を直す。
- コメントは日本語 1 行 → 英語 1 行の 2 行セット。
- `.meta` を手で作らない。`.cs` を変えたら `uloop compile --project-path ./moorestech_client` で ErrorCount 0 を確かめる。
- try-catch・`Func<>`・partial を使わない。
- 作業場所: `/Users/sakastudio/hermes-agent/data/worktrees/moorestech/playtest-auto-skip-opening-skit`（ブランチ `feat/playtest-auto-skip-opening-skit`）。最初に `pwd` で確かめる。
- シェルスクリプトは bash。macOS（BSD）と Ubuntu（CI）の両方で動く書き方にする（`grep -E`・`[[:space:]]` を使い、GNU 専用の `grep -P` を使わない）。

## 設計検査記録

- 配置検査（spec-architecture-review Phase 1〜2.5）: 実施済み / 違反0件・修正0件 / 前例（PlaytestBootLifecycle の隔離 cache 書き込み・fixed-world-environment.sh）どおり。死活表と受け身の案との比較を本文へ追記
- Phase 2.6（型閉包・重複・ADR矛盾）: 実施済み / 強1・弱1・第3バケツ1 / 強=ADR の宣言対象列挙に uitk-hud.cs が抜け→ADR 側を修正。弱=見える差なし→据え置き（判断記録）。第3バケツ=StandaloneTerrainQaBootstrap の同役割処理を PR 本文の「本PR外のリファクタ提案」へ

## 死活表（計画後にシナリオを書く人・開発者の操作が生きるか）

| 操作 | 計画後 | 根拠 |
|---|---|---|
| シナリオの `p.SkipOpeningSkit()`・`p.SkipOpeningSkitUntilLeftStory()`・`PlaytestSkitOps.SkipOpeningSkit` | 消える（意図どおり） | ストーリーが出ないので不要。未マージの他ブランチのシナリオが使っていればコンパイルエラー（run-scenario.sh が exit 2 で理由を出す） |
| `p.SkipOpeningSkitIfPlaying()` | 宣言付きシナリオでだけ使える | ストーリーなしの起動で呼ぶと理由つきの例外で即座に落ちる（10 秒の空待ちを黙って録画しないため） |
| EditModeInPlayingTest 5 本の `PlaytestSkitOps.SkipOpeningSkitIfPlaying` | 残る | `PlaytestBoot` を通らないので抑止の対象外。直呼びは変えない |
| 宣言なしのシナリオでチャレンジ達成時・吹き出しのストーリーを見る | 出なくなる（ユーザー裁定） | ADR 0112「ストーリーを一切流さない」。宣言行を書けば元どおり |
| 固定world起動でストーリーを流す | 新たにできる | 常時 true の行を消し、宣言で決めるため |
| EDC で直接 `PlaytestBoot.PrepareAndEnterPlayMode(dir, true)` を呼ぶ | 第 3 引数が必須になる | 呼ぶ人が bool を明示する。文書は Task 4 で直す |
| `winunity play`・`exhibition-mode-run.sh` | 引き継ぐ | どちらも run-scenario.sh を通る（`~/bin/winunity` 8 行目） |
| 開発者の通常の PlayMode・デバッグシートの値 | 変わらない | 書き込みはセッション専用 cache だけ |
| デバッグシートの SkitPlaySettings の値をプレイテストへ引き継ぐ | 引き継がなくなる | 判断記録参照（宣言で必ず決める） |

---

## File Structure

| ファイル | 責務 | 変更 |
|---|---|---|
| `moorestech_client/Assets/Scripts/Client.Playtest/PlaytestBoot.cs` | PlayMode 起動の公開入口（EDC から呼ぶ） | 2 入口に `bool playStory` を足して中央準備へ渡す |
| `moorestech_client/Assets/Scripts/Client.Playtest/PlaytestBootLifecycle.cs` | 起動準備・セッション隔離の中央処理 | `PrepareCommonBootSession` が `playStory` から `SkitPlaySettingsKey` を書く。固定world側の常時 true を消す |
| `moorestech_client/Assets/Scripts/Client.Tests/Playtest/PlaytestBootLifecycleTest.cs` | 起動準備のテスト | 呼び出しに引数を足し、ストーリー可否のテストを足す |
| `moorestech_client/Assets/Scripts/Client.Tests/Playtest/PlaytestBootEnvironmentTest.cs` | 固定world環境のテスト | 呼び出しに引数を足す |
| `.agents/skills/unity-playmode-recorded-playtest/scripts/boot-code.sh`（新規） | シナリオの宣言行と固定world指定から起動コード片を組み立てる | 新規 |
| `.agents/skills/unity-playmode-recorded-playtest/scripts/run-scenario.sh` | シナリオ一発実行 | 起動コード片の組み立てを boot-code.sh へ移す |
| `.agents/skills/unity-playmode-recorded-playtest/scripts/tests/boot-code-test.sh`（新規） | boot-code.sh の自己テスト | 新規 |
| `.github/workflows/playtest-runner-selftest.yml` | ランナー自己テストの CI | boot-code-test.sh を足す |
| `.agents/skills/unity-playmode-recorded-playtest/scenarios/**/*.cs` | シナリオ | スキップ呼び出しの削除・宣言行の追加 |
| `moorestech_client/Assets/Scripts/Client.Playtest/PlaytestDriver.cs`・`PlaytestSkitDriver.cs`・`Operations/Ui/PlaytestSkitOps.cs` | DSL | 使われなくなった開幕スキップ API を削除 |
| `.agents/skills/unity-playmode-recorded-playtest/SKILL.md`・`references/write-scenario.md`・`references/run-scenario.md`・`references/place-blocks-via-ui.md`・`references/hotbar-driven-systems.md`・`docs/playtest-dsl.md` | 文書 | 定型の削除と宣言行の説明 |

---

### Task 1: 起動入口にストーリー可否を足す（C#）

**Files:**
- Modify: `moorestech_client/Assets/Scripts/Client.Playtest/PlaytestBoot.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Playtest/PlaytestBootLifecycle.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Tests/Playtest/PlaytestBootLifecycleTest.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Tests/Playtest/PlaytestBootEnvironmentTest.cs`

**Interfaces:**
- Produces（Task 2 の起動コード片がこの形で呼ぶ）:
  - `public static string PlaytestBoot.PrepareAndEnterPlayMode(string serverDirectory, bool noSave, bool playStory)`
  - `public static string PlaytestBoot.PrepareWorldAndEnterPlayMode(string serverDirectory, string worldDirectory, string mapMode, int seed, bool playStory)`
  - `internal static void PlaytestBootLifecycle.PrepareLegacyBootSession(string serverDirectory, bool noSave, bool playStory)`
  - `internal static void PlaytestBootLifecycle.PrepareWorldBootSession(string serverDirectory, string worldDirectory, string mapMode, int seed, bool playStory)`
  - `private static void PlaytestBootLifecycle.PrepareCommonBootSession(string serverDirectory, bool playStory)`
- 意味: `playStory == false` のとき隔離 debug cache の `DebugConst.SkitPlaySettingsKey` を true（流さない）、true のとき false を書く。

- [x] **Step 1: `PlaytestBoot.cs` の 2 入口に引数を足す**

```csharp
        public static string PrepareAndEnterPlayMode(string serverDirectory, bool noSave, bool playStory)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return AlreadyPlayingReply;

            PlaytestBootLifecycle.PrepareLegacyBootSession(serverDirectory, noSave, playStory);
            EnterPlayMode();
            return PlaytestPaths.SessionDirectory;
        }

        public static string PrepareWorldAndEnterPlayMode(string serverDirectory, string worldDirectory, string mapMode, int seed, bool playStory)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return AlreadyPlayingReply;
            if (string.IsNullOrWhiteSpace(serverDirectory)) return "ERROR: server directory is required";
            if (string.IsNullOrWhiteSpace(worldDirectory)) return "ERROR: world directory is required";
            if (string.IsNullOrWhiteSpace(mapMode)) return "ERROR: map mode is required";

            PlaytestBootLifecycle.PrepareWorldBootSession(serverDirectory, worldDirectory, mapMode, seed, playStory);
            EnterPlayMode();
            return PlaytestPaths.SessionDirectory;
        }
```

- [x] **Step 2: `PlaytestBootLifecycle.cs` を直す（差し引き 0 行）**

`PrepareLegacyBootSession` の署名を `(string serverDirectory, bool noSave, bool playStory)` にし、末尾の `PrepareCommonBootSession(serverDirectory);` を `PrepareCommonBootSession(serverDirectory, playStory);` にする。

`PrepareWorldBootSession` の署名を `(string serverDirectory, string worldDirectory, string mapMode, int seed, bool playStory)` にし、`PrepareCommonBootSession(serverDirectory);` を `PrepareCommonBootSession(serverDirectory, playStory);` にする。

`ConfigureFixedWorldDebugSettings` から次の 1 行を消す（可否は共通準備が書くため）:

```csharp
            DebugParameters.SaveBool(DebugConst.SkitPlaySettingsKey, true);
```

`PrepareCommonBootSession` を次の形にする（コメント 1 組を書き換え、`SaveBool` を 1 行足す）:

```csharp
        private static void PrepareCommonBootSession(string serverDirectory, bool playStory)
        {
            SessionState.SetBool(PendingBootKey, true);

            // IngameDebugConsole等のPlaytestノイズを防ぐためdebug object生成を止める
            // Stop debug object creation to prevent playtest noise such as IngameDebugConsole
            SessionState.SetBool("DebugObjectsBootstrap_Disabled", true);

            // DSLセッションには開始ゲートへ応答する者が居ない。印を置いてゲートを出さずに進ませる
            // A DSL session has nobody to answer the start gates, so the mark lets the boot proceed without showing them
            PlaytestStartGateBypass.Apply();
            PlaytestPaths.ResetSession();

            // セッション専用cacheへ切り替えてからmasterパスと、初期化で発火するストーリーの可否（SkitPlaySettingsはtrueで止める）を書く
            // Switch to a session-local cache, then write the master path and whether init-fired stories play (SkitPlaySettings true suppresses)
            DebugParametersCacheDirectory.CopyDefaultTo(PlaytestPaths.DebugCacheDirectory);
            DebugParametersCacheDirectory.SetOverride(PlaytestPaths.DebugCacheDirectory);
            DebugParameters.SaveBool(DebugConst.SkitPlaySettingsKey, !playStory);
            if (!string.IsNullOrEmpty(serverDirectory))
                DebugParameters.SaveString(ServerDirectory.DebugServerDirectorySettingKey, serverDirectory);
        }
```

書き終えたら `wc -l` で 199 行以下を確かめる。

- [x] **Step 3: テストの呼び出しを直し、ストーリー可否のテストを足す**

`PlaytestBootLifecycleTest.cs` の `PrepareWorldBootSession(...)` / `PrepareLegacyBootSession(...)` の全呼び出し（42・69・83・116・132 行付近）の末尾に `, false` を足す。`PlaytestBootEnvironmentTest.cs` 29 行付近の `PrepareWorldBootSession(` 呼び出しにも末尾 `, false` を足す。`PrepareWorldBootSession_mapMode別の隔離環境を構成する` の `SkitPlaySettingsKey` が `Is.True` の assert はそのまま残す（`false` を渡すので true のまま）。

`PrepareLegacyBootSession_固定ワールド注入を購読しない` の直後に次を足す（ファイルが 199 行以下に収まることを `wc -l` で確かめる）:

```csharp
        [TestCase(false, true)]
        [TestCase(true, false)]
        public void Prepare両入口_ストーリー可否を隔離cacheへ書く(bool playStory, bool expectedSuppressed)
        {
            // 開幕スキットはシナリオより前に発火するので、起動準備の時点で可否を書く
            // The opening skit fires before the scenario, so boot preparation writes the choice
            PlaytestBootLifecycle.PrepareLegacyBootSession("/master/server_v8", true, playStory);
            Assert.That(DebugParameters.GetValueOrDefaultBool(DebugConst.SkitPlaySettingsKey), Is.EqualTo(expectedSuppressed));
            PlaytestBootLifecycle.HandlePlayModeStateChanged(PlayModeStateChange.EnteredEditMode);
            PlaytestBootLifecycle.PrepareWorldBootSession("/master/server_v8", "/tmp/fixed-world", WorldMapMode.Generated, 0, playStory);
            Assert.That(DebugParameters.GetValueOrDefaultBool(DebugConst.SkitPlaySettingsKey), Is.EqualTo(expectedSuppressed));
        }
```

- [x] **Step 4: コンパイルしテストを実行する**

Run:
```bash
uloop compile --project-path ./moorestech_client
uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value "Client.Tests.Playtest.PlaytestBoot"
```
Expected: ErrorCount 0 / 全 PASS（`PublicEntrypoints_中央準備処理へ委譲する` も PASS のまま）

- [x] **Step 5: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Playtest/PlaytestBoot.cs moorestech_client/Assets/Scripts/Client.Playtest/PlaytestBootLifecycle.cs moorestech_client/Assets/Scripts/Client.Tests/Playtest/PlaytestBootLifecycleTest.cs moorestech_client/Assets/Scripts/Client.Tests/Playtest/PlaytestBootEnvironmentTest.cs
git commit -m "プレイテストの起動入口でストーリーの自動発火を止め、流すかを引数で選べるようにする"
```

### Task 2: run-scenario.sh がシナリオの宣言行を読んで起動入口へ渡す

**Files:**
- Create: `.agents/skills/unity-playmode-recorded-playtest/scripts/boot-code.sh`
- Modify: `.agents/skills/unity-playmode-recorded-playtest/scripts/run-scenario.sh`
- Create: `.agents/skills/unity-playmode-recorded-playtest/scripts/tests/boot-code-test.sh`
- Modify: `.github/workflows/playtest-runner-selftest.yml`

**Interfaces:**
- Consumes: Task 1 の `PlaytestBoot.PrepareAndEnterPlayMode(string, bool, bool)`・`PrepareWorldAndEnterPlayMode(string, string, string, int, bool)`
- Produces: `build_boot_code <master_dir> <play_story:true|false> <fixed_world_boot:true|false>`（標準出力に起動コード片）、`scenario_play_story_literal <scenario_body>`（`true` / `false` を出力）、定数 `PLAY_STORY_DECLARATION='// playtest-boot: play-story'`、`csharp_quote <s>`（run-scenario.sh から移す）

- [x] **Step 1: `boot-code.sh` を作る**

```bash
#!/bin/bash
# 開幕スキットはシナリオ投入前に発火するため、宣言は PlayMode 起動前に読む
# Read the declaration before PlayMode starts, since the opening skit fires before scenario injection

PLAY_STORY_DECLARATION='// playtest-boot: play-story'

csharp_quote() { python3 -c 'import json,sys; print(json.dumps(sys.argv[1]))' "$1"; }

# 確定済みの本文を調べる。宣言行は末尾の空白と CR を許容する
# Check the captured body, allowing trailing whitespace and CR on the declaration line
scenario_play_story_literal() {
    local declaration_status
    if grep -E "^${PLAY_STORY_DECLARATION}[[:space:]]*$" <<< "$1" >/dev/null; then
        echo true
    else
        declaration_status=$?
        if [[ "$declaration_status" -ne 1 ]]; then
            return "$declaration_status"
        fi
        echo false
    fi
}

# 固定worldの環境変数は呼び出し側で検証済み
# The caller has already validated the fixed-world environment variables
build_boot_code() {
    local master_dir="$1" play_story="$2" fixed_world_boot="$3"
    local master_literal
    master_literal=$(csharp_quote "$master_dir") || return
    if [[ "$fixed_world_boot" == true ]]; then
        local world_literal map_mode_literal
        world_literal=$(csharp_quote "$PLAYTEST_WORLD_DIRECTORY") || return
        map_mode_literal=$(csharp_quote "$PLAYTEST_MAP_MODE") || return
        echo "using Client.Playtest; return PlaytestBoot.PrepareWorldAndEnterPlayMode($master_literal, $world_literal, $map_mode_literal, $PLAYTEST_SEED, $play_story);"
    else
        echo "using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode($master_literal, true, $play_story);"
    fi
}
```

- [x] **Step 2: `run-scenario.sh` を boot-code.sh へ寄せる**

`source "$SCRIPT_DIR/edc-client.sh"` の次の行に足す:

```bash
source "$SCRIPT_DIR/boot-code.sh"
```

64 行付近の `csharp_quote() { ... }` の定義行を消す（boot-code.sh へ移した）。

起動前にシナリオ本文を一度取得し、読めなければ理由とファイル名を出して終了する。本文から判定した値を起動コードとログで共有し、ready 後の EDC 投入にも確定済みの本文を渡す。

- [x] **Step 3: `boot-code-test.sh` を書く**

```bash
#!/bin/bash
# シナリオ宣言を従来起動と固定world起動の両方が反映することを確かめる
# Check that both boot paths honor the scenario declaration
set -eu

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
source "$SCRIPT_DIR/../boot-code.sh"
WORK_DIR="$(mktemp -d)"
trap 'rm -rf "$WORK_DIR"' EXIT

printf '// playtest-boot: play-story\nreturn null;\n' > "$WORK_DIR/declared.cs"
printf '// playtest-boot: play-story \t\r\nreturn null;\r\n' > "$WORK_DIR/declared-crlf.cs"
printf 'return null;\n' > "$WORK_DIR/plain.cs"
printf '    // mentions // playtest-boot: play-story\n// playtest-boot: play-story continues\nreturn null;\n' > "$WORK_DIR/mention.cs"
printf '    // playtest-boot: play-story\nreturn null;\n' > "$WORK_DIR/indented.cs"
printf '// playtest-boot: PLAY-STORY\nreturn null;\n' > "$WORK_DIR/uppercase.cs"

expect_equal() {
    if [[ "$2" != "$3" ]]; then
        printf 'FAIL: %s\n  expected: %s\n  actual:   %s\n' "$1" "$3" "$2" >&2
        exit 1
    fi
}

boot_code_for_fixture() {
    local play_story
    play_story=$(scenario_play_story_literal "$(cat "$1")")
    build_boot_code /m "$play_story" "$2"
}

expect_equal "legacy plain" "$(boot_code_for_fixture "$WORK_DIR/plain.cs" false)" 'using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode("/m", true, false);'
expect_equal "legacy declared" "$(boot_code_for_fixture "$WORK_DIR/declared.cs" false)" 'using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode("/m", true, true);'
expect_equal "legacy declared crlf" "$(boot_code_for_fixture "$WORK_DIR/declared-crlf.cs" false)" 'using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode("/m", true, true);'
expect_equal "legacy mention only" "$(boot_code_for_fixture "$WORK_DIR/mention.cs" false)" 'using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode("/m", true, false);'
expect_equal "indented declaration ignored" "$(scenario_play_story_literal "$(cat "$WORK_DIR/indented.cs")")" false
expect_equal "uppercase declaration ignored" "$(scenario_play_story_literal "$(cat "$WORK_DIR/uppercase.cs")")" false

export PLAYTEST_WORLD_DIRECTORY=/w PLAYTEST_MAP_MODE=generated PLAYTEST_SEED=7
expect_equal "world plain" "$(boot_code_for_fixture "$WORK_DIR/plain.cs" true)" 'using Client.Playtest; return PlaytestBoot.PrepareWorldAndEnterPlayMode("/m", "/w", "generated", 7, false);'
expect_equal "world declared" "$(boot_code_for_fixture "$WORK_DIR/declared.cs" true)" 'using Client.Playtest; return PlaytestBoot.PrepareWorldAndEnterPlayMode("/m", "/w", "generated", 7, true);'

echo "boot-code-test: OK"
```

- [x] **Step 4: CI に足す**

`.github/workflows/playtest-runner-selftest.yml` の `run: |` の最後（`exhibition-mode-run-test.sh` の次の行）に足す:

```yaml
          bash .agents/skills/unity-playmode-recorded-playtest/scripts/tests/boot-code-test.sh
```

- [x] **Step 5: 自己テストを全部回す**

Run:
```bash
S=.agents/skills/unity-playmode-recorded-playtest/scripts/tests
bash $S/boot-code-test.sh && bash $S/edc-client-test.sh && bash $S/run-scenario-compile-error-test.sh && bash $S/exhibition-mode-run-test.sh && bash $S/fixed-world-environment-test.sh
wc -l .agents/skills/unity-playmode-recorded-playtest/scripts/run-scenario.sh
```
Expected: 全て OK（終了コード 0）/ run-scenario.sh は 199 行以下

- [x] **Step 6: コミットする**

```bash
git add .agents/skills/unity-playmode-recorded-playtest/scripts/boot-code.sh .agents/skills/unity-playmode-recorded-playtest/scripts/run-scenario.sh .agents/skills/unity-playmode-recorded-playtest/scripts/tests/boot-code-test.sh .github/workflows/playtest-runner-selftest.yml
git commit -m "run-scenario.sh がシナリオの play-story 宣言を読み、起動入口へストーリー可否を渡す"
```

### Task 3: シナリオからスキップ呼び出しを消し、ストーリーを確かめるシナリオに宣言行を足す

**Files:**
- Modify: `.agents/skills/unity-playmode-recorded-playtest/scenarios/**/*.cs`（`grep -rlE 'SkipOpeningSkit|SkitPresentationStateStore|BackgroundSkitManager|UIStateEnum.Story' .agents/skills/unity-playmode-recorded-playtest/scenarios` が返す全ファイル。2026-12-05 時点でスキップ呼び出しは 158 ファイル）

**Interfaces:**
- Consumes: Task 2 の宣言行 `// playtest-boot: play-story`
- Produces: 宣言行付きシナリオ 5 本（`misc/skit-opening-world-hidden.cs`・`misc/skit-opening-spawn-relative-origin.cs`・`uitk/stage2/uitk-opening-hud.cs`・`uitk/stage2/uitk-hud.cs`・`tutorial-opening-log-challenge.cs`）。この 5 本以外は `p.SkipOpeningSkit*` を呼ばない

- [x] **Step 1: 宣言行を足す 5 本を確定する**

自動発火したスキットの**始まり**を待つ・前提にするシナリオが宣言の対象。次で候補を出し、各ファイルを読んで判定する:

```bash
S=.agents/skills/unity-playmode-recorded-playtest/scenarios
for f in $(grep -rlE 'SkitPresentationStateStore|BackgroundSkitManager|UIStateEnum.Story|IsPlayingSkit' $S); do grep -qE 'StartSkit|StartBackgroundSkit' $f || echo "$f"; done
```

判定の規則:
- `Until(... Mode != "none" ...)`・`Until(... == SkitPresentationData.BlockingMode ...)` のように、`StartSkit` を呼ばずにスキットが**始まる**のを待つ → 宣言行を足す（対象は上の 5 本。UI testid `blocking-skit` の出現待ちも含む）。`skitStore.TrySkip(...)` が受理されるまで回す手書きのスキップループは「始まり待ち」に数えない（飛ばす目的なので Step 3 で消す）
- `SkitManager.StartSkit`・`StartBackgroundSkit` で自分で起動するもの → 宣言不要（抑止は `SkitFireManager.PlaySkit` だけに効く）
- 自動発火スキットが**終わる**のを待つだけ（`Until(() => !backgroundSkit.IsPlayingSkit, ...)` 等）→ 宣言不要。待機は Step 3 で消す

列挙したもの以外に「始まりを待つ」シナリオが見つかったら、それにも宣言行を足し、判断記録に 1 行追記する。

- [x] **Step 2: 5 本の先頭コメントの直後に宣言行を足す**

各ファイルの冒頭の説明コメント（日英 2 行）の直後に、次の 3 行を足す（宣言行は行頭から書く。インデントしない）:

```csharp
// 開幕スキットの自動発火を確かめるので、ストーリーを流して起動する（run-scenario.sh が起動前に読む）
// This checks the auto-fired opening skit, so boot with stories playing (run-scenario.sh reads this before boot)
// playtest-boot: play-story
```

`misc/skit-opening-world-hidden.cs` と `misc/skit-opening-spawn-relative-origin.cs` にある「検証対象が開幕スキット…なのでSkipOpeningSkitは呼ばない」の日英 2 行は消す（宣言行が理由を担う）。`uitk-hud.cs` の `SkipOpeningSkitIfPlaying` は残す。`tutorial-opening-log-challenge.cs` は開幕スキットの出現を確認してから `SkipOpeningSkitIfPlaying` で飛ばす。

- [x] **Step 3: 残りのシナリオからスキップ呼び出しと終わり待ちを消す**

宣言行の無い全シナリオで次を消す:
- `await p.SkipOpeningSkit();`・`await p.SkipOpeningSkitIfPlaying();`・`await p.SkipOpeningSkitUntilLeftStory();`（`var rounds = await ...` の形も。`rounds` を後で使っていればその行も）
- `await PlaytestSkitOps.SkipOpeningSkitIfPlaying(...)`・`await Client.Playtest.Operations.Ui.PlaytestSkitOps.SkipOpeningSkitIfPlaying(...)`
- `skitStore.TrySkip(...)` で開幕スキットを飛ばす手書きループ（例: `await p.Until(() => { var s = skitStore.GetCurrent(); return s != null && skitStore.TrySkip(s.SessionId, s.SceneRevision).Ok; }, 30f, "開幕スキットのSkipインテントが受理される");` と直前の `p.Note("開幕スキットをSkipインテントで飛ばす")`、それだけに使う `var skitStore = ...`）。抑止後は `GetCurrent()` が Mode `none`（AllowedIntents 空）を返し `TrySkip` が通らないので、残すと 30 秒で必ず落ちる。既知の該当: `connect/electric-wire-normal-place-wire-shortage-via-ui.cs`・`connect/electric-wire-tool-isolated-place-via-ui.cs`・`connect/electric-wire-tool-pole-cycle-rotate-via-ui.cs`・`connect/electric-wire-tool-pole-ghost-hide-paths-check.cs`・`connect/electric-wire-tool-pole-ghost-visibility-check.cs`・`building/placement-guided-tutorials.cs`。ループ直後の `WaitUiState(GameScreen)` 等の到達待ちは残す
- `SkipOpeningSkitUntilLeftStory` を消すシナリオのうち、自分で `PlaytestGameViewOps.BringToFront()` を呼ばずにスクショを撮るもの（例: `uitk/stage5/uitk-stage5-compare.cs`）は、消した位置に `PlaytestGameViewOps.BringToFront();` を 1 行残す（Game View が裏タブのままだと古い画を撮るため。スキップの副作用として前面化していた）
- 条件付き（例: `else await p.SkipOpeningSkit();`）は、条件の意味を読んでスキップ側の分岐だけを消す
- 消した呼び出しの直前にある、開幕スキットを飛ばす理由だけを書いた日英コメント（例:「開幕スキット(Story)を表示中はホットバー入力が効かないためSkipインテントで飛ばし…」「開幕スキット中は Esc でポーズが開かないので…」「Game View を表へ出し、Story のままなら飛ばし直して…」「開幕スキットはデバッグ設定 SkitPlaySettings…で流れないことがあるので…」）
- 自動発火スキットが終わるのを待つだけの待機（`Until(() => !backgroundSkit.IsPlayingSkit, ...)` 等）と、それだけに使っていた変数・`using`
- `using` と、消した文でしか使っていなかった変数宣言は**残してよい**（シナリオは投入時にしかコンパイルされず、消し間違いが後日まで出ないため。残しても害は無い）。ただし `var skitStore = ...` のように消したループ専用の変数は、同じファイルの他の行で使っていないと grep で確かめられたときだけ消してよい

`p.Note(...)` のナレーションで「開幕スキットを飛ばす」と書いているものも消す。シナリオの他の処理は変えない。追加行は宣言5本、`BringToFront()`、既存の GameScreen 到達待ちを維持する最小の変更と説明の修正に限る。

- [x] **Step 4: 残りが無いことを確かめる**

Run:
```bash
S=.agents/skills/unity-playmode-recorded-playtest/scenarios
grep -rlE 'SkipOpeningSkit|TrySkip' $S | sort
grep -rlE '^// playtest-boot: play-story' $S | sort
grep -rlE 'StartSkit|StartBackgroundSkit' $S | sort
```
Expected: 1 つ目の結果は 2 つ目と 3 つ目の和の部分集合（宣言行も手動起動も無いファイルにスキップ呼び出し・TrySkip が残っていない）。

追加箇所が上の条件に限られることを機械で確かめる:

```bash
git diff --numstat HEAD -- $S | awk '$1 > 0 {print}'
```
Expected: 出力は宣言5本と `BringToFront()`、既存の GameScreen 到達待ちや説明を調整したファイルだけ。2 つ目は Step 1 で確定した本数。

代表 4 本（`uitk/stage2/uitk-hud.cs`・`uitk/stage5/uitk-stage5-compare.cs`・`PlaytestSkitOps` 直呼びを消した 1 本・`connect/electric-wire-tool-isolated-place-via-ui.cs`）を EDC のコンパイルだけで確かめる: シナリオをコピーした scratch で `PlaytestRunOptions.Record` を `false` にし、Task 5 の手順で実行する（Task 5 でまとめて行ってよい）。

- [x] **Step 5: コミットする**

```bash
git add .agents/skills/unity-playmode-recorded-playtest/scenarios
git commit -m "シナリオから開幕スキップの呼び出しを消し、開幕スキットを確かめる5本に play-story 宣言を足す"
```

### Task 4: 使われなくなった DSL を消し、文書を直す

**Files:**
- Modify: `moorestech_client/Assets/Scripts/Client.Playtest/PlaytestDriver.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Playtest/PlaytestSkitDriver.cs`
- Modify: `moorestech_client/Assets/Scripts/Client.Playtest/Operations/Ui/PlaytestSkitOps.cs`
- Modify: `.agents/skills/unity-playmode-recorded-playtest/SKILL.md`
- Modify: `.agents/skills/unity-playmode-recorded-playtest/references/write-scenario.md`
- Modify: `.agents/skills/unity-playmode-recorded-playtest/references/run-scenario.md`
- Modify: `.agents/skills/unity-playmode-recorded-playtest/references/place-blocks-via-ui.md`
- Modify: `.agents/skills/unity-playmode-recorded-playtest/references/hotbar-driven-systems.md`
- Modify: `docs/playtest-dsl.md`

**Interfaces:**
- Consumes: Task 3 後のシナリオ（`p.SkipOpeningSkit()`・`p.SkipOpeningSkitUntilLeftStory()` の呼び出しが 0 件）
- Produces: 残る API は `PlaytestDriver.SkipOpeningSkitIfPlaying()` と `PlaytestSkitOps.SkipOpeningSkitIfPlaying(float timeoutSeconds)`・`PlaytestSkitOps.OptionalSkipTimeoutSeconds`

- [x] **Step 1: 呼び出しが残っていないことを確かめる**

Run:
```bash
git grep -nE 'SkipOpeningSkit\(\)|SkipOpeningSkitUntilLeftStory|PlaytestSkitOps\.SkipOpeningSkit\(' -- ':!docs/superpowers/plans' ':!docs/adr' ':!*.md'
```
Expected: `PlaytestDriver.cs`・`PlaytestSkitDriver.cs`・`PlaytestSkitOps.cs` の定義だけ（シナリオ・テストに 0 件）。残っていれば Task 3 に戻って消す。

- [x] **Step 2: DSL から削除する**

`PlaytestDriver.cs` から `SkipOpeningSkit()` と `SkipOpeningSkitUntilLeftStory()` の 2 メソッドと、その直前の説明コメントを消す。`SkipOpeningSkitIfPlaying()` は残す。

`PlaytestSkitDriver.cs` を次の形にする:

```csharp
using System;
using Client.Playtest.Core;
using Client.Playtest.Operations.Ui;
using Cysharp.Threading.Tasks;

namespace Client.Playtest
{
    /// <summary>
    ///     開幕スキットの任意スキップ
    ///     Optional skip for the opening skit
    /// </summary>
    internal class PlaytestSkitDriver
    {
        private readonly PlaytestReporter _reporter;

        public PlaytestSkitDriver(PlaytestReporter reporter)
        {
            _reporter = reporter;
        }

        public async UniTask SkipOpeningSkitIfPlaying()
        {
            // ストーリーなしの起動で呼ぶと出ないスキットを10秒待って静止画を録るので、待たずに理由を出して落とす
            // Under a story-suppressed boot this would wait 10s for a skit that never comes, so fail fast with the reason
            if (PlaytestBootLifecycle.WasBootedWithoutStory())
                throw new InvalidOperationException("この実行はストーリーを流さずに起動している（ADR 0112）。開幕スキットを確かめるならシナリオの行頭に // playtest-boot: play-story を書き、そうでなければ SkipOpeningSkitIfPlaying の呼び出しを消す");
            await _reporter.Act("開幕スキットを再生中なら飛ばす", () => PlaytestSkitOps.SkipOpeningSkitIfPlaying(PlaytestSkitOps.OptionalSkipTimeoutSeconds));
        }
    }
}
```

`PlaytestSkitOps.cs` から `SkipOpeningSkit(float, float)` と `SkipOpeningSkitUntilLeftStory(int, float)`、`TimeScaleResumeTimeoutSeconds` 定数を消す。クラス先頭のコメント「開幕スキット表示中はホットバー入力も…全シナリオ共通の前提として飛ばす」の日英 2 行は消す。`using` で使われなくなったもの（`Client.Game.InGame.UI.UIState` 等）を消す。`SkipOpeningSkitIfPlaying` と `OptionalSkipTimeoutSeconds` は残す。

- [x] **Step 3: コンパイルし、関連テストを回す**

Run:
```bash
uloop compile --project-path ./moorestech_client
uloop run-tests --project-path ./moorestech_client --filter-type regex --filter-value '^Client\.Tests\.Playtest\.'
```
Expected: ErrorCount 0 / 全 PASS

- [x] **Step 4: 文書を直す**

各文書で次をする:
- `references/write-scenario.md`: 雛形の `await p.SkipOpeningSkit();` と直前のコメント（31〜32 行付近）を消す。API 表の `SkipOpeningSkit()` 行（55 行付近）を次に置き換える:
  `| （起動の宣言）`// playtest-boot: play-story` | プレイテストは開幕・途中・吹き出しのストーリーを流さずに起動する（ADR 0112）。開幕スキットの自動発火を確かめるシナリオだけ、この行を行頭に書く（run-scenario.sh が PlayMode 起動前に読む）。宣言したシナリオで開幕を飛ばすときは `SkipOpeningSkitIfPlaying()` を使う |`
- `references/run-scenario.md`: 「ランナー内部の流れ」2. boot の記述を `PlaytestBoot.PrepareAndEnterPlayMode(masterDir, noSave:true, playStory)`・`PrepareWorldAndEnterPlayMode(masterDir, worldDir, mapMode, seed, playStory)` にし、`playStory` はシナリオの宣言行 `// playtest-boot: play-story` の有無で決まると 1 文足す。手動 EDC 投入の例に `PrepareAndEnterPlayMode` が出ていれば第 3 引数 `false` を足す
- `references/place-blocks-via-ui.md` 10 行付近・`references/hotbar-driven-systems.md` 13〜14 行と 115〜117 行（落とし穴 8）: `SkipOpeningSkit()` の行と説明を消す。落とし穴 8 は「プレイテストはストーリーを流さずに起動するので、開幕スキットがホットバー入力を塞ぐことは無い（play-story 宣言のシナリオを除く）」の 1 文にする
- `docs/playtest-dsl.md` 30 行付近の boot の記述と 104 行付近の「`await p.SkipOpeningSkit()`を…」の段落を、上と同じ内容に直す
- `SKILL.md`: `grep -n -iE 'skit|スキット' .agents/skills/unity-playmode-recorded-playtest/SKILL.md` で当たる行のうち、開幕スキットを飛ばす定型を案内する行を同じ内容に直す（当たりが無ければ変えない）

直した後に次で古い定型が残っていないことを確かめる:

```bash
git grep -nE 'SkipOpeningSkit\(\)|SkipOpeningSkitUntilLeftStory' -- .agents docs/playtest-dsl.md
```
Expected: 0 件

- [x] **Step 5: コミットする**

```bash
git add moorestech_client/Assets/Scripts/Client.Playtest/PlaytestDriver.cs moorestech_client/Assets/Scripts/Client.Playtest/PlaytestSkitDriver.cs moorestech_client/Assets/Scripts/Client.Playtest/Operations/Ui/PlaytestSkitOps.cs .agents/skills/unity-playmode-recorded-playtest docs/playtest-dsl.md
git commit -m "使われなくなった開幕スキップの DSL を消し、録画プレイテストの文書を play-story 宣言へ書き換える"
```

### Task 5: unityプレイ録画テストで動画の冒頭を確かめる

**Files:**
- Test（コミットしない）: `moorestech_client/PlaytestResults/scratch/`（gitignore 下）

**Interfaces:**
- Consumes: Task 1〜4 の全変更

- [x] **Step 1: 宣言なしのシナリオを録画付きで回す**

`scenarios/building/` か `scenarios/connect/` から、Task 3 でスキップ呼び出しを消した短いシナリオを 1 本選び、scratch にコピーして `SetupDebugEnvironment` の**前**に次の 1 行を足す（測定用。コピーだけ変える）:

```csharp
    p.Note($"story-probe skitMode={Client.Skit.UI.SkitPresentationStateStore.Instance.GetCurrent()?.PresentationState?.Mode ?? "null"} ui={Client.Playtest.Operations.Ui.PlaytestUiOps.CurrentUiState()}");
```

Run:
```bash
uloop control-play-mode --project-path ./moorestech_client --action stop
.claude/skills/unity-playmode-recorded-playtest/scripts/run-scenario.sh ./moorestech_client "$PWD/moorestech_client/PlaytestResults/scratch/<シナリオ名>.cs"
```
Expected: 出力に `== boot play mode (play-story: false) ==`。result.json が `Success: true`、Timeline の `story-probe` 行が `skitMode=none`（または `null`）かつ `ui=GameScreen`。

- [x] **Step 2: 動画の冒頭を見る**

Run:
```bash
R=<result.json の RecordingPath のディレクトリ>
ffmpeg -v error -y -ss 0.5 -i "$R/recording.mp4" -frames:v 1 "$R/frame-0.5s.png"
```
Expected: `frame-0.5s.png` がゲーム画面（ホットバー・キー案内が出ていて、宇宙船・会話ウィンドウ・吹き出しが無い）。画像を開いて目で確かめる。

- [x] **Step 3: 同じシナリオを録画なしで回す**

scratch のコピーの `Record = true` を `false` にして Step 1 と同じコマンドで回す。
Expected: `Success: true`、`story-probe` 行が Step 1 と同じ。

- [x] **Step 4: 宣言ありのシナリオを録画付きで回す**

`scenarios/misc/skit-opening-world-hidden.cs` と `scenarios/uitk/stage2/uitk-hud.cs` を scratch にコピーして回す（コピーは変えない）。
Expected: 出力に `== boot play mode (play-story: true) ==`、どちらも `Success: true`。

- [x] **Step 5: Task 3 で書き換えた代表シナリオを回す**

`uitk/stage5/uitk-stage5-compare.cs`・`PlaytestSkitOps.SkipOpeningSkitIfPlaying` の直呼びを消した 1 本・`connect/electric-wire-tool-isolated-place-via-ui.cs`（TrySkip ループを消した 1 本）を、`Record = false` のコピーで回す。`uitk-stage5-compare.cs` は途中で止まらず進むこと（消した関数が持っていた timeScale の復帰待ちが無くても進むか）と、スクショが今のゲーム画面を写していることを開いて確かめる。止まる・古い画を撮るなら、`BringToFront()` の直後に `await p.Until(() => UnityEngine.Time.timeScale > 0f, 10f, "Game View を表へ出して時間が進む");` を足す。
Expected: 全て `Success: true`（落ちたら Error の先頭行で、ストーリーが出ないことが原因かを確かめ、原因ならそのシナリオを Task 3 の規則で直してコミットする）。

- [x] **Step 6: 宣言なしで `p.SkipOpeningSkitIfPlaying()` を呼ぶと即座に落ちることを確かめる**

Step 1 の scratch コピーの `SetupDebugEnvironment` の直後に `await p.SkipOpeningSkitIfPlaying();` を足し、`Record = false` で回す。
Expected: `Success: false`、result.json の `Error` が `InvalidOperationException: この実行はストーリーを流さずに起動している（ADR 0112）…` で始まり、`StartedAt` から `FinishedAt` までが 10 秒の空待ちを含まない（Timeline に「開幕スキットを再生中なら飛ばす」の STEP が出ない）。

- [x] **Step 7: 結果を記録する**

Step 1〜6 の result.json のパス・`story-probe` 行・`frame-0.5s.png` のパスを `bd note moorestech-iu70w "<内容>"` に残す。テストで `Saves/` に作ったワールドがあれば `.agents/skills/unity-playmode-recorded-playtest/scripts/list-work-saves.sh` で探して消す。

### Task 6: moores-code-review で全ブランチレビュー

レビュー反映後はシェル自己テスト 5 本で、起動中の保存後にも起動引数、ログ、投入本文が起動前の版に揃い、本文を読めない場合は起動しないことを確かめる。クラス形式が元の行番号で投入され、先頭 BOM と単独 CR のシナリオが通り、CRLF のクラス形式は複数行リテラルと末尾改行もバイト単位で保たれ、同じプロジェクトの競合が拒否されることも確認する。Unity はコンパイル後、`--filter-type regex --filter-value '^Client\.Tests\.Playtest\.'` で実行する。起動後のデバッグ値変更、宣言付き起動、EditMode 復帰後の通常起動の拒否条件を `PlaytestBootEnvironmentTest` で検証する。

- [x] **Step 1:** 必ずmoores-code-reviewスキルで全ブランチレビューを実行すること（自動実行・ゴール文言による省略不可）。Codex ホストでは同スキルの `references/codex-host.md` の runner で実行する。レビュー指摘の反映がソースの判定経路・条件式・その評価時点に触れたら、Task 5 の Step 1・Step 4 を反映後のバイナリで回し直してから完了とする。

### Task 7: PR を作り、セッションを閉じられる状態にする

- [x] **Step 1:** セッション終了可能状態にすること: pr-createスキルでPRを作成し、masterとのコンフリクトがあればmasterをマージして解消・コンパイル確認のうえpushする（解消の実作業はpr-create経由でopus subagentに委譲される）。全作業がコミット・push済みで、このセッションをそのまま閉じてもPRがマージ可能な状態になっていることを確認して終える。PR の報告ページには Task 5 の `frame-0.5s.png` と宣言なしシナリオの recording.mp4 を載せる（載せ先と手順は `CLAUDE.local.macmini.md`「PR の成果物の載せ先」と `~/hermes-agent/data/services/pr-review/publish/README.md`）。
- [x] **Step 2:** PR 作成後、wiki の録画プレイテストの手順（「`SetupDebugEnvironment` 直後に `SkipOpeningSkit()`」と答えている項目）を直す: `~/brain/bin/wiki-ask "moorestech の録画プレイテストは ADR 0112 でストーリーを流さずに起動するようになった。SetupDebugEnvironment 直後の SkipOpeningSkit() は不要になり API は削除。開幕スキットを確かめるシナリオは行頭に // playtest-boot: play-story を書く（run-scenario.sh が起動前に読む）。PR: <PR URL>。録画プレイテストの手順の答えをこれに合わせて直して"`
- [x] **Step 3:** `bd close moorestech-iu70w --reason "<PR URL>"`。PR を出したら `moores-wt rm playtest-auto-skip-opening-skit` で worktree と Editor を畳む（未 push があれば拒否されるので、その場合は push してから）。

---

## 判断記録（ADR）

- 設計 ADR: `docs/adr/0112-playtest-runs-boot-with-story-suppressed.md`（ユーザー裁定 2 件: ストーリーを一切流さない／録画なしにも当てる）。裁定台帳: `.decisions/2026-12-05-録画プレイテストはストーリーを一切流さずに起動する.md`
- ストーリー可否の書き込みは `PrepareCommonBootSession` に置く。出所: agent前提（隔離 cache への切り替えの直後でないと開発者の debug 設定を書き換えるため。同じ関数が master パスを同じ理由で書いている）
- 固定world起動の `SkitPlaySettingsKey = true` 固定を消し、共通準備の可否へ一本化する。出所: agent前提（ADR 0112 の決定「シナリオが宣言したときだけ流す」を起動経路によらず同じにするため。固定world起動でも宣言の無いシナリオは今までどおり止まる）
- 宣言はシナリオファイルの行 `// playtest-boot: play-story` とし、`run-scenario.sh` の新ファイル `boot-code.sh` が読む。出所: agent前提（ADR 0112。run-scenario.sh は 197 行で増やせないため、起動コード片の組み立てを丸ごと移して行数を減らす。前例: 固定world の入力検査を `fixed-world-environment.sh` へ切り出している）
- `PlaytestRunOptions` には可否を持たせない。出所: agent前提（実測で開幕スキットは録画開始 0.4 秒前には既に Story。オプションはシナリオ投入時に届くので間に合わない）
- テストは既存の `PlaytestBootLifecycleTest.cs` に足す。出所: agent前提（`Client.Tests/Playtest/` が既に 11 ファイルで、新ファイルを足すとディレクトリ上限をさらに超えるため）
- `SkipOpeningSkitIfPlaying` は残す。出所: agent前提（宣言行付きの `uitk/stage2/uitk-hud.cs`・`tutorial-opening-log-challenge.cs` と EditModeInPlayingTest 5 本〈`GameUiScreenMountTest`・`ProductionPlannerScreenOpenCloseTest`・`Stage2HudGameUiTest`・`Stage3BuildSetGameUiTest`・`Stage4ScreenSetGameUiTest`〉が使う。EditModeInPlayingTest は `PlaytestBoot` を通らないので抑止の対象外のまま）
- 自動発火スキットの終わりを待つだけの待機も消す。出所: agent前提（抑止後は即座に通る死んだ待機で、読む人に「ストーリーが出る」と誤解させるため）
- プレイテストではデバッグシートの SkitPlaySettings を引き継がず、宣言の有無で必ず上書きする。出所: agent前提（ADR 0112 は「宣言したシナリオだけ流す」を決めており、開発者ごとの設定で結果が変わると同じシナリオが環境で割れるため。過去の planner-view-recycle で出なかった件もこの引き継ぎが原因の候補〈推測〉）
- 抑止の経路（`SkitFireManager.PlaySkit` の早期 return）にログは足さない。出所: agent前提（ゲーム本体を変えない範囲。気づく経路は run-scenario.sh の `== boot play mode (play-story: …) ==` の行と、宣言を忘れたシナリオのスキット開始待ちタイムアウトの Error。EDC 直叩きでは呼ぶ人が bool を明示する）
- 起動前に一度だけシナリオ本文を取得し、宣言判定・起動引数・ログ・EDC 投入で同じ版を使う。出所: レビュー D1 案A（起動中の保存で選択と本文がずれるため）
- 同じプロジェクトではランナーをプリフライトから結果の回収・停止まで排他し、要求 ID と再生可否を投入直前に再照合する。元のクラス形式とトップレベル形式はどちらも通常の EDC 入口へ渡し、先頭 BOM を除いて単独 CR を LF に変換し、CRLF は保持する。出所: 最終レビュー R2-C1（トップレベル文の追加がクラス形式と元の行番号を壊すため）
- チュートリアルで必須の開幕スキップを `SkipRequiredOpeningSkit` に集約する。スキップ受理の30秒と画面復帰の15秒は維持し、汎用の旧名は廃止する。出所: 最終レビュー（発火が必須の検証でタイムアウトを曖昧にしないため）
- 抑止起動の履歴は `SessionState` に保持し、EditMode 復帰で消す。旧 DSL の即時拒否は起動時の選択を使う。出所: レビュー D2 案A（実行中のデバッグ設定変更や通常 PlayMode が拒否条件に影響しないため）
- 起動入口 2 か所の `AlreadyPlayingReply` 判定は既存の形を保つ。出所: agent前提
- 既定抑止とストーリー検証用の例外の採択文を、裁定台帳の同じ決定に対応づける。出所: レビュー D3 案A
- Phase 2.6 の第3バケツ: `moorestech_client/Assets/Scripts/Client.Starter/StandaloneQa/StandaloneTerrainQaBootstrap.cs`（39〜45 行）も「隔離 cache へ切り替えてスキット抑止を書く」同役割の処理。本 PR では触らず、PR 本文の「本PR外のリファクタ提案」節に 1 行で書く
- `p.SkipOpeningSkitIfPlaying()` をストーリーなし起動で呼んだら即座に例外で落とす。出所: agent前提（作業中の他ブランチのシナリオで最多の書き方。残すと「ストーリーの代わりに 10 秒の静止」を無言で録画し、ADR 0112 の「待ち時間も無くなる」に反する。消した 2 API はコンパイルエラーで気づけるが、これだけ気づけないため）
- Task 3 は削除だけに絞り、不要になった `using`・変数は残してよい。出所: agent前提（約 160 ファイルを直すがシナリオは投入時にしかコンパイルされず、Task 5 で回すのは数本だけのため）
- 過去の planner-view-recycle でストーリーが出なかった理由は未特定。Task 5 Step 4 の宣言付き 2 本が不安定（スキットが出たり出なかったり）なら、この件（共用 Editor に残る設定など）を疑い bd に記録する
- 反証検査（2026-12-05）: Critical 1 件（`TrySkip` の手書きスキップループを持つ connect 5 本が Task 3 から漏れ、抑止後 30 秒で落ちる）→ Task 3 の削除対象・分類規則・確認 grep に追加。Warning 2 件（`placement-guided-tutorials.cs` の同じループ→削除対象へ／`SkipOpeningSkitUntilLeftStory` が副作用で Game View を前面化していた→`BringToFront()` を残す規則と Task 5 の確認を追加）。設計判断 0 件。出所: agent前提（ADR 0112 の決定どおりに直すだけ）
- unityプレイ録画テストを含める（Task 5）。ランタイム挙動（ゲーム初期化時のスキット発火・録画の冒頭）に触れるため。
- Task 3 の全数確認で `tutorial-opening-log-challenge.cs` も開幕スキットの出現・消失を検証すると確認した（UI testid `blocking-skit`）。5本目の宣言を足した。必須の開幕スキップは `SkipRequiredOpeningSkit` で受理を30秒、ゲーム画面への復帰を15秒まで待つ。
