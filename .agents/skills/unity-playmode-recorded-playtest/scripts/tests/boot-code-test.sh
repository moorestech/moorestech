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
