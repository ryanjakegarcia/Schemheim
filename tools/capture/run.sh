#!/usr/bin/env bash
# One off-screen, silent Valheim capture run for the Schemheim showcase.
# Backs up everything it touches and restores it on exit (byte-checked).
set -uo pipefail
RUN=${1:?run name}
MIN=${2:-20}
TOOLS=$(cd "$(dirname "$0")" && pwd); REPO=$(cd "$TOOLS/../.." && pwd)
CAP=${CAP_OUT:-$HOME/Projects/Schemheim-testbuild/capture}
OUT=$CAP/$RUN
GAME="$HOME/.local/share/Steam/steamapps/common/Valheim"
BEP="$GAME/BepInEx"
PREFS="$HOME/.config/unity3d/IronGate/Valheim/prefs"
BK=$OUT/backup
# restore() puts back whatever the backup holds, so a backup left by an earlier run of this name
# would reinstall that run's Schemheim.dll or blueprints. Each run needs a fresh name.
[ -e "$BK" ] && { echo "$BK already exists (run name used before); pick another name" >&2; exit 1; }
mkdir -p "$OUT/frames" "$BK"

if ps -eo comm | grep -qx 'valheim.x86_64'; then echo "Valheim already running; abort" >&2; exit 1; fi
SCHEM_DLL=$BEP/plugins/Schemheim/Schemheim.dll; JOT=$BEP/plugins/Jotunn/Jotunn.dll; BPDIR=$BEP/config/Schemheim/blueprints
SHOWCASE="Longhouse Watchtower Storehouse"
[ -e "$BEP/plugins/SchemheimDirector" ] && { echo "plugins/SchemheimDirector already exists (left from an earlier run?); abort" >&2; exit 1; }
[ -f "$JOT" ] || [ -f "$JOT.off" ] || { echo "no Jotunn.dll or Jotunn.dll.off; abort" >&2; exit 1; }
avail=$(free -g | awk '/^Mem:/{print $7}')
if [ "$avail" -lt 6 ]; then echo "only ${avail}G free; abort" >&2; exit 1; fi

# --- backup
cp -p "$PREFS" "$BK/prefs"
cp -p "$BEP/LogOutput.log" "$BK/LogOutput.log" 2>/dev/null || true
cp -p "$BEP/config/fenari.Schemheim.cfg" "$BK/fenari.Schemheim.cfg"
(cd "$BEP/config/Schemheim" && find . -type f | sort) > "$BK/schemheim-config-files.txt"
(cd "$HOME/.config/unity3d/IronGate/Valheim" && find . -type f | sort) > "$BK/save-files.txt"
# The state this run changes, as it really is now, so restore puts back exactly that.
[ -f "$SCHEM_DLL" ] && cp -p "$SCHEM_DLL" "$BK/Schemheim.dll.was"
JOT_WAS_ON=0; [ -f "$JOT" ] && JOT_WAS_ON=1
mkdir -p "$BK/blueprints"
for b in $SHOWCASE; do [ -f "$BPDIR/$b.blueprint" ] && cp -p "$BPDIR/$b.blueprint" "$BK/blueprints/"; done

