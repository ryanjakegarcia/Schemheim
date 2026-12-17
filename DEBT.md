# Tech debt

From a read-only crawl on 2026-12-13, after PRs #10–#34. Ranked worst first. Status: **fixed** (PR number), or
**PROPOSED** (not done; needs a decision, a playtest, or a bigger change).

Counts: 34 found, 33 fixed, 1 proposed. Second pass (PRs #40–#43, 2026-12-14): 10 found, 9 fixed (#47, #50, #51), 1 proposed. Third pass (2026-12-16, three parallel read-only reviews after #63): 19 found, 18 fixed (#64 UI, #65 files, #66 build, #67, #72), 1 proposed (below).

## Open (PROPOSED)

1. **Support estimate can go stale.** `src/Schemheim/Client/ClientPlanner.cs`, UpdateGround: the rerun signature counts
   `Piece.s_allPieces` but not their support, so damage to a built piece or a remove-and-place elsewhere keeps the old
   estimate. Fix: add a coarse time bucket such as `(int)(Time.time / 30)` to the signature. It is held back
   because each rerun costs about 50 to 100 ms on a 10,000-piece build; decide after the playtest measures it.
2. **Blueprints tab work grows with the whole library.** `PlannerWindow.cs` UpdateRows/RefreshLibrary: every row is
   built (about 5 GameObjects each) and walked each frame, and with a search typed the list is rebuilt every 0.5 s
   while tags are still being read. Fix: pool rows and build only those in the viewport; rebuild at most once per
   indexing batch. A bigger UI change; measure in the playtest with a large library first.
   **Measured (2026-12-14, machine: headless .NET 10 on this box, Ryzen 7 9850X3D, Debug test build;
   `tests/Schemheim.Tests/BlueprintIndexBenchmarkTests.cs`).** Synthetic libraries in 20 folders, most files 20–300
   pieces, 1 in 20 at 2,000, 1 in 500 at 10,000, a tag sidecar with 10% favourites. 1,000 files (14 MB, 273k
   pieces) / 5,000 files (71 MB, 1.36M pieces): full index 0.8–1.0 s / 2.8–3.1 s with the synchronous worker,
   0.6–0.7 s / 2.5–2.8 s with the background worker; main-thread Work() p95 0.10 / 0.07 ms, max 0.7–4.7 ms (one
   or two calls in a run over the 3 ms budget, likely GC); re-sync of an unchanged library 1 / 3 ms (sidecar
   reload) plus a 1 / 4 ms re-stat pass over 1–2 frames; memory about 3.7 KB per entry (3.7 / 17.8 MB in total,
   2.3 KB of it the thumbnail); the largest file (10,000 pieces, 537 KB) parses in 17–24 ms on the worker. Filter,
   favourite sort and signature, as RefreshLibrary runs them every 0.5 s: 0.4–1.9 ms at 1,000, 0.8 ms (no query),
   2.7–3.6 ms (`tag:`) and 5–9 ms (plain words, up to 11 ms max) at 5,000, nearly all in culture-aware
   `CompareInfo.IndexOf`; hoisting the word split and reading tags lazily made no difference, so it was left as
   is. Nothing quadratic. The index and filter are fine at 5,000. **Estimated, not measured** (Unity cannot run
   headless here): each row is about 10 GameObjects (picture frame and image, three buttons with a text child each,
   two labels) with about 30 components and 5 Text meshes, so a rebuild creates about 10,000 GameObjects at 1,000
   blueprints and 50,000 at 5,000, roughly 0.3–0.5 s and 1.5–2.5 s at 30–50 µs each. UpdateRows makes about two
   native calls per row each frame (`Picture.texture`, `Picture.enabled`), so 2,000 / 10,000 calls a frame, about
   0.2 / 1 ms, plus canvas work over every row while scrolling. The signature also included each parked
   placement's distance in whole metres, so walking with the tab open rebuilt all rows every 0.5 s; fixed in #55,
   which updates the parked labels in place. **Recommendation (PROPOSED): pool rows now** (about 16 rows covering
   the viewport), since by the estimate a rebuild already hitches visibly past about 300 blueprints (3,000
   GameObjects, about 100 ms); keep the index as it is.
   **Pooling built behind `Pool blueprint rows` (Client section), default off, pending a playtest A/B.** With it on,
   20 rows (16 plus 2 overscan above and below) are built once and rebound as the list scrolls; only the slots whose
   item changed are rebound (`RowPool.cs`, tested in `RowPoolTests`), the parked block stays built as before above
   them, and the content height matches the old list. The search still rebuilds the list every 0.5 s while tags are
   read, but a rebuild is now about 20 rows. PROPOSED: turn it on by default if the A/B shows no regressions.
5. **Fixed (#51).** ~~Copies and placement saves drop terrain rows.~~ The terrain sections are kept as read (up
   to 10,000 lines and 1 MB) and written back after `#Pieces`, so copies, material swaps and saved placements keep
   them and a restored placement warns again. PROPOSED: a mirror drops them, since terrain is not mirrored.
6. **PROPOSED (third pass): Restrict placement is looser than verification.** `PlacementRestriction` allows 0.1 m
   and 5° so hand-placed pieces on vanilla's grid still count, but `PieceVerification` marks anything past 0.05 m or
   1° as wrong. A hand-placed piece 3° off is allowed and then shows orange. Stacking on such a spot is now refused
   (#66, `Occupied`). Options: verification accepts the restriction's tolerance, or the restriction snaps the ghost
   to the planned pose. Decide after a Guide-mode playtest.
7. **Fixed (#67).** ~~Automatic mode does not say why it is idle.~~ `AutoBuilder.Find` drops candidates for
   free build, a locked recipe, a missing station or requirements before any specific status is written, so only
   "Waiting for a nearby buildable piece..." shows (Assisted explains each). Fix: keep the first rejection reason
   from a scan and show it when nothing qualifies.
8. **Fixed (#72).** ~~Skipped rows are reported, not kept.~~ Each unknown section is now kept from its header
   line, all or none within 10,000 lines and 1 MB, and written after the terrain, so copies, material swaps and saved
   placements round-trip it; rows with no unknown header of their own (after metadata that ended a terrain block)
   still cannot be kept and the save says so. PROPOSED: a mirror drops them, like terrain. Was: Rows under unknown `#` headers are counted and
   named on load and on save (#65), but copies still drop them. Keeping them raw like the terrain section would
   round-trip future Infinity Hammer sections.

Closed by tests (PR #39): the `PlacementStore` 8 MB read and write limits (a refused write keeps the previous
save and leaves no `.tmp`), `TryWriteCopy` at 99 copies, and `MaterialExport` at 999 copies. `SupportEstimate.Solve`
running out of budget stays untested: support only grows, so the queue settles long before 200 evaluations per
piece, and reaching the limit would need a test-only hook.

Fixed in the second pass (#47):
- A bare or unknown `#word` header inside `#Pieces` silently dropped the rows after it. They are still skipped
  (Infinity Hammer starts sections with such headers) but are now counted in `SkippedRows` and named in the load
  message. PROPOSED: skip and report rather than read them as pieces.
- A `#2 walls` line inside a plain `#Description` block ended the description; only known headers end it now.
- `.schemheim-tags.json` edited by hand after loading was overwritten by the next in-game save. The store now
  remembers the file's time and size and refuses to save over a changed or newly created file.
- The tag editor's 80-character limit cut long tag lists; it now fits 12 tags of 24 characters.
- Save as blueprint says when the terrain section is not copied.
- `MissingPieces.Check` had no caller; the details PR (#45) uses it for the "N unavailable" badge.

Fixed in #50 (second-pass items, untested in game):
- One large file could hitch the browser: it was parsed on the main thread in one go. `BlueprintIndex` now parses
  one file at a time on a background worker (`SerialWorker`); the main thread only checks file stamps and applies
  results within its 3 ms budget, and counts unavailable pieces there because `ZNetScene` is a Unity object. A
  result is dropped when its entry was removed or its file changed and was sent again; a parse that throws reads
  as an unreadable file. A re-sync of an unchanged file keeps the parse already under way rather than starting
  over, so a refresh every half second cannot starve a large file. **Fixed (#71).** The code was already in
  #50 (`Check` keeps an in-flight parse whose stamp matches); this PR tests repeated re-syncs and a change after them.
- `BlueprintBrowser` had no tests. Its indexing moved to `BlueprintIndex` (no Texture2D, an injected piece lookup
  and worker), tested in `BlueprintIndexTests` with a temporary folder; `BlueprintBrowser` keeps the texture cache.

Not counted, and left alone on purpose:
- The 52 files still in the `PlanBuild.Client` namespace (fork history; renaming every file is churn with no
  behaviour change).
- `MaterialChecklist.ForDisplay` sorts by the current culture. That is right for localized material names.

## Fixed

| # | Where | Problem | Fixed in |
| --- | --- | --- | --- |
| 1 | `PlannerWindow.cs` RefreshBuild | Five passes over every piece each frame while the planner is open | #35 |
| 2 | `BlueprintLibrary.cs` TryWriteCopy/TryWriteCapture | A failed write left a truncated blueprint; for copies it also tried the next number, so up to 99 broken files | #35 |
| 3 | `PlacementSave.cs` TryWrite | `.tmp` left behind when a save failed | #35 |
| 4 | `ClientPlanner.cs` MoveToFeet/FitToGround | Not saved at once, unlike the other move commands | #35 |
| 5 | `PlannerWindow.cs` RefreshLibrary | Parked rows' "N m away" never updated while the tab was open | #35 |
| 6 | `HammerAssistance.cs`, `AutoBuilder.cs` | `ZoneSystem.instance` used without a check during world teardown (5 places) | #35 |
| 7 | `HammerAssistance.cs` constructor | A failing `UnpatchSelf` inside the catch could crash it | #35 |
| 8 | `ClientPlanner.cs` ToggleLock | Lock message left out Fit to ground and Undo move | #35 |
| 9 | `PositioningKeys.cs` OrDefault | Dead in production; `ClientConfig` repeated it inline | #35 |
| 10 | `TimeAgo.cs` | "1 day ago" branch could never run | #35 |
| 11 | `SupportEstimate.cs` header | Said nearby buildings were unknown (out of date since #21) | #35 |
| 12 | `CHANGELOG.md` | Filter box name out of date | #35 |
| 13 | `README.md` | CSV export columns left out checkmarks | #35 |
| 14 | `docs/DEVELOPMENT.md` | "identical workflow in each mod" copy-paste; an undo check under the wrong heading | #35 |
| 15 | `IN-GAME-CHECKLIST.md` (outside the repo) | Section titles named old branches, PROPOSED and stacked PRs; an already-done rename | done directly |
| 16 | `PlannerWindow.cs` | Blueprints list rebuilt while another tab was showing | #36 |
| 17 | `BlueprintProjection.cs` (twice), `ProjectionProgress.cs` | Same 8-corner box code three times; now `BoxMath.Transform`, tested | #36 |
| 18 | `GroundCheck.cs` | Fourfold NaN and infinity checks written out twice | #36 |
| 19 | `BlueprintLayers.cs`, `PlannerWindow.cs` | Layer height limits 0.5, 4 and 2 written in two places | #36 |
| 20 | `ClientPlanner.cs` | Unnamed 0.5 s and 5 s check intervals | #36 |
| 21 | `AutoBuildQueueTests` | A preferred piece that is not eligible, and the 0.5 s rescan wait, untested | #36 |
| 22 | `SupportEstimateTests` | A built piece that carries nothing, an unclamped reported support, and custom margin and cell untested | #36 |
| 23 | `PoseHistoryTests` | Undo on an empty history and yaw rounding noise untested | #36 |
| 24 | `MaterialChecklistTests`, `BlueprintLibraryTests` | Unchecking a mark and a display name for a bad path untested | #36 |
| 25 | `ClientPlanner.cs` | 667 lines; split into `ClientPlanner.Moves.cs`, `.Parked.cs` and `.Session.cs` with the code unchanged | #37 |
| 26 | `PieceEntry.cs` | Catch-everything handler around `additionalInfo`; now catches only what the JSON reader throws for old text, numbers and objects, and is tested | #38 |
| 27 | `BlueprintParsing.cs` | Commented-out tests for an old loader; replaced with live tests | #38 |
| 28 | `PlacementSession.cs` | Parked limit enforced where tests could not reach it; now `PlacementStore.CanPark`, tested | #38 |
| 29 | six files | Finite-number check repeated; now `Numbers.Finite` | #38 |
| 30 | `HammerAssistance.cs`, `ClientPlanner.cs`, `CaptureSelection.cs` | `-9999f` repeated seven times; now `HammerAssistance.NoPress` | #38 |
| 31 | `BlueprintProjection.cs`, `ClientConfig.cs`, `ProjectionProgress.cs`, `ClientPlanner*.cs` | Hologram opacity default and three tolerances unnamed | #38 |
| 32 | `PlannerWindow.cs`, `MaterialsPanel.cs`, `CapturePanel.cs` | Page width 644 repeated 18 times; now `PlannerWidgets.ContentWidth` | #38 |
