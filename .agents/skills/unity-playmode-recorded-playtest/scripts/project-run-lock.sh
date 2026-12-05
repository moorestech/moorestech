#!/bin/bash

acquire_project_run_lock() {
    local lock_parent="$1/.uloop"
    PROJECT_RUN_LOCK="$lock_parent/playtest-runner.lock"
    mkdir -p "$lock_parent" || return 1

    # 同じプロジェクトの起動・投入・回収を一つのランナーに任せる
    # Keep boot, injection and result collection under a single runner per project
    if ! mkdir "$PROJECT_RUN_LOCK"; then
        if [[ -d "$PROJECT_RUN_LOCK" ]]; then
            printf 'NG: another scenario runner holds the project lock: %s\n' "$PROJECT_RUN_LOCK" >&2
        fi
        return 1
    fi
    trap 'rmdir -- "$PROJECT_RUN_LOCK"' EXIT
    trap 'exit 129' HUP
    trap 'exit 130' INT
    trap 'exit 143' TERM
}