restore() {
  if [ -n "${PID:-}" ]; then
    KIDS=$(pstree -p "$PID" 2>/dev/null | grep -o '([0-9]*)' | tr -d '()' | grep -vx "$PID")
    for k in $KIDS; do kill "$k" 2>/dev/null || true; done
    for _ in $(seq 60); do alive=0; for k in $KIDS; do kill -0 "$k" 2>/dev/null && alive=1; done; [ $alive = 0 ] && break; sleep 1; done
    kill "$PID" 2>/dev/null || true
    for _ in $(seq 60); do kill -0 "$PID" 2>/dev/null || break; sleep 1; done
    kill -0 "$PID" 2>/dev/null && kill -KILL "$PID" 2>/dev/null || true
  fi
  # game is gone (it is gamescope's only child); let the encoder take the last frames
  [ -n "${VCAP:-}" ] && wait "$VCAP"; rmdir "$OUT/frames" 2>/dev/null || true
  # now undo every change
  if [ -f "$BK/Schemheim.dll.was" ]; then cp -p "$BK/Schemheim.dll.was" "$SCHEM_DLL"; else rm -f "$SCHEM_DLL"; fi
  rm -f "$BEP/plugins/SchemheimDirector/SchemheimDirector.dll"
  rmdir "$BEP/plugins/SchemheimDirector" 2>/dev/null || true
  [ "$JOT_WAS_ON" = 0 ] && [ -f "$JOT" ] && mv "$JOT" "$JOT.off"
  for b in $SHOWCASE; do
    if [ -f "$BK/blueprints/$b.blueprint" ]; then cp -p "$BK/blueprints/$b.blueprint" "$BPDIR/"; else rm -f "$BPDIR/$b.blueprint"; fi
  done
  cp -p "$BEP/LogOutput.log" "$OUT/LogOutput.log" 2>/dev/null || true
  [ -f "$BK/LogOutput.log" ] && cp -p "$BK/LogOutput.log" "$BEP/LogOutput.log"
  cp -p "$BK/fenari.Schemheim.cfg" "$BEP/config/fenari.Schemheim.cfg"
  cp -p "$BK/prefs" "$PREFS"
  cmp -s "$BK/prefs" "$PREFS" && echo "prefs restored" || echo "WARNING prefs restore failed"
  cmp -s "$BK/fenari.Schemheim.cfg" "$BEP/config/fenari.Schemheim.cfg" && echo "cfg restored" || echo "WARNING cfg"
  (cd "$BEP/config/Schemheim" && find . -type f | sort) | diff "$BK/schemheim-config-files.txt" - > "$OUT/new-config-files.diff" && echo "schemheim config dir unchanged" || { echo "schemheim config dir changed:"; cat "$OUT/new-config-files.diff"; }
  (cd "$HOME/.config/unity3d/IronGate/Valheim" && find . -type f | sort) | diff "$BK/save-files.txt" - > "$OUT/new-save-files.diff" ; echo "save dir diff:"; cat "$OUT/new-save-files.diff"
  [ -x "$HOME/Modding/valheim-stage/schemheim" ] && "$HOME/Modding/valheim-stage/schemheim" status || true
}
trap restore EXIT

# --- install (plugin on for this run only)
cp "$REPO/src/Schemheim/bin/Release/net48/Schemheim.dll" "$BEP/plugins/Schemheim/Schemheim.dll"
[ "$JOT_WAS_ON" = 0 ] && mv "$JOT.off" "$JOT"
mkdir -p "$BEP/plugins/SchemheimDirector"
cp "$TOOLS/director/bin/Release/net48/SchemheimDirector.dll" "$BEP/plugins/SchemheimDirector/"
cp "$REPO/tools/showcase/blueprints/Longhouse.blueprint" "$REPO/tools/showcase/blueprints/Watchtower.blueprint" "$REPO/tools/showcase/blueprints/Storehouse.blueprint" "$BEP/config/Schemheim/blueprints/"

cd "$GAME"
export SteamAppId=892970
# SILENCE: this process alone gets no audio output (no global pactl change).
export PULSE_SERVER=unix:/nonexistent/schemheim-cap-no-audio
printf 'pcm.!default { type null }\n' >"$OUT/asound-null.conf"
export ALSA_CONFIG_PATH="$OUT/asound-null.conf"
export SDL_AUDIODRIVER=dummy
export PIPEWIRE_REMOTE=/nonexistent/schemheim-cap-no-audio
export DIRECTOR_OUT="$OUT"
W=${CAP_W:-1280}; H=${CAP_H:-720}
gamescope --backend headless -W $W -H $H -w $W -h $H -- \
  ./start_game_bepinex.sh ./valheim.x86_64 -logFile "$OUT/player.log" \
  -screen-width $W -screen-height $H -screen-fullscreen 0 &
PID=$!
echo "gamescope pid $PID out $OUT"
# The director can only write JPG files; vantis-capture encodes them in chunks and deletes each
# chunk once encoded, so the frames never pile up on disk (user rule, 2026-12-16).
vantis-capture dir "$OUT/raw.mp4" "$OUT/frames" --until-pid "$PID" --chunk 300 >"$OUT/vcap.log" 2>&1 &
VCAP=$!
# Stop the game if the encoder dies, so frames cannot pile up unencoded (the director also quits
# on a backlog), or at the wall-clock cap.
end=$((SECONDS + MIN * 60))
while kill -0 "$PID" 2>/dev/null && [ $SECONDS -lt $end ]; do
  kill -0 "$VCAP" 2>/dev/null || { echo "encoder exited early (see vcap.log); stopping the game"; break; }
  sleep 5
done
echo "run ended"
