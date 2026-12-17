#!/usr/bin/env bash
# One command for the in-game recapture of the showcase Longhouse (fixed roof, tools/showcase in the repo).
#   recapture.sh [RUN] [--dry]
# ONLY run without --dry once the user has OK'd it: run.sh turns the Schemheim plugin on in the real
# Valheim install, plays a throwaway world (DIRECTOR_WORLD) off-screen and silent, then restores
# prefs/config, turns the plugin off again and diffs the config and save dirs.
set -euo pipefail
RUN=${1:-r8}; DRY=0; [ "${2:-}" = "--dry" ] || [ "${1:-}" = "--dry" ] && DRY=1; [ "$RUN" = "--dry" ] && RUN=r8
TOOLS=$(cd "$(dirname "$0")" && pwd); REPO=$(cd "$TOOLS/../.." && pwd)
CAP=${CAP_OUT:-$HOME/Projects/Schemheim-testbuild/capture}   # run output (logs + mp4s), outside the repo
G=$HOME/.local/share/Steam/steamapps/common/Valheim
[ -e "$CAP/$RUN" ] && { echo "run $RUN already exists, pick another name"; exit 1; }
[ "$(git -C "$REPO" branch --show-current)" = main ] || { echo "repo is not on main"; exit 1; }
python3 "$REPO/tools/showcase/gen.py" --check
dotnet build -c Release "$REPO/src/Schemheim" -v q -nologo | tail -1
dotnet build -c Release "$TOOLS/director" -v q -nologo -p:ManagedDir="$G/valheim_Data/Managed" -p:BepInExDir="$G/BepInEx" | tail -1
REV=$(git -C "$REPO" rev-parse --short HEAD)
echo "ready: main $REV, blueprints $(md5sum "$REPO/tools/showcase/blueprints/Longhouse.blueprint" | cut -c1-8), world ${DIRECTOR_WORLD:-SchemheimShowcase3}"
avail=$(df --output=avail -BG "$CAP" | tail -1 | tr -dc 0-9); [ "$avail" -ge 8 ] || { echo "only ${avail}G free on disk; abort"; exit 1; }
[ $DRY = 1 ] && { echo "dry run: stopping before the game starts"; exit 0; }
export DIRECTOR_BLUEPRINT=${DIRECTOR_BLUEPRINT:-Longhouse} DIRECTOR_WORLD=${DIRECTOR_WORLD:-SchemheimShowcase3} DIRECTOR_BUILD_MAX=${DIRECTOR_BUILD_MAX:-600}
flock "${HEAVY_LOCK:-$HOME/help/tmp/showcase-heavy.lock}" nice -n 10 bash "$TOOLS/run.sh" "$RUN" "${MIN:-25}"
grep -o "built [0-9]*/[0-9]*[^d]*" "$CAP/$RUN/status.log" | tail -1 || true
BP=${DIRECTOR_BLUEPRINT:-Longhouse} REV=$REV python3 "$TOOLS/encode.py" "$RUN" "$CAP/$RUN/ingame.mp4"
echo "clip: $CAP/$RUN/ingame.mp4   (send with: vantis-preview $CAP/$RUN/ingame.mp4)"
