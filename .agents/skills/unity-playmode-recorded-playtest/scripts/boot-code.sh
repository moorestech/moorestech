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
