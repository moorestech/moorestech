#!/bin/bash
# run-scenario.sh の自己テスト。シナリオがコンパイルできないと投入 1 回で exit 2、通るシナリオは exit 0
# Self-test for run-scenario.sh: an uncompilable scenario injects once and exits 2, a passing one exits 0
set -u

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
RUNNER="$SCRIPT_DIR/../run-scenario.sh"
WORK_DIR="$(mktemp -d)"
trap 'rm -rf "$WORK_DIR"' EXIT
FAILURES=0
export PATH="$SCRIPT_DIR/fake-uloop:$PATH"
export FAKE_ULOOP_CALL_LOG="$WORK_DIR/calls.log"
export FAKE_SESSION_DIR="$WORK_DIR/session"
unset PLAYTEST_WORLD_DIRECTORY PLAYTEST_MAP_MODE PLAYTEST_SEED

# 偽のプロジェクト・master・セッションを用意する（ready.marker は先に置く）
# Prepare a fake project, master and session (ready.marker is placed up front)
mkdir -p "$WORK_DIR/project/UserSettings" "$WORK_DIR/master/mods/vanilla" "$WORK_DIR/master/map" "$FAKE_SESSION_DIR" "$WORK_DIR/run"
echo '{}' > "$WORK_DIR/master/mods/vanilla/mod.json"
echo '{}' > "$WORK_DIR/master/map/map.json"
touch "$FAKE_SESSION_DIR/ready.marker"
echo 'return PlaytestRunner.Run("t", options, async p => {});' > "$WORK_DIR/scenario.cs"

run_runner() {
    : > "$FAKE_ULOOP_CALL_LOG"
    export FAKE_ULOOP_SCENARIO_RESPONSE="$1"
    RUNNER_OUTPUT=$(bash "$RUNNER" "$WORK_DIR/project" "$WORK_DIR/scenario.cs" "$WORK_DIR/master" 2>&1)
    RUNNER_STATUS=$?
    SCENARIO_CALLS=$(grep -c 'PlaytestRunner.Run' "$FAKE_ULOOP_CALL_LOG")
}

# コンパイル失敗: 投入は 1 回、exit 2、NG の行と CS コードを出す
# Compile error: one injection, exit 2, an NG line and the CS code
run_runner "$SCRIPT_DIR/fixtures/edc-compile-error-response.json"
if [[ "$RUNNER_STATUS" -ne 2 || "$SCENARIO_CALLS" -ne 1 || "$RUNNER_OUTPUT" != *"NG: scenario compile failed"* || ! "$RUNNER_OUTPUT" =~ CS[0-9]{4} ]]; then
    echo "FAIL: compile error status=$RUNNER_STATUS calls=$SCENARIO_CALLS"
    echo "$RUNNER_OUTPUT"
    FAILURES=$((FAILURES + 1))
fi

# 停止失敗: PlayMode を止められなかったことを WARN で必ず表示し、exit 2 は保つ
# Stop failure: a failed PlayMode stop is always surfaced as WARN while exit 2 is kept
FAKE_ULOOP_STOP_FAIL=1 run_runner "$SCRIPT_DIR/fixtures/edc-compile-error-response.json"
if [[ "$RUNNER_STATUS" -ne 2 || "$RUNNER_OUTPUT" != *"WARN: play mode stop failed"* ]]; then
    echo "FAIL: stop failure status=$RUNNER_STATUS"
    echo "$RUNNER_OUTPUT"
    FAILURES=$((FAILURES + 1))
fi

# boot のコード片がコンパイル失敗: exit 2、シナリオ投入 0 回、boot の呼び出しは再試行なしの 1 回、NG の行を出す
# Boot snippet compile error: exit 2, zero scenario injections, a single boot call (no retry) and an NG line
FAKE_ULOOP_BOOT_RESPONSE="$SCRIPT_DIR/fixtures/edc-compile-error-response.json" run_runner "$SCRIPT_DIR/fixtures/edc-compile-error-response.json"
BOOT_CALLS=$(grep -c 'PrepareAndEnterPlayMode' "$FAKE_ULOOP_CALL_LOG")
if [[ "$RUNNER_STATUS" -ne 2 || "$SCENARIO_CALLS" -ne 0 || "$BOOT_CALLS" -ne 1 || "$RUNNER_OUTPUT" != *"NG: boot snippet compile failed"* ]]; then
    echo "FAIL: boot compile error status=$RUNNER_STATUS scenario_calls=$SCENARIO_CALLS boot_calls=$BOOT_CALLS"
    echo "$RUNNER_OUTPUT"
    FAILURES=$((FAILURES + 1))
fi

