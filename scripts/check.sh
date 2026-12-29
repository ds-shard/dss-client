#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-or-later
# The one gate for dss-client. Our CI job runs exactly this.
#   scripts/check.sh guards   ratchets only (no .NET needed)
#   scripts/check.sh          guards, then build the client and the CLI, and run tools/dss_tests
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"

fail=0
err() { echo "guards: $*" >&2; fail=1; }

guards() {
  # CLAUDE.md is a pointer, nothing else.
  [ "$(cat CLAUDE.md)" = "@AGENTS.md" ] || err "CLAUDE.md must contain exactly '@AGENTS.md'"

  # Doc budgets.
  local size
  size=$(wc -c < AGENTS.md)
  [ "$size" -le 14336 ] || err "AGENTS.md is $size bytes; the budget is 14336"

  # Upstream-touch ratchet: every file that exists in GUO_BASE and differs now
  # (changed, renamed away or deleted) must be listed in docs/UPSTREAM_TOUCHES.md.
  local base
  base=$(tr -d '[:space:]' < GUO_BASE)
  git cat-file -e "${base}^{commit}" 2>/dev/null \
    || { err "GUO_BASE $base is not in this clone (fetch with full history)"; return; }
  local listed
  listed=$(grep -oE '^\| `[^`]+`' docs/UPSTREAM_TOUCHES.md | sed -E 's/^\| `([^`]+)`/\1/' | sort -u)
  while IFS= read -r path; do
    [ -n "$path" ] || continue
    grep -qxF "$path" <<<"$listed" \
      || err "GUO file '$path' changed but is not listed in docs/UPSTREAM_TOUCHES.md"
  done < <(git diff --no-renames --diff-filter=MD --name-only "$base" -- . ':!GUO_BASE')
  # And no stale entries: a listed file must really differ from GUO.
  while IFS= read -r path; do
    [ -n "$path" ] || continue
    if git cat-file -e "${base}:${path}" 2>/dev/null; then
      git diff --quiet "$base" -- "$path" \
        && err "'$path' is listed in docs/UPSTREAM_TOUCHES.md but matches GUO; drop the line"
    else
      err "'$path' is listed in docs/UPSTREAM_TOUCHES.md but is not a GUO file"
    fi
  done <<<"$listed"

  # No EA client data.
  if git ls-files | grep -iqE '\.(mul|uop|idx|def)$'; then
    err "EA client data files are committed (*.mul, *.uop, *.idx, *.def)"
  fi

  # Derived geometry/topology data is allowed only in documented scoped directories (#115).
  local bad_derived
  bad_derived=$(git ls-files | grep -iE '(shapes(\.overrides)?\.jsonl|\.uoma)$' \
    | grep -vE '^godot/GUO/src/Game/(Shapes/shapes(\.overrides)?\.jsonl|Enclosures/data/[0-5]/topology\.uoma)$' || true)
  if [ -n "$bad_derived" ]; then
    err "derived geometry/topology files outside allowed paths: $bad_derived"
  fi

  [ "$fail" -eq 0 ] && echo "guards: OK"
  return "$fail"
}

guards
[ "${1:-}" = "guards" ] && exit 0

[ -f sources/ClassicUO/external/cuoapi/cuoapi.dll ] \
  || { echo "check: ClassicUO is missing from sources/ClassicUO; run launchers/pipeline/00_bootstrap.sh" >&2; exit 1; }
dotnet build godot/GUO/GUO.csproj -c Release --nologo
dotnet build cli/Dss.Cli.csproj --nologo
(cd cli && python3 -m unittest discover -q -s uo -t . -p "test_*.py")
# The testers' launcher and stand-in client data; the runner tests need a dss uo-server and run with python3 -m testers.
python3 -m unittest -q testers.test_launcher testers.test_stand_in
if [ -f tools/dss_tests/DssTests.csproj ]; then
  dotnet run --project tools/dss_tests/DssTests.csproj -c Release --nologo
fi
echo "check: OK"
