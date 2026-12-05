# 0112: 録画プレイテストはストーリーを流さずに起動し、ストーリーを確かめるシナリオだけが流す指定で起動する

日付: 2026-12-05
状態: 採択

## 文脈

録画プレイテストの動画の冒頭に、毎回開幕ストーリー（宇宙船の場面から会話まで）が映る。開幕スキットはゲーム初期化時（`SkitFireManager.PostInitialize`）に発火し、`PlaytestRunner` はゲーム準備完了の直後、シナリオより前に録画を始める。各シナリオは `SetupDebugEnvironment` の後に `SkipOpeningSkit` / `SkipOpeningSkitIfPlaying` / `SkipOpeningSkitUntilLeftStory` を呼んで飛ばしており（約150本）、そこまでの間が動画に入る。スキップ直後には吹き出しの会話（背景スキット）も出る。

原因: 実測（証拠: worktree playtest-auto-skip-opening-skit で調査シナリオ `PlaytestResults/scratch/skit-probe.cs` を録画付きで実行。result.json の Timeline `0.4s probe-before-setup skitMode=blocking canSkip=True ui=Story`、録画 `PlaytestResults/20261205_135109/skit-probe/recording.mp4` の冒頭約9秒に宇宙船と会話の場面、スキップ後 `skitMode=background`。スキップ所要は録画ありで 17.5 秒・録画なしで 5.4 秒。master の client_private ピンが Unity 6000.3.9 でコンパイルできないため、ピンを private の origin/master 78e1f86 へ進めた状態で測った。測ったのはこの 1 環境だけ。別 worktree planner-view-recycle の過去の録画 12 本ではストーリーが出ず `SkipOpeningSkitUntilLeftStory` が約 10.6 秒の空待ちになっており、出なかった理由は未特定）

出所: ユーザー 2026-12-05「別件なんだけど、まいかい動画でストーリーが最初に流れるんだけど、この動画撮影も自動でストーリースキップする機能がほしい」

## 決定

- **プレイテストの起動ではストーリーを一切流さない。** 開幕・途中のチャレンジ達成時・吹き出し会話のどれも発火させない（既存のデバッグ設定 `SkitPlaySettingsKey` を通常の起動入口でも立てる。固定ワールド起動は既に立てている）。動画は操作できるゲーム画面から始まり、スキップの待ち時間も無くなる。
  出所: ユーザー裁定 2026-12-05 原文「この動画撮影も自動でストーリースキップする機能がほしい」→ 選択「ストーリーを一切流さない」
- **ストーリー自体を確かめるシナリオは、実行時に「ストーリーを流す」指定で起動する。** 対象は開幕スキットの発火を前提にするシナリオ（`misc/skit-opening-world-hidden.cs`・`misc/skit-opening-spawn-relative-origin.cs`・`uitk/stage2/uitk-opening-hud.cs`・`uitk/stage2/uitk-hud.cs`・`tutorial-opening-log-challenge.cs`。どのシナリオが該当するかの列挙は agent前提）。
  出所: ユーザー裁定 2026-12-05（同じ質問の選択肢文「ストーリー自体を確かめるシナリオは、実行時に『ストーリーを流す』と指定して起動する形に変えます」を採択）
- **指定はシナリオファイル自身に書き、`run-scenario.sh` が PlayMode 起動前に読んで起動入口へ渡す。** 開幕スキットはシナリオ（`PlaytestRunOptions`）が届く前のゲーム初期化で発火するため、実行オプションでは間に合わない。環境変数にすると指定を忘れたときにスキット待ちのタイムアウトでしか気づけないため、シナリオが自分で宣言する。
  出所: agent前提（発火時期の実測と、固定ワールドの起動指定を run-scenario.sh が起動前に渡している前例）
- **録画しない実行も同じ扱いにする。** 録画の有無で起動を分けない。
  出所: ユーザー裁定 2026-12-05（質問「ストーリーを流さない起動を、録画しないプレイテストにも当てますか」→ 選択「録画なしにも当てる」）
- **シナリオに書かれたスキップ呼び出しは全て消し、使われなくなった `SkipOpeningSkit*` の DSL は削除する。** 「ストーリーを流す」指定のシナリオが使うものだけ残す。
  出所: agent前提（AGENTS.md「変更の波及を恐れない」。スキットが出ないと厳格版はタイムアウトで例外になり、IfPlaying 版は 10 秒を空費するため）
- **`SkitManager.StartSkit` で手動起動するシナリオ（`skit-pause-menu-esc.cs`・`uitk-skit*.cs` 等）は指定不要。** 抑止は `SkitFireManager` の発火だけに効き、手動起動は通る。
  出所: agent前提（`SkitFireManager.PlaySkit` だけが `SkitPlaySettingsKey` を読むコード）

## 却下した案

- 開幕だけを録画前に自動で飛ばし、途中のチャレンジ達成時のストーリーは残す（2026-12-05 にユーザーへ提示し、「ストーリーを一切流さない」が選ばれた）
- 録画するときだけストーリーを止め、録画しない実行は今までどおり流す（2026-12-05 にユーザーへ提示し、「録画なしにも当てる」が選ばれた）

## 帰結

- 途中のチャレンジ達成でストーリーが出る前提のシナリオがあれば、その動きは変わる（「ストーリーを流す」指定で起動すれば元どおり）。
- 開発者が手で PlayMode を起動する通常の遊び方は変わらない（変えるのはプレイテストの起動入口だけ）。
- セーブ・通信形式は不変。
