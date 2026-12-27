# 2134. Relationships panel: stale "relationship changed" glow (relglowstale), and other live-mode UI leads (2026-12-19)

Static bug hunt over the live-mode UI (HUD panels, TNS, map view, skill journal, time controls). Sources: UI.dll and
Sims3GameplaySystems read with ilspycmd (1.67). No EA code is reproduced here, only class, method and field names.
Claim marks: **[verified]** = read in the IL/decompile; **[inferred]** = our reading, not proven in game.

**Status: `relglowstale` built 2026-12-19, selftest passes, proven in game 2026-12-27 (`relglowstale-forced`: with the switch off the spent list stays after the rebuild, with it on the list is cleared, 0 errors), default on.**

## 1. The bug [verified]

`Sims3.UI.Hud.RelationshipsPanel` keeps `mSimLTRChangedList` (ids of Sims whose relationship label changed). A
`RelationshipsChanged` event marks the panel dirty and `OnTick` compares the grid with the model:

- a row whose LTR text changed: the Sim's id is added to the list;
- then either **no rebuild**: the glow (child window 37 of the row) is shown for those rows and the list is cleared;
- or **rebuild** (`Repopulate`): when the relationship count changed, a row is missing, or `UpdateLastTalkedTo` reports a
  new "last talked to" Sim. `Repopulate` -> `AddRelationToGrid` shows the glow for every id in the list. Nothing clears
  the list on this path.

Only two other places clear it: `OnTick`'s no-rebuild path and `OnSimChanged` while the panel is visible. So after a
rebuild pass, every later `Repopulate` (filter/sort click, `VisitorsChanged`, `CareerUpdated`, `OccultUpdated`,
`SimCurrentWorldChanged`, the panel opened after a hidden Sim switch, the next rebuild pass) flashes the glow again for
Sims whose relationship changed long ago, also on another Sim's panel after a switch made with the panel closed. The
list grows with duplicates (plain `Add`) until a no-rebuild pass happens.

The rebuild path is the common one: the first social with a new Sim changes both the LTR label and the "last talked to"
Sim in the same pass.

Repro (player): open the Relationships panel, have the active Sim chat with a Sim until the label changes (e.g. to
Friend), then click a filter button or let a visitor arrive: the row glows again each time [inferred from code; not run].

## 2. Fix `relglowstale`

Hook on `RelationshipsPanel.Repopulate` (installed only when `kRelGlowStale` is on at load, from `ApplyTuned`): the
game's `Repopulate` runs first, unchanged, and draws the glows; then the spent list is cleared, as the game's own
no-rebuild path does. Pure part `RelGlowStaleCore.AfterRepopulate`, selftest `tools/selftest/relglowstale` (models the
list lifecycle: off = Sim glows 4 times over the sequence, on = once). On any error the list is left as the game has it
(counter 10602). UI only, nothing saved, no deferral: no household variant needed.

Counters: [10600] rebuilds after which a spent list was cleared, [10601] ids dropped, [10602] errors.

Overlap: none known. Tiny UI Fix replaces UI.dll but leaves `Repopulate` unchanged (docs/data/mod-method-diff.csv lists
only `OnMouseMoveEvent` for this class); no NRaas or simler90 code touches the panel.

## 3. Other leads (not built)

| Lead | Where | Cause | Fix (one line) | Sure |
|---|---|---|---|---|
| Career panel minute handlers left on the HUD model | `CareerPanel.Dispose`, `ActiveCareerPanel.Dispose` | `FillCareerInfo` / `FillInInfo` add `HudModel.MinuteChanged += Update`; only `OnVisibilityChange(false)` removes it, `Dispose` does not (every other panel that subscribes in `OnVisibilityChange` removes in `Dispose`). A HUD unload (build/buy) with the career panel open leaves the dead panel's `Update` called every game minute | hudunsub-style: remove `MinuteChanged`/`Update` whose target is the disposing panel in both `Dispose` | code certain; trigger needs no visibility event at unload [inferred] |
| TNS new-post loop | `NotificationManager.ClearAllNewPostNotifications` | `Remove` takes an entry out of `mNewPostNotifications` only when it is found in a category list; `ConnectedNewPost.Create` adds to the new-post list after `Add`, which can reject and dispose it; then the `while (Count > 0)` loop never ends | remove from `mNewPostNotifications` unconditionally in the loop | code certain; online (Connected) only, out of scope |
| Wrong phone for skin/broken state | `HudModel.OnSelectedSimChanged` | future phone found, but skin and broken state are read from `Find<IPhoneSmart>()`, which can be another smart phone in the inventory | read them from the future phone | code certain, cosmetic, rare |
| Career panel `Update` on degree history | `CareerPanel.Update` | returns early only for career history; with the degree-history tab the minute handler still fills hidden job windows | also return for `kDegreeHistory` | minor waste |
