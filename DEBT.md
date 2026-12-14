# Tech debt

From a read-only crawl on 2026-12-13, after PRs #10–#34. Ranked worst first. Status: **fixed** (PR number), or
**PROPOSED** (not done; needs a decision, a playtest, or a bigger change).

Counts: 33 found, 24 fixed, 9 proposed.

## Open (PROPOSED)

1. **Support estimate can go stale.** `src/Schemheim/Client/ClientPlanner.cs:144`: the rerun signature counts
   `Piece.s_allPieces` but not their support, so damage to a built piece or a remove-and-place elsewhere keeps the old
   estimate. Fix: add a coarse time bucket such as `(int)(Time.time / 30)` to the signature. It is held back
   because each rerun costs about 50 to 100 ms on a 10,000-piece build; decide after the playtest measures it.
2. **`ClientPlanner.cs` is 667 lines**, the only client file over 500. Fix: move the hologram move commands
   (lock, undo, feet, fit, snap, about lines 480 to 600), parked placements (about 290 to 355) and session
   save/restore (about 600 to 665) into their own classes.
3. **Bare `catch`** at `src/Schemheim/Blueprints/PieceEntry.cs:54` swallows every exception while reading
   `additionalInfo`. Fix: catch only the exceptions old blueprint formats actually throw. Held back until real
   Buildheim and PlanBuild files can be checked against it.
4. **The parked limit is enforced where tests cannot reach it.** `PlacementSession.cs:40` applies
   `PlacementStore.MaxParked`. Fix: move the check into `PlacementStore` so the limit is unit-tested.
5. **Finite-number checks are repeated** in `BlueprintDrop.cs:17`, `BlueprintLayers.cs:127`, `CaptureBounds.cs:32`,
   `BlueprintDocument.cs:96`, `SnapPointEntry.cs:32` and `PlacementSave.cs:39`. Fix: one shared
   `Finite(float)` helper.
6. **The `-9999f` "no recent click" value is repeated** in `HammerAssistance.cs` (4 times), `ClientPlanner.cs`
   (2 times) and `CaptureSelection.cs`. Fix: a `ClearPlaceInput(Player)` helper.
7. **Unnamed small numbers.** The hologram alpha `0.3f` at `BlueprintProjection.cs:182,217` repeats the
   `Hologram opacity` default from `ClientConfig.cs:53`. Unnamed tolerances: `0.05f` in `ClientPlanner.cs`
   (fit "already rests") and `ProjectionProgress.cs:84` (grounded), and `0.15f` in hover. Fix: named constants.
8. **Layout numbers are literals.** About 40 widget calls in `PlannerWindow.cs` and `MaterialsPanel.cs` repeat
   644 (content width) and the 42 and 46 px row steps. Fix: `ContentWidth` and `RowStep` constants. This is
   churn, so it is best done with a UI change.
9. **Coverage still missing:** the `PlacementStore` 8 MB read and write limits, `TryWriteCopy` reaching 99 copies,
   and `SupportEstimate.Solve` running out of budget. The last cannot happen in practice: support only grows, so
   the queue settles well before 200 evaluations per piece.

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
| 16 | `PlannerWindow.cs` | Blueprints list rebuilt while another tab was showing | this PR |
| 17 | `BlueprintProjection.cs` (twice), `ProjectionProgress.cs` | Same 8-corner box code three times; now `BoxMath.Transform`, tested | this PR |
| 18 | `GroundCheck.cs` | Fourfold NaN and infinity checks written out twice | this PR |
| 19 | `BlueprintLayers.cs`, `PlannerWindow.cs` | Layer height limits 0.5, 4 and 2 written in two places | this PR |
| 20 | `ClientPlanner.cs` | Unnamed 0.5 s and 5 s check intervals | this PR |
| 21 | `AutoBuildQueueTests` | A preferred piece that is not eligible, and the 0.5 s rescan wait, untested | this PR |
| 22 | `SupportEstimateTests` | A built piece that carries nothing, an unclamped reported support, and custom margin and cell untested | this PR |
| 23 | `PoseHistoryTests` | Undo on an empty history and yaw rounding noise untested | this PR |
| 24 | `MaterialChecklistTests`, `BlueprintLibraryTests` | Unchecking a mark and a display name for a bad path untested | this PR |
