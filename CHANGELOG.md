## 0.1.0

### Fork

- Fork [Buildheim](https://github.com/AugusDogus/Buildheim) 1.2.1 as Schemheim. New plugin GUID `fenari.Schemheim`, config file `fenari.Schemheim.cfg`, and data folder `BepInEx/config/Schemheim`.
- Reuse existing Buildheim or PlanBuild data folders and copy `augusdogus.Buildheim.cfg` or `marcopogo.PlanBuild.cfg` settings on first launch, newest first.
- Mark Buildheim and PlanBuild as incompatible so only one hammer-assist mod hooks placement.

### Placing the hologram

- Drop a loaded blueprint, and **Move to my feet**, with its lowest piece at your feet instead of corner A, so captures do not land underground (#3).
- Make the positioning keys configurable in a new `Positioning` config section (move, height, sideways, large step). They drive hologram positioning and capture corners, and the hints show the chosen keys. Invalid combinations fall back to Ctrl, Alt, X and Shift.
- Add a position lock to the Build tab. A locked hologram ignores the positioning keys, Move to my feet, Snap to target and Mirror. It is saved with the placement; older saves load unlocked.
- Add **Fit to ground** to the Build tab: moves the hologram up or down so the bottom-layer piece highest above the terrain rests on it.
- Add **Undo move** to the Build tab: returns the hologram to its pose before the last move, up to 20 moves back. Quick wheel steps count as one move.
- Preserve blueprint snap points and add a Build-tab action to align a blueprint with an aimed building snap point. (Unreleased Buildheim change carried over.)
- Add **Mirror left/right** to the Build tab: flips the blueprint across its own left-right axis in place, keeping position, rotation and layers. The mirrored copy is what gets saved with the placement; mirror again to undo.
- Add `Hologram opacity` (0.05 to 0.9, default 0.3) for unbuilt hologram pieces.
- The positioning keys act only with a build tool out (hammer, hoe or cultivator). A restored placement no longer takes Ctrl (crouch) and Ctrl or Alt + wheel (camera zoom) away everywhere else.
- Typing in the planner's search, tag or capture-name box no longer closes the planner when the key is End (move to end of text), Escape, or a letter bound to the planner.

### Blueprints and placements

- Loading another blueprint parks the current placement instead of discarding it. The Blueprints tab lists parked placements (up to 20 per character and world) with Resume and two-click Delete. Each row says how far away it is and how long ago it was parked; these update in place, so walking with the tab open no longer rebuilds the whole list.
- List blueprints in subfolders as `folder/name`, so files with the same name stay apart.
- The Blueprints tab works again after changing worlds with `Pool blueprint rows` on (it threw every frame until a restart), and with recent blueprints first the "loaded N min ago" text updates in place instead of rebuilding the whole list every minute.
- Add a **Filter by name or folder** box to the Blueprints tab. Every typed word must appear in the name or its folder path, in any order, ignoring case. It filters parked placements too.
- Turn the Blueprints tab into a browser. Each row shows a top-down footprint thumbnail (shaded by height, computed from piece positions), the piece count and tags. Automatic tags: size (`small`, `medium`, `large`), main material (`wood`, `stone`, `iron`, `darkwood` and others), `snap` when the blueprint has snap points, its PlanBuild `#Category`, and its folder names. **Tags** on a row adds your own tags, saved in `.schemheim-tags.json` in the blueprint folder; an unreadable tag file is reported and never overwritten. The search box now matches tags as well, and `tag:wood` matches tags only. Files are read a few per frame, files over 8 MB get no thumbnail, and thumbnails are made only for rows on screen.
- Experimental: add `Pool blueprint rows` (Client section, off by default). When on, the Blueprints tab builds about 20 rows and rebinds them to the blueprints scrolled into view, instead of building every row, so large libraries rebuild and scroll without a hitch. Changing it rebuilds the list within half a second. Kept off until a playtest compares the two.
- Read blueprint files for the Blueprints tab on a background thread, one at a time, so a single large file (up to 8 MB) no longer stalls a frame while the list fills in. Refreshing the list keeps a read already under way for an unchanged file, so a slow file is not started over every half second.
- Show blueprint details in the Blueprints tab. Each row's line gives the size (width x depth x height in metres, from piece positions plus 1 m) and piece count, and a red **N unavailable** badge marks blueprints that use pieces this game does not have (worked out once a world is loaded). Hovering a row shows its piece, type and snap point counts, the PlanBuild creator, category and description, and which pieces are unavailable, in the line under the list.
- Add **Save as blueprint** to the Build tab: writes the loaded (for example mirrored) blueprint to the blueprint folder as a new, numbered file, never overwriting.
- Keep terrain sections (`#Terrain`, `#TerrainHeight`, `#TerrainPaint`) in copies, material swaps and saved placements, written back after `#Pieces` exactly as read, so a resumed placement still warns that its terrain is not applied. They are still not applied. Mirroring drops them, since terrain is not mirrored, and the status says so; sections over 10,000 lines or 1 MB are not kept.
- Add **Save remaining** to the Build tab (switch the save button with the **>** beside it): writes only the pieces not built yet as `<name> remaining.blueprint`, keeping snap points and metadata, so a half-finished build can be shared or continued elsewhere. Wrong pieces, wrong rotations and pieces this game lacks count as still to build. When everything is built nothing is written; when nothing is built yet the copy is written and the status says it matches the original.
- Add favourites to the Blueprints tab: the star on a row marks a blueprint as a favourite (the user tag `favourite` in `.schemheim-tags.json`), favourites are listed first, and **Favourites only** types `tag:favourite` into the search box (click **Show all** to remove it).
- Add search words to the Blueprints tab: `piece:stone` (a piece type containing the word), `pieces>100` and `pieces<50` (also `>=`, `<=`, `=`), `by:` (the creator, from the start), and a leading `-` to hide what any word matches.
- Tag blueprints that have a copy in the library `duplicate`: the same pieces in the same places, in any order, wherever they were captured and whatever the file is called (scale and piece text are ignored). Search `tag:duplicate` to list them.
- Add **Recent first** to the Blueprints tab, beside **Favourites only**: lists the 20 blueprints you loaded most recently first, newest first, with "loaded 5 min ago" on each row (the order button steps on to the next order). The list is per player, in `recent-blueprints.json` in the Schemheim data folder, written atomically and capped at 64 KB; a file that cannot be read is reported and never overwritten. Recent names missing from the current blueprint folder are hidden, not removed.
- Turn **Recent first** into an order button that names the order in use and steps through **Usual order**, **Recent first**, **Most pieces**, **Largest** (footprint area) and **Newest file**. Favourites stay first except under Recent first; blueprints not read yet go last.
- Add material swap to the Build tab, like Litematica's replace block: pick a pair such as **Wood to darkwood** or **Stone to black marble**, then **Swap & save** writes a copy (`<name> darkwood.blueprint`) with matching pieces converted and position, rotation, scale and sign text kept. Only pieces with a same-size equivalent are swapped (beams, 2 m poles and roofs across wood, darkwood and iron wood; 1x1 and 2x1 stone walls to black marble); the rest, and targets this game lacks, stay as they are and are counted in the status line. The table is unverified in game.
- Add **Export** to the Build tab: writes the loaded blueprint as a BuildShare `.vbuild` or an Infinity Hammer / Expand World `.blueprint` (switch with **>**) to the `exports` folder, numbered and never overwriting. Numbers are written in invariant notation, every export reads back into Schemheim, and the status says what the format left out (for `.vbuild`: snap points, scale, piece text and metadata).
- Name the pieces a blueprint needs but the game cannot show (missing piece mods) when it loads or restores, most frequent first, and log the full list.
- Import more community files: keep PlanBuild's `#Creator`, `#Description` (also the old multi-line section) and `#Category` headers and write them back in copies; read Infinity Hammer / Expand World files (lowercase headers, `#Center`, `#Coordinates`, `#Rotation`, data and chance columns, `#TerrainHeight`/`#TerrainPaint` and unknown sections are skipped; copies and saved placements write the unknown sections back as read, up to 10,000 lines and 1 MB, and a mirror drops them); skip comment lines, byte order marks and Windows line endings; keep commas in sign text. A bad line names its line number and the field that is wrong. Loading says when a file's terrain section is not applied, and the missing-piece warning says how many of the blueprint's pieces it is.
- Fix sign text holding a rare control character (such as U+0001) gaining a pair of quotes on every save and load.
- Fix saved lines for sign text holding `;`: the semicolon was stripped from the text but kept in the line, so a saved copy or placement could not be read back.
- Refuse `.vbuild` files with `;` in a piece name, which would save as an unreadable line.
- Keep a description wrapped in quotes as written when exporting for Infinity Hammer.
- Sign text and descriptions that only start like JSON load whole: `nullify the gate` used to load as no text, and `"Odin" watches you` as `Odin`. A value is decoded only when all of it is one JSON string, and the Infinity Hammer export quotes any text that would otherwise read back differently.
- A copy, capture, export or material CSV that fails part way (for example on a full disk) no longer leaves a truncated file behind to block the name.
- Saving a copy says how many rows under unknown `#` headers were not copied.
- One unreadable subfolder no longer empties the Blueprints tab: it is skipped, and the status says how many folders could not be read.
- Folder tags follow a changed `Directory` setting instead of keeping the old folder names.
- Piece positions and rotations are written with round-trip precision on the game's runtime (it kept 7 digits).

### Layers

- Add layer modes to the Build tab: Single, Above, Below and Range. Range has its own top layer, moves as a block, and is saved with the placement. Older placements restore as Single.

### Checking the site and the build

- Verify the loaded world against the blueprint: tint wrong pieces red, wrong rotations orange, and player-built pieces inside the blueprint that it does not contain magenta. Pieces that share an origin by design are matched individually. Counts appear in the Build tab; the `Verify overlay` toggle hides the tints.
- Name the hologram piece under the crosshair in the HUD, with its state and layer, whether or not a hammer is equipped.
- Compare the hologram's bottom layer with the terrain under it and show how many pieces float or are buried, and by how much, in the Build tab title.
- Estimate structural support before building with Valheim's support rule over the blueprint's pieces, the terrain and already-built pieces. The Build tab counts the pieces that would lack support, and the crosshair info names them.
- Count real pieces within 1 m of the blueprint, such as an existing house, as supports in the estimate, using the support the game reports.
- Tint missing pieces that would lack support violet in the verify overlay.
- Add `Support estimate` (on by default) to turn the support estimate, its tint and the support-first autobuild order off.
- The support estimate re-checks only pieces next to one whose support changed. A flat 10,000-piece iron floor now solves in about 16 ms instead of 180 ms.

### Building

- Autobuild prefers pieces that would hold if built now, so it builds supports before what they carry. It never stalls: when only unsupported pieces are left it takes them anyway.
- Autobuild works from the bottom layer up and, within a layer, from the middle of the footprint out to its edge, so walls no longer close off floors that are still missing. After each piece it starts again from the best remaining one, and a piece it could not place waits 3 seconds before it is tried again. Found in the first in-game run: the showcase Longhouse stalled at 65 of 217 pieces with "No reachable surface touches this piece".
- Add `Restrict placement`, off by default: inside the blueprint the hammer only places a piece where the blueprint wants that piece, and says what it wants instead.
- Hammer assistance skips spots occupied by a wrong piece or rotation and explains why.
- **Restrict placement** checks the world as it is at the click, not as of the last half-second refresh.
- Assistance lets go of the hammer once everything it can build stands: scaled imports and captured pieces the hammer cannot place (saplings, tools) no longer keep it on Repair.
- Automatic mode says why it is idle, for the first nearby piece it turned down: a locked recipe, missing materials, free build on, or a missing crafting station.
- Autobuild waits longer each time a placed piece falls again, and leaves it alone after 3 placements, saying so in the status, instead of re-placing it once a second.
- Restrict placement refuses a second piece on a planned spot that already holds one (built in another rotation, or marked wrong), instead of letting copies stack, and no longer says "wants Wood wall here, not Wood wall".
- The support estimate follows placements within about 2 seconds (it lagged up to 5), so autobuild prefers pieces that just became supported.
- A saved hologram that cannot be restored (unreadable, or its pieces' mod is off) is kept as `<world>-<player>-unrestored.json` instead of being overwritten by the next blueprint you load.
- When the hammer wears out mid-build, the status says so (repair it at a workbench) instead of still saying "Autobuilding" the last piece with nothing happening.

### Materials

- List materials still to gather first in the Materials tab, and say how many are left.
- Export the Materials tab as a CSV file to the `exports` folder, for the whole blueprint or the shown layers.
- Copy a plain-text shopping list from the Materials tab to the clipboard, with totals and a section per crafting station.
- Break the shopping list down by build layer: after the stations, **Copy list** adds a **By layer** part, bottom to top, with each layer that still has unfinished pieces headed like `Layer 1 (0.0–2.0 m, 34 pieces)`, numbered and banded like the Build tab. A blueprint on one layer gets the same list as before. **CSV by layer** saves the same breakdown as a CSV (`Layer,Range,Pieces,Material,Need`) beside the main export, which is unchanged.
- Stop counting a chest's items once the chest is broken. A chest that was only unloaded keeps its count.

## Buildheim history

Versions below are Buildheim releases by AugusDogus that Schemheim inherits.

## 1.2.1

- Restore ordinary hammer use when the blueprint is out of range or all pieces in the active layers are built.
- Show why hammer assistance is paused in the build HUD and planner.
- Respect disabled placement costs in hammer assistance and autobuild, including recipe, material and crafting-station requirements.

## 1.2.0

- Hide build status when no blueprint piece is targeted or the hammer is put away, and keep active status clear of the stamina bar.
- Show the hovered blueprint's name, icon and materials in Valheim's native info card, including shortage colors and the crafting-station indicator.
- Identify and highlight scenery, scaled imports and out-of-reach holograms before reporting why they cannot be built with the hammer.
- Return to ordinary Repair when no blueprint piece is targeted; blocked blueprint clicks cannot repair other structures behind the hologram.
- Keep the build HUD compact, show positioning shortcuts only while adjusting, and avoid Valheim's piece name and material costs.
- Keep locked recipes highlighted in the hologram and name the undiscovered materials, distinguishing them from hammer selection failures.
- Measure hammer reach to the aimed and supporting surfaces instead of the piece origin, including overhead pieces.
- Use Valheim's own hammer preview for the selected piece, avoiding overlapping renders and keeping its name in placement feedback.
- Pick click-to-build targets from visible mesh geometry instead of the empty space inside a whole-piece bounding box.
- Keep the next autobuild target visible between attempts, recheck its materials and selected layer, and prevent clicks from using a stale hammer recipe.

## 1.1.0

- Add an Open folder button to the Blueprints tab for the configured blueprint directory.

## 1.0.1

- Fix Thunderstore banner and screenshot links using public GitHub images pinned to the release tag.

## 1.0.0

- Prepare the first public Buildheim release with client-only blueprints, saved holograms, material checklists, and hammer autobuild.
- Add a consistent repository layout, matching package artwork, and validated release packages.
- Publish version tags to GitHub Releases and Thunderstore with the AI Generated category.

## 0.20.4

- Rotate blueprints on the normal hammer's 22.5-degree grid, with 90-degree turns while holding Shift. Preserve old placements until explicitly rotated.

## 0.20.3

- Replace radius capture with a dedicated Capture tab, two world-space corners and a visible selection box.
- Pick corners with left/right click, switch with middle click, and adjust them using modifier keys and the mouse wheel.
- Preview dimensions and piece count before saving. Capture uses corner A as its origin and preserves existing blueprint files.
- Suspend hammer assistance and consume combat/build clicks while selecting an area.
- Slide the planner in and out with Valheim inventory timing and reuse the inventory's opening and closing sounds.

## 0.20.2

- Enable or disable the current placement with F7 or the Build tab. Disabled placements hide their hologram and HUD and release hammer and positioning controls.
- Preserve disabled placements across reconnects, including their alignment, layers and material checklist. Disabling turns autobuild off.
- Show or hide Buildheim's HUD independently with F8 or the planner's header button. Remember the preference across restarts.

## 0.20.1 (Buildheim)

- Rename the mod, package, DLL and planner to Buildheim.
- Give Buildheim its own plugin ID and settings file; copy earlier client settings without overwriting existing Buildheim settings.
- Reuse existing blueprint and placement folders on upgrade. Fresh installs use the Buildheim data folder.
- Prevent loading Buildheim alongside the original PlanBuild plugin.

## 0.20.0

- Use Valheim wood panels, fonts and controls with Build, Blueprints and Materials tabs.
- Show the selected build mode and explain Preview only, Click to build and Autobuild.
- Position holograms using modifier keys and the mouse wheel, with on-screen shortcut hints.
- Find real placement surfaces around the selected blueprint piece independently of camera aim.
- Explain placement restrictions in the HUD.
- Show remaining material costs, inventory counts, observed chest contents and bulk gathering checkmarks.
- Save blueprint copies, alignment, selected layers and gathering notes per character and world. Restore with autobuild off.

## 0.19.0 (client refactor)

- Add adjustable height layers shared by hologram rendering and both hammer modes.
- Add opt-in autobuild with paced attempts and a Home-key toggle.

- Require Jötunn 2.30.0 for its Valheim 1.0.7 compatibility fixes.
- Replace server-backed plan objects and tools with local blueprint capture and mesh-only holograms.
- Add hammer assistance with automatic recipe selection, exact alignment and an inventory material check.
- Hide completed pieces in the local guide.
- Allow clients to connect without PlanBuild on the server.
- Remove runtime HookGenPatcher and custom asset requirements.
- Keep installed game files unchanged during builds.

# Version 0.18.4
* Fixed PlanTotem rebuilding plans for destroyed pieces (thx nickweedon)
* Fixed the paint tool to calculate correct areas again
* Fixed the paint tool in Ashlands where reset terrain created lava and the modifiers created lava stone (Ahslands uses the alpha channel of the paint to distinguish more states which are currently not supported by PlanBuild)
* Fixed vanilla snappoint capture

# Version 0.18.3
* Compatible with Valheim 0.221.3 (Call to Arms)
* Added support for orientation of item stand attachments
* Spanish translation (thx Acraciel)
* Reduced value of Skuld Crystal to Greydwarf Eye

# Version 0.18.2
* Aligned rotation to placement ghost offset (thx sea212)
* Updated dependencies, resolved warnings and removed unused imports (thx sea212)
* Fixed material highlighting not resetting (thx sea212)
* Fixed ComfyGizmo compatibility (note: Users have to configure other PlanBuild offset buttons to rotate blueprints using Gizmo) (thx sea212)
* Fixed Serving Tray Pieces as plans
* Fixed Serving Tray Pieces in blueprints

# Version 0.18.1
* Fixed highlighting materials after equipping blueprint rune (thx sea212)
* Fixed unhighlighting material after deselecting it / unequipping blueprint rune (thx sea212)
* Fixed incorrect selection highlighting after (un)equpping Skuld Crystal (thx sea212)
* Fixed unintentional overwriting of original material data (thx sea212)
* Added support for AzuCraftyBoxes (thx tsaaristo)
* Updated russian translation (thx ULIS5)

# Version 0.18.0
* Compatible with Valheim 0.219.14 (Bog Witch) (ths sea212)

# Version 0.17.0
* Compatible with Valheim v0.218.21
* Fixed OnPlayer Spawn for blueprint loading (thx Bhearus).

# Version 0.16.0
* Compatible with Valheim v0.218.15
* Fixed unsupported PlanPieces disappearing
* Fixed compatibility with ComfyGizmo

# Version 0.15.0
* Compatible with Valheim v0.217.46
* Fixed re-scan of piece tables (thx searica)
* Fixed Plan Shader 
* Excluded thumbnails while moving blueprints to and from the server to preserve bandwidth

# Version 0.14.8
* Public API to re-scan pieces and create/update plans of the pieces, called via PlanBuildPlugin.UpdatescanPieces() (thx searica)
* Implemented the new style of unlimited health like in Infinity Hammer (thx AlanDrake)

# Version 0.14.7
* Disabled Pieces are now loaded as disabled PlanPieces, allowing seasonal items to be blueprinted

# Version 0.14.6
* Fixed BlueprintGUI not being initialised properly
* Fixed tooltips

# Version 0.14.5
* Fixed PlanBuild internal Text components

# Version 0.14.4
* Fixed NREs in PlanPiece UI components (thx searica)

# Version 0.14.3
* Fixed Blueprint preview tooltip
* Compatible with Valheim v0.217.22

# Version 0.14.2
* Compatible with Valheim v0.217.14 (Hildir)

# Version 0.14.1
* Fix ComfyGizmo compat

# Version 0.14.0
* Compatible with Valheim v0.216.9
* Needs Jötunn v2.12.0

# Version 0.13.4
* Compiled against Valheim v0.214.300

# Version 0.13.3
* Compiled against Valheim v0.214.2
* Needs Jötunn v2.11.0

# Version 0.13.2
* Added korean translation (thx An9e)
* Fixed center and snap point key hint

# Version 0.13.1
* Fixed shape and paint on the terrain marker GUI
* Fixed rotation of square terrain markers

# Version 0.13.0
* Mistlands compatiblity

# Version 0.12.0
* Added terrain markers for terrain modifications in blueprints
* Added option to keep markers after capturing a selection
* Added thumbnail creation and rotation to the marketplace
* Added a "placeholder" piece to every blueprint category to make category switching much faster
* Fixed terrain mod deletion for reset terrain
* Fixed terrain bleeding on heightmap edges

# Version 0.11.1
* Fixed compat with ComfyGizmo 1.5.0

# Version 0.11.0
* Added server enforced config option to disable all blueprint rune operations for clients (admins are still allowed to use it)
* Changed blueprint piece description to include piece count
* Fixed saving of null values to the TextReceiver ZDO

# Version 0.10.8
* Fixed selection cutting to respect admin state

# Version 0.10.7
* Completely reworked the Marketplace GUI to manage blueprints in game
* Added door state to blueprints (only interpreted on "direct" build)
* Added ward state (active/inactive) to blueprints (only interpreted on "direct" build)
* Added container contents to blueprints (only interpreted on "direct" build)
* Added config value for the smoothing option of the terrain tools
* Added cut option for selections (copy and delete the selection) to the GUI and as a command
* Added possibility to save blueprints including the vanilla snap points to the GUI and as a command
* Added possibility to capture vanilla snap points when using quick select

# Version 0.10.6
* Fixed undo not removing pieces from blueprint selections
* Added reacting to Escape and Return to the blueprint save GUI
* Added undo/redo to marker placement

# Version 0.10.5
* Fixed old saved markers

# Version 0.10.4
* Added global plan deletion tool to the plan hammer
* Snap point and center markers are now concidered "selection tools" - if you have a current selection, newly placed markers will automatically be added to that selection and selection highlighting will be retained
* Added deletion of snap/center markers with the rune (like removing pieces with the hammer) - only works with a marker selected
* Fixed rune tools executing without a visible placement marker
* Increased max camera distance
* Added key to reset placement offset for blueprints (default Q)
* Added automatic reset to the placement offset after placing a blueprint
* Added selection delete to undo queue
* Added new save dialogue for blueprints
* Added config for player name prefix on blueprint files
* Added replacement of spaces in blueprint file names (spaces will be replaced with an underscore)

# Version 0.10.3
* Implemented bp.undo and bp.redo console commands for all blueprint and terrain actions (big thx to Jere)
* Changed offset handling for blueprints so the placement marker stays in place
* Added compat patches for ComfyGizmo

# Version 0.10.2
* Fixed Plan Hammer compat with BuildCamera
* Fixed errors with some blueprints using item/armor stands

# Version 0.10.1
* Added stripping of Semicolons on "additionalText" to prevent CSV errors
* Added unlimited health to other types of prefabs (Trees, Destructibles)
* Added back "quick select tool" for direct blueprinting

# Version 0.10.0
* Split plan and blueprint functionality into two separate items
* __If you want to use plans, you must craft the new item "Plan Hammer" from your player crafting screen__
* Reorganized configuration entries for more clarity
* __Please revise your configuration once after installing this version__
* Added saving of local scaling into blueprints. Note that the scale is not saved/synced by the vanilla game for most of the prefabs, so an additional mod for piece scaling should be installed.
* Added saving of item stand and armor stand items. Loadouts only get placed when using "Direct Build".
* Added the ability to change blueprint categories via the Marketplace GUI
* Removed the blueprint "Quick Select" tool, use the add/remove/edit selection tools instead
* Added temporary capturing of blueprints from the "Edit Selection" tool at runtime without saving a file for it (copy+paste)
* Added deletion of selected pieces from the "Edit Selection" tool
* Added ability to capture blueprints using the vanilla snap points (can be used in copy+paste)
* Added ability to "finish" planned pieces without having the needed resources when the "no placement cost" debug option is active
* Changed building requirements for the plan totem (1x Wood, 1x Grey Dwarf Eye) and skuld crystal (1 x Grey Dwarf Eye)
* Added rotation to the square shaped marker
* Added config to set piece health to "unlimited" for direct builds
* __Check out the README file on github for more in-depth instructions on the new usage: https://github.com/sirskunkalot/PlanBuild/blob/master/README.md__

# Version 0.9.5
* Fixed placement of non-Piece prefabs

# Version 0.9.4
* Fixed placement offset not resetting
* Fixed custom inputs for 0.207.20

# Version 0.9.3
* Fixed manual selection tools

# Version 0.9.2
* Added config for default blueprint build mode
* Expanded plan totem inventory slots to 28
* Fixed NRE in main menu when using auga
* Fixed blueprint tooltip while using a gamepad

# Version 0.9.0
* Fixed syncing of blueprints from the server
* Fixed replacing of blueprints on capture not writing files
* Fixed piece description size for blueprints
* Needs at least Jötunn v2.4.0, Server needs PlanBuild v0.9.0 as well

# Version 0.8.5
* Lowered the scanning runs for new plan prefabs
* Fixed a NRE when a game object can be found but not instantiated

# Version 0.8.4
* Fixed capturing and placing of meta pieces
* Fixed breaking terrain mesh when making large changes at zone borders

# Version 0.8.3
* Fixed redundant blueprint manager GameObject when placing directly

# Version 0.8.2
* Fixed selection not resetting after capture
* Fixed Gizmo Reloaded rotation patch

# Version 0.8.1
* Fixed tooltip display on inventory items

# Version 0.8.0
* Added prefab blacklist for server owners to prevent non-admin users from planning or blueprinting pieces from that list
* Prefabs can be added directly in the config file or via console commands while being connected to the server
* Added custom piece table categories to the .blueprint format
* Added new Thumbnail creation by rendering the blueprint and taking a screenshot of it
* You can recreate your current blueprint thumbnails via console command "bp.thumbnail" for single blueprints and "bp.regenthumbnails" for all current blueprints
* Added a new tooltip overlay for blueprints previewing the blueprint's thumbnail
* Added Piece-only mode to the deletion tool
* Fixed camera offset in blueprint mode

# Version 0.7.1
* Fix requirements count in Plan Totem

# Version 0.7.0
* Plan Totems will now replace broken pieces in range with plans
* Added enable/disable to individual Plan Totems (both building & replacing with plans are controlled by this)

# Version 0.6.14
* Fix stuck square tool outline

# Version 0.6.13
* Fixed admin overrides for tools: direct place, terrain and marketplace GUI hotkey

# Version 0.6.12
* Added new tools to modify your blueprint selection manually before saving it - add or remove single pieces or connected structures all at once

# Version 0.6.11
* Fix GizmoReloaded patch when shifting blueprints (unwanted rotation)

# Version 0.6.10
* Fix ValheimRAFT support

# Version 0.6.9
* Made modifier keys in blueprint mode configurable
* Compress blueprints before transfer and always resize PNG files to max 160 width
* Needs at least Jötunn v2.3.7

# Version 0.6.8
* Compatibility patch for Gizmo Reloaded (Gizmo is disabled in blueprint mode because of conflicting usage of modifier keys)

# Version 0.6.7
* Fixed compatibility with Build Camera

# Version 0.6.6
* Made the totem piece collection more failsafe
* Better plan pieces compatibility
* Remove all GOs with EffectArea from plan pieces
* Reverted the reset between switching tools
* Capped the circle size to 100

# Version 0.6.5
* Fixed terrain tool removal not saving

# Version 0.6.4
* Enable clients without PlanBuild to connect to servers with PlanBuild installed but prevent clients with PlanBuild to connect to servers without it (needs Jötunn v2.3.3)

# Version 0.6.3
* Reset selection radius & offset when switching tools

# Version 0.6.2
* Fixed ValheimRAFT compat

# Version 0.6.1
* Fixed BuildCamera compat

# Version 0.6.0
* Hearth & Home update

# Version 0.5.2
* Fixed projector mask for paint / deletion tools
* Almost every aspect of the mod is translatable now (thx Dominowood371)
* Added more german translation

# Version 0.5.1
* Remove the ability of the BlueprintRune to "middle-mouse-delete" non-planned pieces
* Don't make noise and attract mobs when placing blueprints
* "Plan unknown pieces" is now a server enforced configuration
* Handle duplicate piece names to avoid new piece notification spam

# Version 0.5.0
* Made the mod mandatory on server and client again - too many griefing oppertunities with the new terrain tools
* Blueprint market GUI is now translatable (check PlanBuild\assets\Translations)
* Show ghosts for blueprints with missing pieces
* Fixed some errors with missing pieces
* More russian translation (thx Dominowood371)

# Version 0.4.3
* Added new russian translation

# Version 0.4.2
* Fixed new particle effects config option ...
* Added null check in RPC call, should fix infinite build issue

# Version 0.4.1
* Fixed compatibility with ValheimRAFT
* Added config for particle effects of Plan Totem

# Version 0.4.0
* Added new tools for terrain modification, terrain painting and vegetation/object deletion to the Blueprint Rune (controlled by server side config)
* Use the TerrainComp system from Valheim for all tools
* Removed flatten while placing a blueprint (too inaccurate, use the terrain tools before placing the blueprint)
* Added a square marker for terrain tools

# Version 0.3.5
* Hopefully fixed some NullReferenceExceptions

# Version 0.3.4
* Changed the way requirements are checked (for allow unknown pieces config option). Should fix the "new piece" spam

# Version 0.3.3
* Compatibility with ValheimRAFT!
* Added server-enforced config option to allow flattening terrain while placing blueprints

# Version 0.3.2
* New blueprint marketplace pieces
* Support for pieces in tools other than the hammer (like BuildIt and Clutter)
* Use bounds to calculate flatten (should be more accurate)
* Fixed material swap issue when hovering over a piece and using the Skuld Crystal

# Version 0.3.1
* Fixed center point marker issue with pieces lower than the marker

# Version 0.3.0
* New blueprint marketplace! Press "End" to open the server GUI. The server must be configured to accept the blueprints!
* Additional movement options when placing the blueprints
* Pieces no longer flash when selecting, instead you should press Ctrl to see the current selection
* Circle while selecting will remain horizontal now

# Version 0.2.12
* Fix blueprint rotation (oops)

# Version 0.2.11
* Fix markers
* Fix interaction with Gizmo
* Fix invisble hover-target piece with Skuld Crystal
* Added config for directories (scan & save)

# Version 0.2.10
* Allow right Shift & Ctrl (helps with Build Camera)

# Version 0.2.9
* Allow Misc items that can be placed as plans to be part of blueprints (no Misc pieces were allowed before)
* Preload blueprints on startup, should remove lag when equiping Blueprint Rune

# Version 0.2.8
* Set a minimum of 8 for placementDistance

# Version 0.2.7
* Changed the way the maxPlaceDistance is set while using BluePrint Rune, should be more compatible with other mods that also modify this

# Version 0.2.6
* Added height offset when placing blueprints, change it by Ctrl + Scrolling
* Added Undo to remove entire blueprints (will not work on blueprints from previous versions, sorry! use the Radius delete to remove them instead)
* Added Delete to remove all plans in a radius
* Plans now highlight in the "unsupported" color
* Changed the way that the ghost prefab is created, should be much better for performance. Let me know if you see anything wonky while placing a blueprint!
* Placing plans & blueprints no longer consume Stamina

# Version 0.2.5
* Added snap point markers for blueprints!
* Blueprint parsing is done later & is more forgiving, pieces that are not found show a warning instead

# Version 0.2.4
* Added some automatic fixing of prefabs that are not fully registered from other mods

# Version 0.2.1
* Fixed placement distance for blueprints

# Version 0.2.0
* Changed the Plan Hammer to the Blueprint Rune from Veilheim (many many thanks to Algorithman & sirskunkalot!!!)
* Added support for .vbuild & .blueprint files!
* Updated to Jotunn 2.0.11

# Version 0.1.8
* Set CreatorID of finished pieces, fixes refund issue (only 1/3 refunded) of completed pieces

# Version 0.1.7
* Compatibility with Equipment & Quick Slots

# Version 0.1.6
* Avoid updating known recipes if not required, hopefully this removes the new piece message spam

# Version 0.1.5
* Added null check to prevent issues if ScanHammer is called too early (Fixes compatibility issue with RRR NPCs)

# Version 0.1.4
* Updated to Jotunn 2.0.9
* Updated to Valheim 0.153.2

# Version 0.1.3
* Fixed (hopefully for real this time) incorrect stack count of dropped resources

# Version 0.1.2
* Resources are now dropped in stacks of 1, as a workaround for known issue with ItemDrops

# Version 0.1.1
* Added support for Craft from Containers
* Added late scan for custom pieces in case a prefab is not found in ZNetScene

# Version 0.1.0
* Updated JotunnLib to Jotunn
* Planned pieces no longer provide comfort
* Patches for BuildShare & Build Camera have been moved to main mod dll (Thanks for the help ramonsantana!)

# Version 0.0.4
* Added the repair "recipe" to the Plan Hammer
* Fixed issue with transparent pieces while wearing Skuld Crystal
* Fixed names of pieces so they are unique (Fixes compatibility issue with Comfort Tweaks)

# Version 0.0.3
* Handle pieces without WearNTear component (fixes compatibility issue with EpicLoot)
* Disabling the "Show all pieces" option now removes the pieces again

# Version 0.0.2
* Enemies will no longer target plans
