# In-game capture

Films a blueprint being loaded and autobuilt in real Valheim, off-screen and silent, for the showcase.

    tools/capture/recapture.sh RUN [--dry]

Only run it without `--dry` once the user has OK'd an in-game run: `run.sh` turns the Schemheim
plugin on in the real Valheim install, plays a throwaway world (`DIRECTOR_WORLD`) in headless
gamescope with no audio, then restores prefs and config, puts the Schemheim and Jotunn plugins and
any blueprints named Longhouse, Watchtower or Storehouse back exactly as they were, and diffs the
config and save folders. It stops the game if the encoder dies, and the director quits itself once
over 1,800 frames wait unencoded. `HEAVY_LOCK` overrides the heavy-work lock file.

- `director/` is a BepInEx helper plugin that does the clicking and flies the camera (throwaway
  character, god mode, materials, tools kept repaired, monsters removed).
- Walk and stations come from the loaded blueprint's footprint (`director/CaptureLayout.cs`): the
  hologram is centred on the flattest nearby site, a workbench goes outside each side and a
  stonecutter beside the south one, and the character circles outside. Hammer assistance only builds
  what a ray from the eye can reach, so once the walls are up the indoor pieces need a second loop
  inside them: after 90 s with nothing built the walk switches loop, and the build ends when two loops
  in a row built nothing (or at `DIRECTOR_BUILD_MAX`). Materials are topped up to two stacks each.
  `CaptureLayoutTests` dry-runs all of this offline against the showcase blueprints, with every wall
  already standing.
- Output goes to `$CAP_OUT/RUN` (default `~/Projects/Schemheim-testbuild/capture/RUN`), outside the repo.
- No frame dumps: the director writes JPGs, and `vantis-capture dir` encodes them into `raw.mp4` in
  300-frame chunks, deleting each chunk once encoded. `encode.py` cuts the captioned clip
  (`ingame.mp4`) from `raw.mp4`.
- Knobs: `DIRECTOR_BLUEPRINT` (Longhouse, Watchtower, Storehouse), `DIRECTOR_BUILD_MAX` (seconds of
  autobuild, default 600), `MIN` (wall-clock cap in minutes, default 25).
- Heavy: runs under `flock "${HEAVY_LOCK:-$HOME/help/tmp/showcase-heavy.lock}"` and `nice`, needs 6 GB of
  free RAM and 8 GB of free disk.
