#!/usr/bin/env bash
# Runs the client for an AI agent: no window (godot --headless), the dss agent surface on, logged in with the account in the repo-root .env.
# args: --window | --no-autologin | --cmdfile=PATH | --logfile=PATH | --statefile=PATH | --worldfile=PATH | --poi-dir=PATH | <client flags>
# Example: launchers/dss/agent.sh --poi-dir="$HOME/uo-poi"
# SPDX-License-Identifier: AGPL-3.0-or-later
#
# The agent reads commands from /tmp/cuocmd and writes /tmp/cuolog, /tmp/cuostate.json and
# /tmp/cuoworld.json (cli/dss drives them). The repo-root .env holds UO_USER and UO_PASS,
# as it did for the ClassicUO client before this one; they become GUO's --account/--autologin, with the password passed
# in the environment (UO_SHARD_OWNER/UO_SHARD_OWNER_PASSWORD) so it never shows in `ps`.
set -euo pipefail
. "$(dirname "$0")/../_shared/common.sh" || exit 1

data_env="$UO_BUILD/datasources/play_env.sh"
"$UO_PYTHON" "$UO_TOOLS/datasources/run.py" check --sh "$data_env" || {
    echo "[agent] FATAL: no valid UO client data; set UO_CLIENT_DATA in launchers/_shared/config.local.sh"
    exit 1
}
# shellcheck disable=SC1090
. "$data_env"

engine=(--headless)
autologin=1
args=(--agent --host "$UO_SHARD_HOST" --port "$UO_SHARD_PORT")
if [ -n "${UO_FILES_OVERRIDE:-}" ]; then args+=(--files-override "$UO_FILES_OVERRIDE"); fi
for a in "$@"; do
    case "$a" in
        --window) engine=() ;;
        --no-autologin) autologin=0 ;;
        *) args+=("$a") ;;
    esac
done

env_file="$UO_ROOT/.env"
if [ "$autologin" -eq 0 ]; then
    echo "[agent] --no-autologin: the login screen waits for you."
elif [ -f "$env_file" ]; then
    user="$(sed -n 's/^[[:space:]]*UO_USER[[:space:]]*=[[:space:]]*//p' "$env_file" | tail -n 1 | tr -d "\"'")"
    pass="$(sed -n 's/^[[:space:]]*UO_PASS[[:space:]]*=[[:space:]]*//p' "$env_file" | tail -n 1 | tr -d "\"'")"
    if [ -n "$user" ]; then args+=(--account "$user" --autologin); fi
    # The password goes through GUO's own environment lookup for the owner account
    # (InputProbe.DevShardPassword), not --password, so it stays out of `ps`.
    if [ -n "$user" ] && [ -n "$pass" ]; then export UO_SHARD_OWNER="$user" UO_SHARD_OWNER_PASSWORD="$pass"; fi
else
    echo "[agent] No .env at the repo root: starting without an account (the login screen waits)."
fi

echo "[agent] Godot : $GODOT_VERSION $GODOT_FLAVOR ${engine[*]:-windowed}"
echo "[agent] Shard : $UO_SHARD_HOST:$UO_SHARD_PORT"
# shellcheck disable=SC2086
exec "$GODOT_CONSOLE" ${engine[@]+"${engine[@]}"} --path "$UO_GODOT_PROJECT" ${GUO_ENGINE_ARGS:-} -- "${args[@]}"
