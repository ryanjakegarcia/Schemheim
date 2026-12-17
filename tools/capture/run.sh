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
mkdir -p "$OUT/frames" "$BK"

if ps -eo comm | grep -qx 'valheim.x86_64'; then echo "Valheim already running; abort" >&2; exit 1; fi
avail=$(free -g | awk '/^Mem:/{print $7}')
if [ "$avail" -lt 6 ]; then echo "only ${avail}G free; abort" >&2; exit 1; fi

# --- backup
cp -p "$PREFS" "$BK/prefs"
cp -p "$BEP/LogOutput.log" "$BK/LogOutput.log" 2>/dev/null || true
cp -p "$BEP/config/fenari.Schemheim.cfg" "$BK/fenari.Schemheim.cfg"
(cd "$BEP/config/Schemheim" && find . -type f | sort) > "$BK/schemheim-config-files.txt"
(cd "$HOME/.config/unity3d/IronGate/Valheim" && find . -type f | sort) > "$BK/save-files.txt"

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
  rm -f "$BEP/plugins/Schemheim/Schemheim.dll"
  rm -f "$BEP/plugins/SchemheimDirector/SchemheimDirector.dll"
  rmdir "$BEP/plugins/SchemheimDirector" 2>/dev/null || true
  [ -f "$BEP/plugins/Jotunn/Jotunn.dll" ] && mv "$BEP/plugins/Jotunn/Jotunn.dll" "$BEP/plugins/Jotunn/Jotunn.dll.off"
  rm -f "$BEP/config/Schemheim/blueprints/Longhouse.blueprint" "$BEP/config/Schemheim/blueprints/Watchtower.blueprint" "$BEP/config/Schemheim/blueprints/Storehouse.blueprint"
  cp -p "$BEP/LogOutput.log" "$OUT/LogOutput.log" 2>/dev/null || true
  [ -f "$BK/LogOutput.log" ] && cp -p "$BK/LogOutput.log" "$BEP/LogOutput.log"
  cp -p "$BK/fenari.Schemheim.cfg" "$BEP/config/fenari.Schemheim.cfg"
  cp -p "$BK/prefs" "$PREFS"
  cmp -s "$BK/prefs" "$PREFS" && echo "prefs restored" || echo "WARNING prefs restore failed"
  cmp -s "$BK/fenari.Schemheim.cfg" "$BEP/config/fenari.Schemheim.cfg" && echo "cfg restored" || echo "WARNING cfg"
  (cd "$BEP/config/Schemheim" && find . -type f | sort) | diff "$BK/schemheim-config-files.txt" - > "$OUT/new-config-files.diff" && echo "schemheim config dir unchanged" || { echo "schemheim config dir changed:"; cat "$OUT/new-config-files.diff"; }
  (cd "$HOME/.config/unity3d/IronGate/Valheim" && find . -type f | sort) | diff "$BK/save-files.txt" - > "$OUT/new-save-files.diff" ; echo "save dir diff:"; cat "$OUT/new-save-files.diff"
  "$HOME/Modding/valheim-stage/schemheim" status
}
trap restore EXIT

# --- install (plugin on for this run only)
cp "$REPO/src/Schemheim/bin/Release/net48/Schemheim.dll" "$BEP/plugins/Schemheim/Schemheim.dll"
mv "$BEP/plugins/Jotunn/Jotunn.dll.off" "$BEP/plugins/Jotunn/Jotunn.dll"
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
timeout "${MIN}m" tail --pid="$PID" -f /dev/null || true
echo "run ended"
