For Duet: Read 5 round 4

Static read of EA's script assemblies (Steam 1.67, decompiled locally) and EA's interaction tuning (ITUN entries in a copy of base `GameplayData.package`, read with the round 3 script; nothing extracted into the repo). No game run. Paths are relative to the decompiled tree. Marked [verified] (read in code or tuning) or [inferred]. Rounds 1 to 3 are not repeated.

## 1. Fade states for the last six rows

Same columns as the eight rows in round 3.

| Row | Fade when | Source |
| --- | --- | --- |
| Gen see-saw | `sim.Posture is Seesaw.SeesawPosture` (public nested, `Environment/Seesaw.cs:20`). Every seat path sets it: `Sit` (`:236-237`), `Join` (`:703-704`), the playground variant (`:880-881`). The teeter interactions run inside that posture as continuations (`:245,710,889`) | [verified] |
| Gen spring rider | Current interaction is the private `PlaygroundRide+Ride` (compare the type name) with `Target is PlaygroundRide` (`Environment/PlaygroundRide.cs:18-60`). It is a timed loop on the object, no posture. At the end EA may chain the child to another playground object (`TryMovingToAnotherObject`, `:56-59`), so the fade can turn false and then true again on a different object | [verified] |
| Gen tree house | `sim.Posture.Container is Treehouse`. That is exactly EA's own `IsInTreehouse` test (`GetTreehouse` returns `Posture.Container as Treehouse`, `Environment/Treehouse.cs:2321-2324,2364-2367`); the climb sets `TreehousePosture` (`:867-868`). `PlayIn` and the other tree house interactions are private, so the posture test is the simplest public check | [verified] |
| UL sketching | Current interaction `is SketchBook.PracticeSketching` (public, `HobbiesSkills/SketchBook.cs:56`); `SketchStillLife` derives from it (`:281`). Alternative: the book's `InUse` (the test refuses on it, `:68`) | [verified] |
| LN bar stool | `sim.Posture is SittingPosture && sim.Posture.Container is ChairBarStool`. The bar stool has no posture of its own: it registers the shared `Sit` and `SitAndWait` (`Seating/ChairBarStool.cs:222-223`, no `ISittingPostureCreator`), and `Sit.Run` builds a plain `SittingPosture` on the part's container (`InteractionsShared/Sit.cs:161,186`) | [verified] |
| Showtime busker watcher | Current interaction `is PerformanceCareer.WatchPerformForTips` (public nested, `ActiveCareers/PerformanceCareer.cs:941`) **and** the performer's current interaction is still `PerformerPerformForTips` (public, `:546`). Reason for the second half: the watch loop has no performer-state check (`WatchLoop`, `:1207-1233`), and the performer's `CleanupBroadcasts` only disposes the broadcaster and removes the menu entries (`:888-898`); nothing there cancels running watchers | watcher test [verified]; that a watcher can outlive the show [inferred, live check] |

## 2. Tuning (ITUN, 1.67, in our words)

- Bar stool sit: no stool-specific entry. The generic `Sit` entry on `GameObject` applies: autonomous and user-directed both allowed, child to elder, allowed on community lots and for un-greeted Sims when the seat is outside, no motive, mood or skill gate. It advertises sitting plus several venue "be at" commodities (bar, cafeteria, gallery and others) [verified tuning]. The `Sit` code test is lenient when autonomous (only "is it sittable", `Sit.cs:28-37`); pushed as user-directed it also refuses the seat the Sim is already on, a duplicate, or a stool with no parts (`:38-55`) [verified].
- Snowman snow depth: the check is in tuning, not in the snowman code. `MakeSnowman`, `MakeSnowmanWith` and `AutonomousMakeSnowman` all carry a Seasons availability of snow level 3, which is `SnowLevel.Deep` (`Seasons/SnowLevel.cs:3-9`) [verified tuning]. `Autonomy.CheckAvailabilityTooltip` reads it (`Autonomy/Autonomy.cs:2850-2885`): a positive value means "at least this much snow"; the level is taken at the hit point (the target if there is no point), and counts as none when Seasons is off or the spot is sheltered from precipitation [verified]. `InteractionDefinition.Test` runs this availability check whenever tuning exists, autonomous or not (`Interactions/InteractionDefinition.cs:335-345`) [verified], so a pushed `AutonomousMakeSnowman` and its continuation `MakeSnowman` (hit set to the actor's position, `Objects.Environment/Snowman.cs:1088-1090`) both need deep, unsheltered snow where the Sim stands. Whether the queue re-runs the full test when the pushed instance starts [inferred, not read].
- For the mod: gate the snowman row on `SeasonsManager.Enabled && SeasonsManager.CurrentSnowLevel == SnowLevel.Deep` before pushing, to avoid pushes that fail silently [inferred design].

## 3. Housekeeping

- The local Showtime package copy is not referenced by any tracked file or tool (git grep and tools/agents/skills grep: no hits; the folder is under the ignored `game-copy/`). The tool policy here refused the delete, so it is still on disk and left for a manual delete.

## Live checks still worth doing

- Busker: stop a performance while an NPC watches, and see whether the watcher keeps watching.
- Snowman: push `AutonomousMakeSnowman` at low and at deep snow; expect refused at low.
- Spring rider: check whether the child moves to another playground object after the ride.

🤖 Assisted with AI together with @rodneypantonial
