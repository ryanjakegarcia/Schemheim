<p align="center">
  <img src="package/banner.png" alt="Schemheim: Litematica-style blueprints for Valheim" width="900">
</p>

<p align="center">Plan it. Gather it. Build it.</p>

<p align="center">
  <img src="package/build.gif" alt="A longhouse hologram turning into a finished wooden building" width="600">
</p>

A client-only blueprint mod for Valheim, inspired by Litematica. Load or capture a building, position a private hologram, and build it with your normal hammer.

Schemheim is a fork of [Buildheim](https://github.com/AugusDogus/Buildheim) by AugusDogus, which itself grew out of [PlanBuild](https://github.com/sirskunkalot/PlanBuild). See [Acknowledgments and license](#acknowledgments-and-license).

**Only you need the mod.** The server and other players do not need Schemheim. Your blueprint stays local; the pieces you build become ordinary world objects. Building uses materials from your inventory.

## Installation

In your r2modman profile:

1. Install **BepInExPack Valheim 5.4.2333 or newer** and **Jötunn 2.30.0 or newer**.
2. Copy this project's `Schemheim.dll` into a folder under `BepInEx/plugins`. Remove any Buildheim or PlanBuild DLL when switching. Keep only one Schemheim DLL in the profile.
3. Launch with **Start modded**, join a world, and press **End**.

Download a ZIP from [Releases](https://github.com/ryanjakegarcia/Schemheim/releases) or [Actions](https://github.com/ryanjakegarcia/Schemheim/actions), or build the DLL using the [development instructions](docs/DEVELOPMENT.md). Use this project's build: the Buildheim and PlanBuild packages have different plugin IDs and config files. Restart Valheim after replacing the DLL.

**Compatibility:** compilation and automated checks pass against Valheim **1.0.7**, BepInExPack **5.4.2350**, and Jötunn **2.30.0**. This is a development build. The new UI, targeting, and reconnect workflow still need in-game validation; multiplayer compatibility is not yet fully verified.

## Your first build

1. Press **End**, open **Blueprints**, and click **Open folder** to open your configured blueprint directory. Put `.blueprint` or `.vbuild` files there. Extract downloaded ZIPs first. Subfolders work too. Fresh installs use `BepInEx/config/Schemheim/blueprints` inside your profile.
2. Return to the Blueprints tab and click **Refresh**. Choose a building to load its hologram and open the **Build** tab. Blueprints in subfolders show as `folder/name`. Each row shows a top-down footprint thumbnail, the size in metres, the piece count, a red **N unavailable** badge when the blueprint uses pieces your game does not have, and tags: size (`small`, `medium`, `large`), main material such as `wood` or `stone`, `snap` for blueprints with snap points, `duplicate` when another blueprint in the folder has the same pieces in the same places (whatever the file is called or where it was captured), and folder names. Hover a row to see its piece types, snap points, creator, category, description and unavailable pieces under the list. Click **Tags** on a row to add your own; they are saved in `.schemheim-tags.json` in the blueprint folder. With many files, type in the search box: every word must appear in the name, its folder path or a tag, in any order, ignoring case. `tag:wood` matches tags only. Once a blueprint has been read, `piece:stone` finds blueprints with a piece type containing `stone`, `pieces>100` or `pieces<50` (also `>=`, `<=`, `=`) compares the piece count, and `by:ragnar` matches the creator from the start. A leading `-` hides what a word matches: `-tag:large`, `-dock`. Click the star on a row to mark a favourite: favourites are listed first, and **Favourites only** beside the search box adds `tag:favourite` to the search (**Show all** removes it). The order button beside the search box names the order in use and steps through **Usual order**, **Recent first** (the blueprints you loaded most recently at the top, newest first, with how long ago each was loaded), **Most pieces**, **Largest** (footprint area) and **Newest file**; favourites stay first in each order except Recent first, and blueprints not read yet go last. The recent list is kept per player in `recent-blueprints.json` in the Schemheim data folder (`BepInEx/config/Schemheim`).
3. Close the planner and position the hologram with the shortcuts below. Loading or moving a hologram does not spend materials.
   To align it with an existing building, aim at that building's snap point before opening the planner, then click **Snap to target** in the Build tab.
4. Open **Materials** to see what you need. Gather supplies and carry the materials for the pieces you want to place.
5. Select **Click to build**, close the planner, and equip your normal hammer. Aim at a missing hologram piece and click. Schemheim selects its recipe, position, and rotation, then Valheim checks and places it.

Completed pieces disappear from the hologram as they are detected in the loaded world.

To make your own blueprint, use **New blueprint** in the Blueprints tab or open **Capture**.

## Capture a building

1. Enter a blueprint name and choose **Select / edit box**.
2. Aim at a surface and **left-click** to set corner **A** (cyan). **Right-click** sets opposite corner **B** (orange). A visible box shows the capture area.
3. Adjust the last corner you clicked with **Ctrl + wheel** (forward/back), **Ctrl + X + wheel** (sideways), or **Alt + wheel** (height). Steps are 0.1 m; hold **Shift** for 1 m. **Middle-click** switches which corner you adjust. Click either mouse button again to reposition that corner at your aim point.
4. Enclose the whole building, including its foundation and roof. If both corners are at ground level, raise B with **Alt + wheel**. The box needs width, height and depth.
5. Press **End** to review the corners, box dimensions and piece count, then choose **Save blueprint**. Use **Select / edit box** again to refine it.

Capture includes loaded, player-built pieces whose placement points lie inside the box. Pieces may extend beyond those points, so leave room around the building. Corner A becomes the blueprint origin. Existing files are never overwritten.

While selecting, mouse clicks pick corners without attacking, placing or removing pieces. Your loaded placement is temporarily hidden and autobuild is turned off. Opening the planner ends selection mode; **Clear selection** removes the box. Selection corners last for the current world session.

## Positioning controls

Use these with a hologram loaded and the planner closed. The wheel shortcuts also need a build tool (hammer, hoe or cultivator) in your hands; without one, Ctrl crouches and the wheel zooms the camera as usual. Movement follows your camera's horizontal facing direction.

| Control | Action |
| --- | --- |
| **End** | Open or close the planner |
| **Ctrl + wheel** | Move forward or backward |
| **Ctrl + X + wheel** | Move sideways |
| **Alt + wheel** | Raise or lower the hologram |
| **Ctrl + Alt + wheel** | Rotate the hologram |
| **Shift** with a positioning shortcut | Use larger steps |
| **Home** | Toggle autobuild while the planner is closed |
| **F7** | Enable or disable the current placement while the planner is closed |
| **F8** | Show or hide Schemheim's HUD while the planner is closed |

Ctrl, Alt, X and Shift are the defaults. The `Positioning` config section can change them (see [Files and settings](#files-and-settings)).

The Build tab's **Snap to target** action aligns the closest snap point in the loaded blueprint with the snap point on the building you aimed at. Position and rotate the hologram roughly first, aim near the desired connection on an existing piece, then open the planner and click the action. Rotation stays unchanged. Custom `#SnapPoints` markers are used when present; otherwise Schemheim reads the native snap points from the blueprint's pieces, including old captures and `.vbuild` files. If either side has no snap points or the aim misses a building, the position is left unchanged.

Normal steps are **0.1 m** and **22.5°**. Hold Shift for **1 m** and **90°**. Rotation lands on the normal hammer's angle grid, so blueprints whose pieces use standard angles remain compatible with ordinary hammer replacements. Existing saved placements keep their exact angles until you explicitly rotate them. Imported blueprints can still contain nonstandard piece angles.

Building pauses while positioning modifiers are held, and the wheel does not also zoom the camera or rotate the hammer piece. These shortcuts take priority over crouching and sitting while positioning.

The planner slides open and closed with Valheim's inventory timing and uses its opening and closing sounds. Closing releases controls immediately; toggling again during the slide reverses its direction.

**Unlocked/Locked** beside the position readout in the Build tab freezes the hologram: the positioning keys, **Move to my feet**, **Snap to target** and **Mirror left/right** leave it alone until you unlock it. The lock is saved with the placement.

**Fit to ground** moves the hologram up or down so its bottom layer rests on the terrain: the piece highest above the ground ends up on it, so nothing floats and the rest sink in. Use it after dropping a blueprint on a slope, then check the ground summary in the Build tab title.

**Undo move** beside it puts the hologram back where it was before the last move, up to 20 moves back. Wheel steps less than a second apart count as one move; **Move to my feet**, **Snap to target** and **Fit to ground** are always a move of their own. Loading, resuming or mirroring a blueprint starts a fresh history.

Loading a blueprint, and **Move to my feet** in the Build tab, put its lowest piece at your feet, so a capture whose corner A was above the base does not land underground. Corner A stays the file origin. A restored placement keeps its saved position. Positioning shortcuts appear while you hold a positioning modifier, unless you hide the HUD.

### Mirror and save copies

**Mirror left/right** in the Build tab flips the loaded blueprint across its own left-right axis, in place: position, rotation and layer choice stay, and the mirrored copy is what the placement saves. Click it again to undo. Pieces that look the same from both sides (walls, floors, beams, stairs, most roofs) land exactly. One-sided pieces such as roof corners keep their own shape, so they may need turning by hand.

**Save as blueprint** writes the loaded blueprint, mirrored or not, to your blueprint folder as `<name> mirrored.blueprint` or `<name> copy.blueprint`, numbered if that name is taken. It never overwrites a file.

Click the **>** beside **Save as blueprint** to switch it to **Save remaining**, which writes only the pieces not built yet as `<name> remaining.blueprint`, with the original's snap points, creator, category and description. Use it to share a half-finished build or continue it elsewhere. Wrong pieces, wrong rotations and pieces your game cannot show count as not built. If every piece is built nothing is written; if none is, the copy matches the original and the status line says so.

**Swap & save** in the Build tab converts the loaded blueprint from one material to another, like Litematica's replace block, and saves the result as `<name> <material>.blueprint` beside the original. Click the button to its left to choose the pair: wood, darkwood and iron wood swap beams, 2 m poles and (wood and darkwood) roofs; stone swaps its 1x1 and 2x1 walls for black marble. Pieces without a same-size match keep their material, and the status line says how many were swapped, left alone, or missing from this game. The hologram you are building is not changed; load the copy from the Blueprints tab.

## Check the site before building

The Build tab title compares the bottom layer with the terrain under it, for example `ground: 4 float ≤1.2 m, 2 buried ≤0.5 m` or `ground OK`. It counts pieces more than 0.3 m above or below the ground, so you know whether to raise the ground, dig, or move the hologram. Only loaded terrain is checked; built pieces do not count as ground.

Schemheim also estimates structural support before you build. It runs Valheim's support rule over the blueprint's own pieces: pieces touching terrain hold full support, support falls off with distance, faster sideways than downward, and each material has its own limits. Pieces that are already built, in the blueprint or within 1 m around it (such as the house an extension attaches to), use the support the game reports. The Build tab counts the pieces that would lack support (`| 3 unsupported`), and the crosshair info names them (`would lack support (7/10)`). It is an estimate: pieces resting on rocks or other non-building objects show as unsupported even when they would hold. Set `Support estimate` to false to turn it off, for example if it slows a very large blueprint.

## Choose how to build

| Mode | What happens |
| --- | --- |
| **Preview only** | See the hologram and select and place hammer pieces yourself. |
| **Click to build** | Aim at a missing hologram piece and click. Its recipe and alignment are selected for you. |
| **Autobuild** | Walk with your hammer equipped. Nearby eligible pieces are placed without aiming or clicking. |

Both assisted modes find real placement surfaces around the chosen piece, so your crosshair does not have to hit its support surface precisely. Normal hammer reach, line of sight, recipe knowledge, crafting stations, placement restrictions, stamina, and durability still apply. The HUD explains placement failures when Valheim supplies a reason.

Autobuild attempts at most one piece every half-second and respects the hammer cooldown. Menus and putting away the hammer pause it. Press **Home** to turn it off. Loading another blueprint, dying, or reconnecting turns autobuild off as well.

Autobuild builds in a sound order: it prefers pieces that would hold if placed right now, given what is already built and the terrain, and takes a piece that would fall only when nothing else in the shown layers is left. The crosshair info marks such a piece `build what holds it first`. Click to build leaves the choice to you.

### Take a break

Press **F7**, or choose **Disable placement** in the Build tab, to hide the hologram and its HUD and stop all build assistance. Your position, layers and material checklist stay saved. Normal hammer building and camera controls work while the placement is disabled, and you can still use the Materials tab and record chest contents while gathering.

Press **F7** again or choose **Enable placement** to resume. Disabling turns autobuild off; enable it again explicitly when ready. The placement stays disabled across reconnects until you enable it.

To hide only the build status and shortcut hints, press **F8** or use **Hide HUD** at the top of the planner. Use the same key or **Show HUD** to bring it back. This preference persists across restarts and does not change the hologram or build mode, including autobuild.

The selected blueprint piece uses Valheim's normal hammer preview and invalid-placement coloring. Blocked targets remain highlighted in the hologram. Valheim's native info card shows the hovered hammer piece's name, icon, material costs and crafting station, with shortage colors for materials missing from your inventory. A visible preview does not bypass material, reach or placement requirements.

Build status appears for the current target and hides when there is no target or you put the hammer away. Capture and positioning keep their own instructions visible while active. The compact status panel avoids the native building UI and stamina bar.

In click-to-build mode, aim at the piece's visible shape. In autobuild mode, the hammer preview shows the next candidate for half a second before its attempt. Autobuild skips pieces whose materials or recipe requirements are missing and rechecks the shown layers as you move. An unsuccessful attempt advances to another candidate.

## Build from the bottom up

In the Build tab, choose **Bottom** to show the lowest occupied layer. Finish it, then use **Next** to move upward. **Previous** moves down, and **All layers** shows the whole blueprint again. Empty layers are skipped.

The **Mode** button cycles how the selected layer limits the hologram, after Litematica's layer modes:

| Mode | Shows |
| --- | --- |
| **Single** | Only the selected layer |
| **Above** | The selected layer and every layer above it |
| **Below** | The selected layer and every layer below it |
| **Range** | From the selected layer up to a top layer. **Top +** and **Top -** grow or shrink it; **Previous** and **Next** move the whole range |

Only pieces in the shown layers are drawn and eligible for assisted building. Autobuild does not advance layers automatically. **All layers** shows everything in any mode; choosing a layer again resumes the mode.

**Layer height** ranges from **0.5 to 4 m**, with a **2 m** default. A piece belongs to the layer containing its origin, so a tall wall can extend beyond that layer. Changing the layer height returns a selected layer to the bottom.

## Verify what you built

The hologram doubles as a verifier, like Litematica's. Every half second Schemheim compares the loaded world with the blueprint and tints pieces that disagree:

| Colour | Meaning |
| --- | --- |
| **Cyan** | Missing: nothing is built here yet |
| **Red** | Wrong piece: a different piece is built at this spot |
| **Orange** | Wrong rotation: the right piece, turned the wrong way |
| **Magenta** | Not in the blueprint: a player-built piece inside the blueprint that it does not contain |
| **Violet** | Missing, and would lack support once built (see [Check the site before building](#check-the-site-before-building)) |

Pieces that share an origin on purpose, such as a wall and a beam or two crossing beams, are matched individually and never flagged against each other. The Build tab shows the counts next to the built total.

Aim at any hologram piece, with or without a hammer, and the HUD names it, its state and its layer. Aim at a magenta piece and the HUD says it is not in the blueprint. Hammer assistance will not try to build over a red or orange piece; remove it first, then build the missing piece as usual.

**Verify overlay** in the Build tab, or the `Verify overlay` setting, turns the tints and magenta extras off so the hologram shows only what is left to build. Red and orange pieces still count as unbuilt for materials and assistance.

**Restrict placement** in the Build tab, or the `Restrict placement` setting, makes the hammer refuse an ordinary placement inside the blueprint unless it matches a missing blueprint piece in position, piece and rotation. The message explains what the blueprint wants there. Placements outside the blueprint are never affected. Assisted and autobuilt pieces always pass. This is off by default.

## Materials and gathering

The Materials tab lists costs for unfinished pieces. Switch between the whole blueprint and the layers the hologram shows (**Shown layers**). **Export CSV** saves the current view, with need, bag, chest and gather counts and your checkmarks, to `BepInEx/config/Schemheim/exports/` as a spreadsheet-ready file. Exports are never overwritten. **Copy list** puts a plain-text shopping list for the same view on the clipboard: material totals, then the materials and piece count for each crafting station, with pieces that need no station last. When the view spans more than one layer, a **By layer** part follows, bottom to top: each layer that still has unfinished pieces, with its number and height range as the Build tab counts them (`Layer 2 (2.0–4.0 m, 12 pieces)`) and its material totals, so you can gather for the floor you build next. **CSV by layer** saves that breakdown as `<name>-by-layer-<time>.csv` with one row per layer and material.

| Column | Meaning |
| --- | --- |
| **Need** | Materials required for the remaining pieces |
| **Bag** | Materials currently in your inventory |
| **Chests** | Last known contents of chests you have opened |
| **Gather** | What is still missing after bag and chest counts |

Open chests normally while a blueprint is loaded to record their contents. Opening the same chest again updates its count instead of counting it twice. Changes in observed, loaded chests update their counts; unloaded chests retain their last known contents. Those counts can become stale if someone moves items. **Forget chests** clears the observations.

Check off individual materials, use **Check stocked** to mark rows with nothing left to gather, or **Check all** to mark the current list. **Reset checks** clears your marks.

**Checkmarks are gathering notes.** They do not change quantities or authorize building. Chest contents are never withdrawn automatically: the materials must be in your own inventory when you build. Costs exclude unavailable pieces, which the planner reports. Completion counts reflect construction detected in the loaded world.

## Pick up where you left off

Your active hologram is saved automatically for each character and world, including:

- A copy of the blueprint and its position and rotation.
- Layer height, selected layer, layer mode and range.
- Gathering checkmarks and whether you chose Preview only.
- Whether the placement is enabled or disabled.

Reconnect with the same character to the same world to restore it. Moving the original blueprint file does not lose the saved plan. **Autobuild is always off after reconnecting.** Chest observations last only for the current world session.

There is one active hologram per character and world. Loading another blueprint **parks** the current one with its position, layers and checklist: it appears at the top of the Blueprints tab under *Parked placements*, with its distance from you. **Resume** swaps it back in, parking whatever was active. **Delete** asks for a second click. Up to 20 placements can be parked per character and world. **Clear hologram** discards the active placement without parking it. If a save cannot be read, the planner reports the problem and preserves the file.

## Files and settings

These paths are relative to your r2modman profile:

| Path | Contents |
| --- | --- |
| `BepInEx/config/Schemheim/blueprints` | Imported and captured blueprints |
| `BepInEx/config/Schemheim/placements` | Saved holograms and gathering notes |
| `BepInEx/config/fenari.Schemheim.cfg` | Planner, autobuild, placement and HUD keys; HUD visibility; verify overlay; restrict placement; hologram opacity; support estimate on/off; pooled Blueprints tab rows (experimental); positioning keys; blueprint directory |
| `BepInEx/LogOutput.log` | Mod loading messages and errors |

The configuration file is created on first launch. `Pool blueprint rows` (experimental, off by default) makes the Blueprints tab build only the rows on screen and reuse them as you scroll, which is faster for libraries of several hundred blueprints; it takes effect within half a second, even with the tab open. Its `Positioning` section sets the keys held with the mouse wheel: `Move modifier` (Ctrl), `Height modifier` (Alt), `Sideways key` (X) and `Large step modifier` (Shift). They apply to the hologram and to capture corners, and the on-screen hints follow them. Ctrl, Alt, Shift and Cmd work from either side of the keyboard. If two keys are the same or one is unset, the defaults are used and the log says why.

Switching from Buildheim or PlanBuild preserves your setup: Schemheim copies `augusdogus.Buildheim.cfg` (or, failing that, `marcopogo.PlanBuild.cfg`) into its new config file if one does not already exist, including custom keys and blueprint directories. If the profile already has `BepInEx/config/Buildheim` or `BepInEx/config/PlanBuild` and no Schemheim data folder, it continues using that existing folder for blueprints and saved placements. Fresh installs use the Schemheim paths above. Original files are preserved.

## Blueprint support

Schemheim reads `.blueprint` and `.vbuild` files, up to **10,000 pieces** and **8 MB** per file:

- PlanBuild `.blueprint`, both piece line versions (with and without scale). The `#Name`, `#Creator`, `#Description` and `#Category` headers are kept, and **Save as blueprint** writes them back.
- `.blueprint` files from Infinity Hammer and the Expand World mods. Their metadata headers, object data and spawn chance columns are ignored, so every piece is shown; rows under headers Schemheim does not know are skipped, counted in the load message and written back as read in copies and saved placements (a mirror drops them, as it does terrain); and the PlanBuild center marker (`piece_bpcenterpoint`) is not loaded.
- BuildShare `.vbuild`.

Files saved on any system language load the same way, including old files written with decimal commas. If a line can't be read, the message names its line number.

**Export** in the Build tab writes the loaded blueprint for other mods to `BepInEx/config/Schemheim/exports/`, never overwriting (a second export is numbered, `Dock 2.vbuild`). The **>** button beside it switches the format: BuildShare `.vbuild` (names and transforms only, so snap points, scale, sign text and the creator, description and category headers are left out) or Infinity Hammer `.blueprint` (everything Schemheim loaded, with a `piece_bpcenterpoint` origin). The status line says what the chosen format left out. Copy the file into the other mod's blueprint folder.

- Terrain edits (`#Terrain`, `#TerrainHeight`, `#TerrainPaint`) and container contents are not applied; loading says so when a file has terrain. Copies, material swaps and saved placements keep the terrain lines as read (mirrored copies drop them). Custom snap markers are preserved and used by **Snap to target**.
- Pieces with nonstandard scales can be displayed but cannot be placed by hammer assistance.
- Modded pieces require their original piece mods, including on the server when those mods require it. When some are missing, loading names them, most frequent first, and `BepInEx/LogOutput.log` lists them all.
- Assisted building requires resource costs. Disable the world's free-build setting to use it.

When switching from the original PlanBuild, finish or remove its shared plans with the original mod first and back up affected worlds and characters. This version does not migrate its plan objects, runes, Plan Hammer, or totems. Existing local blueprint files can still be imported.

## Build

Use a **.NET 8 SDK** (or newer), a local Valheim installation, and BepInEx from your mod profile. From the repository root:

```sh
dotnet build src/Schemheim/Schemheim.csproj -c Release \
  -p:GameDir="/path/to/Valheim" \
  -p:BepInExDir="/path/to/profile/BepInEx"

dotnet test tests/Schemheim.Tests/Schemheim.Tests.csproj \
  -p:GameDir="/path/to/Valheim" \
  -p:BepInExDir="/path/to/profile/BepInEx"
```

The mod DLL is `src/Schemheim/bin/Release/net48/Schemheim.dll`. Install only the mod DLL, not game assemblies or the entire build directory. Building does not install or publish anything and does not modify the installed game assemblies. `Environment.props` can supply local paths; `BepInExDir` defaults to the game's `BepInEx` directory.

The client implementation lives in [`src/Schemheim/Client`](src/Schemheim/Client).

Tests cover blueprint parsing, material accounting, layer selection, autobuild scheduling, placement saves, and the game methods used by the hammer and input hooks. They do not run Unity. Runtime validation should include UI layout, modifier shortcuts, obstructed placement, inventory and chest transfers, reconnecting, and a vanilla server with an unmodded observer.

For bug reports, include the mod and Valheim versions, steps to reproduce, and relevant log entries. Include the blueprint file when the issue depends on a particular building.

[Development and releases](docs/DEVELOPMENT.md) · [Repository layout](docs/REPOSITORY.md) · [Changelog](CHANGELOG.md)

## Acknowledgments and license

Schemheim is a fork of [Buildheim](https://github.com/AugusDogus/Buildheim) by AugusDogus,
forked at version 1.2.1. Buildheim builds on [the original PlanBuild](https://github.com/sirskunkalot/PlanBuild),
created by MarcoPogo and developed with contributions from Jules, Algorithman, Dreous, and Jere.
Both use [Jötunn](https://github.com/Valheim-Modding/Jotunn). The hologram-and-fill workflow is
modelled on [Litematica](https://github.com/maruohon/litematica) for Minecraft.

Original Schemheim contributions are licensed under [MIT](LICENSE.md). Buildheim's contributions
retain their MIT license and PlanBuild code and artwork retain their WTFPL permissions; see the
[third-party notices](package/THIRD-PARTY-NOTICES.md). Font notices are preserved separately.

Like Buildheim, Schemheim is developed with AI coding assistance and is published on Thunderstore
under the AI Generated category.