# 応答喪失は同じ要求だけを回収し、別の起動にはシナリオを送らない
# Recover the lost reply only for the matching request and never inject into a different boot
echo '{"Success": true, "Result": "ERROR: already playing"}' > "$WORK_DIR/already-playing.json"
echo '{"Success": true}' > "$WORK_DIR/run/result.json"
printf '{"Success": true, "Result": "%s"}\n' "$WORK_DIR/run" > "$WORK_DIR/success.json"
FAKE_ULOOP_BOOT_RESPONSE="$WORK_DIR/already-playing.json" run_runner "$WORK_DIR/success.json"
if [[ "$RUNNER_STATUS" -ne 0 || "$SCENARIO_CALLS" -ne 1 || "$RUNNER_OUTPUT" != *"WARN: boot reply was lost"* ]]; then
    echo "FAIL: matching recovery status=$RUNNER_STATUS calls=$SCENARIO_CALLS"
    echo "$RUNNER_OUTPUT"
    FAILURES=$((FAILURES + 1))
fi

for mismatch in 'FAKE_ACTIVE_BOOT_REQUEST=other-request' 'FAKE_ACTIVE_PLAY_STORY=true'; do
    export "${mismatch?}"
    FAKE_ULOOP_BOOT_RESPONSE="$WORK_DIR/already-playing.json" run_runner "$WORK_DIR/success.json"
    unset "${mismatch%%=*}"
    if [[ "$RUNNER_STATUS" -ne 1 || "$SCENARIO_CALLS" -ne 0 || "$RUNNER_OUTPUT" != *"WARN: no PlayMode session matches this boot request and story setting"* ]]; then
        echo "FAIL: mismatching recovery ($mismatch) status=$RUNNER_STATUS calls=$SCENARIO_CALLS"
        echo "$RUNNER_OUTPUT"
        FAILURES=$((FAILURES + 1))
    fi
done

# 回収の成功後や起動応答の直接受領後でも、投入時の起動が違えば停止せず失敗する
# Reject a switched boot at injection after either recovery or a direct reply, without stopping it
for boot_response in "$WORK_DIR/already-playing.json" ""; do
    FAKE_ULOOP_BOOT_RESPONSE="$boot_response" FAKE_INJECTION_BOOT_REQUEST=other-request run_runner "$WORK_DIR/success.json"
    if [[ "$RUNNER_STATUS" -ne 1 || "$SCENARIO_CALLS" -ne 1 || "$RUNNER_OUTPUT" != *"ERROR: scenario boot request or story setting no longer matches"* ]] ||
        grep -q '^control-play-mode' "$FAKE_ULOOP_CALL_LOG"; then
        echo "FAIL: switched boot at injection: $RUNNER_OUTPUT"
        FAILURES=$((FAILURES + 1))
    fi
done

# preflight のドライランがコンパイル失敗: run-scenario は 2 を通し、boot にもシナリオにも進まない
# Preflight dry-run compile error: run-scenario passes 2 through and reaches neither boot nor the scenario
FAKE_ULOOP_DRYRUN_RESPONSE="$SCRIPT_DIR/fixtures/edc-compile-error-response.json" run_runner "$SCRIPT_DIR/fixtures/edc-compile-error-response.json"
BOOT_CALLS=$(grep -c 'PrepareAndEnterPlayMode' "$FAKE_ULOOP_CALL_LOG")
if [[ "$RUNNER_STATUS" -ne 2 || "$SCENARIO_CALLS" -ne 0 || "$BOOT_CALLS" -ne 0 || "$RUNNER_OUTPUT" != *"master load dry-run did not compile"* ]]; then
    echo "FAIL: dry-run compile error via runner status=$RUNNER_STATUS boot_calls=$BOOT_CALLS"
    echo "$RUNNER_OUTPUT"
    FAILURES=$((FAILURES + 1))
fi

# preflight 単体でも同じドライランの失敗が exit 2 になる
# Preflight alone also exits 2 on the same dry-run failure
FAKE_ULOOP_DRYRUN_RESPONSE="$SCRIPT_DIR/fixtures/edc-compile-error-response.json" bash "$SCRIPT_DIR/../preflight.sh" "$WORK_DIR/project" "$WORK_DIR/master" >/dev/null 2>&1
if [[ "$?" -ne 2 ]]; then
    echo "FAIL: preflight alone did not exit 2 on a dry-run compile error"
    FAILURES=$((FAILURES + 1))
fi

# 対照: 通るシナリオは result.json を読んで exit 0（偽 uloop の配線が投入まで届いている証拠）
# Control: a passing scenario reads result.json and exits 0 (proof the fake wiring reaches injection)
printf '{"Success": true, "Result": "%s"}\n' "$WORK_DIR/run" > "$WORK_DIR/success.json"
echo '{"Success": true}' > "$WORK_DIR/run/result.json"
run_runner "$WORK_DIR/success.json"
if [[ "$RUNNER_STATUS" -ne 0 || "$SCENARIO_CALLS" -ne 1 ]]; then
    echo "FAIL: passing scenario status=$RUNNER_STATUS calls=$SCENARIO_CALLS"
    echo "$RUNNER_OUTPUT"
    FAILURES=$((FAILURES + 1))
fi

