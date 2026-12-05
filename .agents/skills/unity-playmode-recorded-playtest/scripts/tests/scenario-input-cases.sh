#!/bin/bash
# run-scenario-compile-error-test.sh で用意した偽プロジェクトを使う
# Uses the fake project prepared by run-scenario-compile-error-test.sh

# クラス形式にも実行文を追加せず、元のコードを EDC に送る
# Send a class scenario to EDC without adding a top-level statement
cat > "$WORK_DIR/scenario.cs" <<'EOF'
using Client.Playtest;
public class Scenario
{
    public object Execute() =>
        PlaytestRunner.Run("raw", new PlaytestRunOptions { Record = false }, async p => {});
}
EOF
class_body=$(tr '\n' ' ' < "$WORK_DIR/scenario.cs")
run_runner "$WORK_DIR/success.json"
if [[ "$RUNNER_STATUS" -ne 0 || "$SCENARIO_CALLS" -ne 1 ]] ||
    ! grep -Fxq "execute-dynamic-code :: ${class_body% }" "$FAKE_ULOOP_CALL_LOG"; then
    echo "FAIL: class scenario was not sent to EDC unchanged"
    FAILURES=$((FAILURES + 1))
fi

# 同じプロジェクトの別名パスも投入中は拒否し、完了後なら再実行できる
# Reject even an alias of the same project during injection, then allow it after completion
FAKE_COMPETING_RUNNER="$RUNNER" FAKE_COMPETING_PROJECT="$WORK_DIR/project/../project" \
    FAKE_COMPETING_SCENARIO="$WORK_DIR/scenario.cs" FAKE_COMPETING_MASTER="$WORK_DIR/master" \
    FAKE_COMPETING_OUTPUT="$WORK_DIR/competing.out" FAKE_COMPETING_LOG="$WORK_DIR/competing.log" \
    FAKE_COMPETING_STATUS="$WORK_DIR/competing.status" run_runner "$WORK_DIR/success.json"
if [[ "$RUNNER_STATUS" -ne 0 || "$(cat "$WORK_DIR/competing.status")" != 1 || -e "$WORK_DIR/competing.log" ]] ||
    ! grep -Fq 'NG: another scenario runner holds the project lock:' "$WORK_DIR/competing.out"; then
    echo "FAIL: a competing runner reached Unity"
    FAILURES=$((FAILURES + 1))
fi
run_runner "$WORK_DIR/success.json"
if [[ "$RUNNER_STATUS" -ne 0 || -d "$WORK_DIR/project/.uloop/playtest-runner.lock" ]]; then
    echo "FAIL: runner did not release the lock"
    FAILURES=$((FAILURES + 1))
fi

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

