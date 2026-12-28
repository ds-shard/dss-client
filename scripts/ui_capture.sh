#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# Thin wrapper around tools/dss_ui/run.py for the modern-retro UI feel loop.
# Usage: scripts/ui_capture.sh <page[,page...]> [--4k] [--play] [--classic]
#   default   guards + offline cards at scales 1,2
#   --4k      also cards at scale 2 on a 3840x2160 screen
#   --play    also in-world play scene at scales 1,2 (needs DSS_SERVER/uo-server and client data)
#   --classic play with --no-panel as well (requires --play)
set -euo pipefail

cd "$(git rev-parse --show-toplevel)"

usage() {
  cat <<'EOF'
Usage: scripts/ui_capture.sh <page[,page...]> [--4k] [--play] [--classic]

Examples:
  scripts/ui_capture.sh bolsa,diario
  scripts/ui_capture.sh busca --4k --play
  scripts/ui_capture.sh recipiente --play --classic

The real owner is tools/dss_ui/run.py; it uses UO_CLIENT_DATA, DSS_GODOT,
DSS_XVFB_RUN and DSS_UI_RUNS, waits for heavy-work slots, and exits non-zero
when Godot, client data, a build, a scene or a screenshot fails.
EOF
}

if [ "$#" -lt 1 ] || [ "${1:-}" = "-h" ] || [ "${1:-}" = "--help" ]; then
  usage
  [ "$#" -lt 1 ] && exit 2
  exit 0
fi

PAGES="$1"
shift
FOUR_K=0
PLAY=0
CLASSIC=0

while [ "$#" -gt 0 ]; do
  case "$1" in
    --4k) FOUR_K=1 ;;
    --play) PLAY=1 ;;
    --classic) CLASSIC=1 ;;
    -h|--help) usage; exit 0 ;;
    *)
      echo "ui_capture: unknown option '$1'" >&2
      usage >&2
      exit 2
      ;;
  esac
  shift
done

if [ "$CLASSIC" -eq 1 ] && [ "$PLAY" -eq 0 ]; then
  echo "ui_capture: --classic requires --play" >&2
  exit 2
fi

echo "[ui_capture] guards..."
./scripts/check.sh guards

echo "[ui_capture] cards: ${PAGES} (scale 1,2)..."
python3 tools/dss_ui/run.py cards --page "${PAGES}" --scale 1,2

if [ "$FOUR_K" -eq 1 ]; then
  echo "[ui_capture] cards: ${PAGES} (scale 2, 3840x2160)..."
  python3 tools/dss_ui/run.py cards --page "${PAGES}" --scale 2 --size 3840x2160 --no-build
fi

if [ "$PLAY" -eq 1 ]; then
  echo "[ui_capture] play: ${PAGES} (scale 1,2)..."
  python3 tools/dss_ui/run.py play --page "${PAGES}" --scale 1,2 --no-build
  if [ "$CLASSIC" -eq 1 ]; then
    echo "[ui_capture] play --classic: ${PAGES} (scale 1,2)..."
    python3 tools/dss_ui/run.py play --page "${PAGES}" --scale 1,2 --classic --no-build
  fi
fi

echo "[ui_capture] done. Review the PNGs printed above (see DSS_UI_RUNS)."