# 宣言の有無ごとに、実際に送信した起動入口と全引数を照合する
# Compare the boot entrypoint and every argument actually sent, with and without the declaration
expect_boot() {
    local expected="$1" actual request_suffix
    request_suffix=', "[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}"\);$'
    run_runner "$WORK_DIR/success.json"
    actual=$(grep -E '^execute-dynamic-code :: using Client.Playtest; return PlaytestBoot.Prepare' "$FAKE_ULOOP_CALL_LOG")
    if [[ "$RUNNER_STATUS" -ne 0 || "$actual" != "execute-dynamic-code :: $expected, "* || ! "$actual" =~ $request_suffix || "$RUNNER_OUTPUT" != *"== boot play mode (play-story: $play_story) =="* ]]; then
        printf 'FAIL: boot status=%s\n  expected: %s\n  actual:   %s\n%s\n' "$RUNNER_STATUS" "$expected" "$actual" "$RUNNER_OUTPUT"
        FAILURES=$((FAILURES + 1))
    fi
}

for play_story in false true; do
    if [[ "$play_story" == true ]]; then
        printf '// playtest-boot: play-story\nreturn PlaytestRunner.Run("t", options, async p => {});\n' > "$WORK_DIR/scenario.cs"
    fi
    expect_boot "using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode(\"$WORK_DIR/master\", true, $play_story"
    PLAYTEST_WORLD_DIRECTORY="$WORK_DIR/world" PLAYTEST_MAP_MODE=generated PLAYTEST_SEED=7 \
        expect_boot "using Client.Playtest; return PlaytestBoot.PrepareWorldAndEnterPlayMode(\"$WORK_DIR/master\", \"$WORK_DIR/world\", \"generated\", 7, $play_story"
done

# 保存形式を変えた本文も、宣言・using・実行文を同じ投入コードに保つ
# Keep the declaration, using and executable statement in the injected snippet across file formats
for newline in $'\r' $'\r\n'; do
    bom=
    [[ "$newline" != $'\r\n' ]] || bom=$'\357\273\277'
    printf '%s// playtest-boot: play-story%susing Client.Playtest;%sreturn PlaytestRunner.Run("t", options, async p => {});%s' "$bom" "$newline" "$newline" "$newline" > "$WORK_DIR/scenario.cs"
    expect_boot "using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode(\"$WORK_DIR/master\", true, true"
    if ! grep -Fq '// playtest-boot: play-story using Client.Playtest; return PlaytestRunner.Run' "$FAKE_ULOOP_CALL_LOG"; then
        echo "FAIL: scenario text was not normalized before injection"
        FAILURES=$((FAILURES + 1))
    fi
done

# 起動時の保存で宣言が変わっても、判定に使った本文を投入する
# Inject the body used for the decision even if a save during boot changes the declaration
play_story=false
printf 'return PlaytestRunner.Run("original", options, async p => {});\n' > "$WORK_DIR/scenario.cs"
FAKE_ULOOP_SCENARIO_FILE_TO_REWRITE="$WORK_DIR/scenario.cs" \
    expect_boot "using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode(\"$WORK_DIR/master\", true, false"
if ! grep -Fq 'PlaytestRunner.Run("rewritten"' "$WORK_DIR/scenario.cs" ||
    ! grep -Fq 'return PlaytestRunner.Run("original", options, async p => {});' "$FAKE_ULOOP_CALL_LOG" ||
    [[ "$SCENARIO_CALLS" -ne 1 ]]; then
    echo "FAIL: scenario body changed during boot or the rewrite was not exercised"
    cat "$FAKE_ULOOP_CALL_LOG"
    FAILURES=$((FAILURES + 1))
fi

# 宣言の判定に失敗した場合も起動しない
# A failed declaration check also blocks boot
printf '\377' > "$WORK_DIR/scenario.cs"
run_runner "$WORK_DIR/success.json"
if [[ "$RUNNER_STATUS" -ne 1 || "$RUNNER_OUTPUT" != *"NG: scenario story declaration could not be read"* ]] ||
    grep -q 'PlaytestBoot.Prepare' "$FAKE_ULOOP_CALL_LOG"; then
    echo "FAIL: invalid declaration input did not stop before boot: $RUNNER_OUTPUT"
    FAILURES=$((FAILURES + 1))
fi

# 本文を取得できない場合は診断し、PlayMode を起動しない
# Report an unreadable body without starting PlayMode
rm "$WORK_DIR/scenario.cs"
run_runner "$WORK_DIR/success.json"
if [[ "$RUNNER_STATUS" -ne 1 || "$RUNNER_OUTPUT" != *"NG: scenario read failed"* ]] ||
    grep -q 'PlaytestBoot.Prepare' "$FAKE_ULOOP_CALL_LOG"; then
    echo "FAIL: missing scenario did not stop before boot: $RUNNER_OUTPUT"
    FAILURES=$((FAILURES + 1))
fi

if [[ "$FAILURES" -ne 0 ]]; then
    echo "FAILED: $FAILURES run-scenario checks"
    exit 1
fi
echo "PASS: run-scenario compile error contract"
