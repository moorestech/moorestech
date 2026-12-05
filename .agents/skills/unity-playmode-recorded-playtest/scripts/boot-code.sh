#!/bin/bash
# 開幕スキットはシナリオ投入前に発火するため、宣言は PlayMode 起動前に読む
# Read the declaration before PlayMode starts, since the opening skit fires before scenario injection

PLAY_STORY_DECLARATION='// playtest-boot: play-story'

csharp_quote() { python3 -c 'import json,sys; print(json.dumps(sys.argv[1]))' "$1"; }

# 保存形式にかかわらず同じ宣言を照合する
# Match the same declaration across file formats
scenario_play_story_literal() (
    set -o pipefail
    printf '%s' "$1" | python3 -c '
import re, sys
body = sys.stdin.buffer.read().decode("utf-8-sig")
lines = re.split(r"\r\n|\r|\n", body)
print("true" if any(line.rstrip() == sys.argv[1] for line in lines) else "false")
' "$PLAY_STORY_DECLARATION"
)

# 固定worldの環境変数は呼び出し側で検証済み
# The caller has already validated the fixed-world environment variables
build_boot_code() {
    local master_dir="$1" play_story="$2" fixed_world_boot="$3" request_id="$4"
    local master_literal request_literal
    master_literal=$(csharp_quote "$master_dir") || return
    request_literal=$(csharp_quote "$request_id") || return
    if [[ "$fixed_world_boot" == true ]]; then
        local world_literal map_mode_literal
        world_literal=$(csharp_quote "$PLAYTEST_WORLD_DIRECTORY") || return
        map_mode_literal=$(csharp_quote "$PLAYTEST_MAP_MODE") || return
        printf '%s\n' "using Client.Playtest; return PlaytestBoot.PrepareWorldAndEnterPlayMode($master_literal, $world_literal, $map_mode_literal, $PLAYTEST_SEED, $play_story, $request_literal);"
    else
        printf '%s\n' "using Client.Playtest; return PlaytestBoot.PrepareAndEnterPlayMode($master_literal, true, $play_story, $request_literal);"
    fi
}

build_boot_recovery_code() {
    local request_literal
    request_literal=$(csharp_quote "$1") || return
    printf '%s\n' "using Client.Playtest; return PlaytestBoot.RecoverBootSession($request_literal, $2);"
}

normalize_scenario_source() {
    # uloop 用に先頭 BOM と単独 CR だけを処理し、複数行リテラル内の CRLF を保つ
    # Handle only the leading BOM and lone CR for uloop, preserving CRLF in multiline literals
    printf '%s' "$1" | python3 -c '
import re, sys
body = sys.stdin.buffer.read()
sys.stdout.buffer.write(re.sub(br"\r(?!\n)", b"\n", re.sub(br"^\xef\xbb\xbf", b"", body)))
'
}
