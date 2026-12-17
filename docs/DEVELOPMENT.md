# Development

## Build

Install .NET SDK 8 (a newer SDK also works: `global.json` and the test project roll forward) and Bun 1.4.1 or newer. Run `bun install --frozen-lockfile`
from the repository root to install the release tooling. Use your Valheim
installation and BepInEx 5 profile:

```sh
dotnet build src/Schemheim/Schemheim.csproj -c Release \
  -p:GameDir="/path/to/Valheim" \
  -p:BepInExDir="/path/to/profile/BepInEx"
```

Output: `src/Schemheim/bin/Release/net48/Schemheim.dll`.

`GameDir` defaults to a standard Steam installation on Linux or Windows.
`BepInExDir` defaults to `GameDir/BepInEx`; set it explicitly for r2modman.
Override `ManagedDir` for a dedicated server or another game data directory.
`Environment.props` is ignored by Git and may store local MSBuild properties:

```xml
<Project>
  <PropertyGroup>
    <GameDir>/path/to/Valheim</GameDir>
    <BepInExDir>/path/to/profile/BepInEx</BepInExDir>
  </PropertyGroup>
</Project>
```

## Check

After building, run the mod's checks with the same references:

```sh
MANAGED_DIR="/path/to/Valheim/valheim_Data/Managed" \
BEPINEX_DIR="/path/to/profile/BepInEx" bash scripts/check.sh
bun run typecheck
bun test tests/
```

The TypeScript package checks and JavaScript version checks use Bun's test runner.

## Package

Add `-t:Package` to the Release build command. The TypeScript script creates and validates
`artifacts/<PackageName>-<Version>.zip`. Import this ZIP with r2modman's
**Import local mod**. Build and package commands do not install or publish anything.

`package/manifest.json` defines the Thunderstore identity and dependencies.
Only the plugin DLL, package assets, README, changelog, and available license
notices enter the ZIP. Game, BepInEx, and NuGet dependency DLLs are excluded.
README image links use raw GitHub URLs pinned to the package version tag.
The repository and that tag must be public for Thunderstore to display images;
bundling images in the ZIP alone does not host them on the mod page.

## Formatting

CI runs `dotnet format --verify-no-changes` on both projects using the rules in
`.editorconfig` (UTF-8 without BOM, LF, final newline, four-space indent). Fix
a failure with:

```sh
dotnet format src/Schemheim/Schemheim.csproj
dotnet format tests/Schemheim.Tests/Schemheim.Tests.csproj
```

Both commands need the game references, so pass `ManagedDir` and `BepInExDir`
as environment variables if they are not at the default paths.

## Branches

`main` is protected: every change arrives through a pull request from a
feature branch, and the **Build and publish** check must pass before merging.
Direct pushes, force pushes and branch deletion are refused, including for
administrators. Name branches by intent, for example `feature/verifier-overlay`
or `ci/format-check`, and merge when the check is green.

## GitHub Actions

The **Build and publish** workflow builds on pushes to
`main`, pull requests, manual runs, and `vMAJOR.MINOR.PATCH` tags. It downloads
current public Valheim dedicated-server assemblies using anonymous SteamCMD
(app 896660), and the BepInEx version from `package/manifest.json`.
No Steam credentials or local game files are needed.

