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
    build_boot_code /m "$play_story" "$2" test-request
}

expect_equal "legacy plain" "$(boot_code_for_fixture "$WORK_DIR/plain.cs" false)" 'using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode("/m", true, false, "test-request");'
expect_equal "legacy declared" "$(boot_code_for_fixture "$WORK_DIR/declared.cs" false)" 'using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode("/m", true, true, "test-request");'
expect_equal "legacy declared crlf" "$(boot_code_for_fixture "$WORK_DIR/declared-crlf.cs" false)" 'using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode("/m", true, true, "test-request");'
expect_equal "legacy mention only" "$(boot_code_for_fixture "$WORK_DIR/mention.cs" false)" 'using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode("/m", true, false, "test-request");'
expect_equal "indented declaration ignored" "$(scenario_play_story_literal "$(cat "$WORK_DIR/indented.cs")")" false
expect_equal "uppercase declaration ignored" "$(scenario_play_story_literal "$(cat "$WORK_DIR/uppercase.cs")")" false

export PLAYTEST_WORLD_DIRECTORY=/w PLAYTEST_MAP_MODE=generated PLAYTEST_SEED=7
expect_equal "world plain" "$(boot_code_for_fixture "$WORK_DIR/plain.cs" true)" 'using Client.Playtest; return PlaytestBoot.PrepareWorldAndEnterPlayMode("/m", "/w", "generated", 7, false, "test-request");'
expect_equal "world declared" "$(boot_code_for_fixture "$WORK_DIR/declared.cs" true)" 'using Client.Playtest; return PlaytestBoot.PrepareWorldAndEnterPlayMode("/m", "/w", "generated", 7, true, "test-request");'

# ロケールと保存形式を変えても同じ宣言として扱う
# Recognize the same declaration across locales and file encodings
export LC_ALL=C
expect_equal "utf8 bom crlf" "$(scenario_play_story_literal "$(printf '\357\273\277// playtest-boot: play-story\r\nreturn null;')")" true
expect_equal "lone cr" "$(scenario_play_story_literal "$(printf 'return null;\r// playtest-boot: play-story\r')")" true
expect_equal "unicode trailing space" "$(scenario_play_story_literal "$(printf '// playtest-boot: play-story\343\200\200')")" true
expect_equal "interior bom ignored" "$(scenario_play_story_literal "$(printf '\n\357\273\277// playtest-boot: play-story')")" false

# Bash の here-string が失敗するファイルサイズ制限でも入力を渡せる
# Pass input even under a file size limit that makes Bash here-strings fail
limited_input=$(trap '' XFSZ; ulimit -f 0; scenario_play_story_literal '// playtest-boot: play-story')
expect_equal "no writable temporary file" "$limited_input" true
if scenario_play_story_literal "$(printf '\377')" 2>/dev/null; then
    echo "FAIL: invalid UTF-8 must fail declaration detection" >&2
    exit 1
fi

shopt -s xpg_echo
expect_equal "windows path (legacy)" "$(build_boot_code 'C:\master\new' true false test-request)" 'using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode("C:\\master\\new", true, true, "test-request");'
expect_equal "windows path (world)" "$(build_boot_code 'C:\master\new' true true test-request)" 'using Client.Playtest; return PlaytestBoot.PrepareWorldAndEnterPlayMode("C:\\master\\new", "/w", "generated", 7, true, "test-request");'

echo "boot-code-test: OK"
