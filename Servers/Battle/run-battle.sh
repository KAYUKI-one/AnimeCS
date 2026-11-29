#!/usr/bin/env bash
set -euo pipefail

export ANIMECS_BATTLE_SECRET="${ANIMECS_BATTLE_SECRET:-${ANIMECS_TICKET_SECRET:-}}"
: "${ANIMECS_BATTLE_SECRET:?Configure the same battle ticket secret on Data and Battle}"
export ANIMECS_BATTLE_ADDRESS="${ANIMECS_BATTLE_ADDRESS:-0.0.0.0}"
export ANIMECS_BATTLE_PORT="${ANIMECS_BATTLE_PORT:-27840}"
export ANIMECS_BATTLE_DATA_ENDPOINT="${ANIMECS_BATTLE_DATA_ENDPOINT:-http://127.0.0.1:27841}"

cd -- "$(dirname -- "$0")"
exec ./AnimeCS.Battle.x86_64 -batchmode -nographics -logFile - "$@"