The workflow runs `scripts/check.sh`, package tests, and version tests, then
uploads the validated ZIP as `thunderstore-package`. Tag pushes additionally
create a GitHub release and publish that same ZIP with [Thunderstore CLI](https://github.com/thunderstore-io/thunderstore-cli).
The publishing token is passed only to the publish step. Branch pushes, pull requests,
and manual runs without a release tag only build and check.

Repository Actions settings:

- Variable `THUNDERSTORE_NAMESPACE`: your Thunderstore team name (letters, digits, underscores).
- Secret `TCLI_AUTH_TOKEN`: a service-account access token for that Thunderstore team.

## Release

Keep the existing version until a release is ready. Update `CHANGELOG.md` and
commit your changes first. From a clean checkout, use Node.js 22.18+ or 24.11+:

```sh
npx bumpp@12.3.0 --release patch
# Inspect the generated commit and substitute its tag below.
git push --atomic origin HEAD:main vMAJOR.MINOR.PATCH
```

Use `--release 1.0.0` to tag an unreleased `1.0.0` without incrementing it, or
supply another explicit version. The shared bump config updates the manifest,
project version, plugin constant, and assembly versions together. Existing tags
are never overwritten. Check `git remote -v` before pushing from an old checkout
that also has an upstream remote.

Tags must match the source versions exactly. Prerelease tags are not published.
Creating a release manually on GitHub does not trigger publishing. To retry an
existing version with the current workflow, run **Build and publish** from `main`
and set `release_tag` to its existing tag (for example, `v1.0.0`). This checks out
and validates that tag before publishing; the tag is never moved.
If Thunderstore publishing fails, the ZIP remains on the GitHub release.
Correct credentials or settings and rerun the failed job. If the version is
already published on Thunderstore, release a new version.

## In-game checks

Verify planner layout, modifier shortcuts, obstructed placement, inventory and chest transfers, reconnecting, and a vanilla server with an unmodded observer. Automated tests cover blueprint parsing, materials, layers, scheduling, saves, and the game methods used by input and hammer hooks. They do not run Unity.

For blueprint snapping (issue #6):

- Load a capture or `.vbuild` file without custom markers, move it near an existing floor or wall, and rotate it. Aim near the intended connection, open Build, and choose **Snap to target**. The nearest native points must coincide in all three axes while rotation and internal piece spacing remain unchanged.
- Repeat with a `.blueprint` containing `#SnapPoints`. Custom markers must take precedence. Snap twice to the same target, reconnect, and verify the position and markers remain intact.
- Aim at terrain or a piece with no snap points. The action must explain the failure and leave the hologram unchanged. Check a blueprint whose pieces have no snap points too.
- Check the Build tab at different UI scales. Snap controls, positioning hints, placement buttons, and status must not overlap. Verify manual movement and normal hammer building still work after snapping.

For hologram drop height (issue #3):

- Capture a building with corner A clicked above its floor, load it, and check that the lowest piece is at your feet rather than underground. **Move to my feet** must do the same.
- Reconnect: a restored placement must stay where it was saved.

For the ground check:

- Load a flat-bottomed blueprint on flat ground: the Build title must say `ground OK`. Move it over a slope or with Alt + wheel: the float/buried counts and depths must follow within about half a second. Dig or raise terrain under it with the hoe: the counts must update within about five seconds.
- Check that a big blueprint (thousands of pieces) does not stutter while positioning.
- Note whether the 0.3 m tolerance and the 0.5 m bottom band suit floors, walls and stone foundations. Pieces whose origin is not at their base may need per-piece offsets.

For Fit to ground:

- Drop a flat-bottomed blueprint on a slope and click **Fit to ground**: the title must stop reporting floating pieces, and the status must say how far it moved. Click it again: it must say the bottom layer already rests on the ground. **Undo move** must undo it. With the position locked it must refuse.
- The four buttons on the placement row (Disable placement, Move to my feet, Fit to ground, Clear hologram) must be readable; their labels shrink to fit.

For Undo move:

- Load a blueprint: **Undo move** must be greyed out. Scroll it forward a few steps without pausing, wait a second, then rotate it. Undo must first undo the rotation, then the whole scroll at once, then grey out.
- **Move to my feet**, **Fit to ground** and **Snap to target** must each undo in one click, even when clicked less than a second apart. Lock the position: Undo move must grey out and refuse. Mirror or load another blueprint: the history must start empty.
- The shorter position readout (`Height … m | rotation …°`), Undo move and the lock button must fit on one row.

For the support estimate:

- `dotnet test tests/Schemheim.Tests --filter "TestCategory!=Benchmark"` skips the two library-indexing benchmarks (about three quarters of the run); CI runs everything.
- `SupportBenchmarkTests` solves synthetic 10,000-piece floors and towers and prints the timings with `dotnet test --logger "console;verbosity=detailed"`. On a desktop, finding neighbours takes about 20 to 60 ms and solving 5 to 40 ms. In game, compare the stutter on a big blueprint with those numbers.
- Load a wooden tower 10 levels high on flat ground. The Build title must report about 3 unsupported (levels 8 and up), and hovering an upper piece must say `would lack support`. Build it and compare: the real tower must start breaking at about the same level.
- A long wooden beam sticking out from a post: about four 2 m beams must hold. Stone must barely cantilever at all.
- Set `Support estimate` to false with the game running: the unsupported count, violet tint and `would lack support` text must disappear within about five seconds, and autobuild must go back to plain order. Set it back to true: they must return.
- While holding positioning keys the estimate must pause, then update after release with no stutter on a large blueprint.
- Autobuild a blueprint with a roof on posts: it must build posts and beams before the roof pieces they carry, and must not stall on the last pieces. Hovering a roof piece before its beams says `build what holds it first`.
- With the verify overlay on, the unsupported upper levels must be violet and the rest cyan. Turning the overlay off must turn them cyan. Check that violet reads clearly against cyan and the aimed yellow.
- Place an extension blueprint against an existing building that is not part of it: pieces resting on that building must not show as unsupported. A blueprint floating 2 m away from it must still show as unsupported. Rocks still count as nothing; note how often that matters.

For unavailable pieces:

- Load a blueprint that uses pieces from a mod you do not have, or edit a piece name in a copy to something that does not exist. The status must name the missing pieces, most frequent first, cut after four, and fit in the status area. `LogOutput.log` must list every name with its count. Reconnect: the restore message must name them too.
- A blueprint made only of missing pieces must refuse to load and name them.

For positioning keys:

- With default config, Ctrl/Alt/X/Shift behave as before, from either side of the keyboard. Holding Ctrl doesn't crouch and Ctrl + X doesn't sit while positioning.
- Set `Move modifier` to `Mouse3` and `Sideways key` to `Z`. The hologram and capture corners must move with the new keys, and the Build tab and HUD hints must show them. Change keys with the game running (config manager): the hints must update.
- Set `Height modifier` to `LeftControl` (same as move): the log must warn once and the defaults must apply.

For mirroring:

- Load an asymmetric capture (an L-shaped house with a door on one side), turn it to a non-grid angle, and pick Range layers. Click **Mirror left/right**: the hologram must flip left to right over the same footprint, keeping height, rotation and layer choice. Click it again: it must match the original exactly, with built pieces still green.
- Build a few mirrored pieces, then reconnect: the restored hologram must still be mirrored and those pieces must count as built.
- Check stairs, a door, a 26° roof and a roof corner in a mirrored copy, and note which pieces need a manual turn so the README list can be precise.
- With autobuild running, mirroring must switch back to Assisted.

For parked placements:

- Load blueprint A, move it, pick Range layers and check two materials. Load blueprint B: the status must say A was parked, and the Blueprints tab must list A with its distance. Resume A: position, layers and checks must come back, and B must now be parked.
- Reconnect: the active placement restores as before and the parked list is still there.
- Delete: the first click shows Confirm, the second removes it. Clicking another row cancels the armed delete.
- Park 20, then load another: the load must be refused with a message, and the active placement must be unchanged.
- **Clear hologram** must not create a parked entry.

For the position lock:

- Click **Unlocked** in Build: it must read **Locked**. Ctrl/Alt + wheel must then zoom the camera and rotate the hammer piece as in vanilla, not move the hologram. Move to my feet, Snap to target and Mirror must refuse with a message.
- Reconnect, then park and resume: the lock must persist. Unlock: positioning must work again.

For saving a copy:

- Load a blueprint, mirror it, and click **Save as blueprint**: `<name> mirrored.blueprint` must appear in the list, and loading it must show the mirrored layout with snap points. Click again: it must save `<name> mirrored 2` and leave the first file untouched. Without mirroring, the name ends in `copy`.
- The Snap/Save/Mirror row must fit, and Snap to target with nothing aimed must tell you to aim before opening the planner.

For parked placement ages:

- Park a placement, wait a few minutes with the Blueprints tab open: its row must read `(N m away, M min ago)`, and the minutes and metres must update as time passes and you walk. A long name must shrink to fit the row instead of being cut.

For the Materials tab order:

- With some materials in the bag and some missing, the missing ones must be listed first, each group alphabetical in the game language. The summary must read `N of M materials still to gather | K chests observed` on one line. Pick up the last missing material: that row must move down and the summary must say everything is in your bag or chests.

For the blueprint filter:

- With several blueprints and a parked placement, type part of a name in **Filter by name or folder**. The list must narrow as you type, ignore case, and need every word. Typing must not move the character or trigger hotkeys. A filter with no matches must say so and give the total count. Clearing it must show everything.
- Put two blueprints with the same file name in two subfolders. The list must show `folder/name` for each, the filter must match a folder name, and each row must load its own file.

For layer modes:

- In the Build tab, cycle **Mode** through Single, Above, Below and Range. The hologram, hover HUD, click-to-build and autobuild must all use the shown layers only. The layer label must read, for example, `Layers 3-5 (above)`.
- In Range, **Top +** and **Top -** change only the top; **Previous** and **Next** move the whole range and stop at the edges. Both buttons are disabled outside Range.
- Reconnect and check the mode and range return. Restore a placement saved by an older build: it must come back as Single on its saved layer.
- Change `Hologram opacity` while the hologram is visible. Only the cyan pieces change; red, orange and magenta keep their opacity.

For material export:

- In the Materials tab, choose **Export CSV** for the whole blueprint and for **Shown layers**. The status must name the file in the `exports` folder, and a second export must not replace the first.
- Open the file in a spreadsheet. Localized names, including non-ASCII ones, and the Need, Bag, Chests and Gather columns must match the tab.

The client plugin does not require an asset-bundle build. Editable banner and
icon sources live in `assets/artwork/`.
