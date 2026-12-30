# Handoff: far rebuild (2026-12-12). Compiles; offline selftests pass; game not run

Branch `bugfix/far-rebuild-1212` from `bugfix/desim-return-1212` @ec7dd712c. Source: far-sim-p1-1212.md M3, M4, M1. Code: `FarSimRebuild.cs`.

## Built (three switches, all default off)
- M3, `farrebuildunseen`: `RebuildNow`, `DsMake` try 1, `UdRsInstantiate`, `UdReinstateLaterTick`, `DrOne`. Only the approach wake and the
  return lists wait (20 s [assumed]), then the least visible spot, logged. Alarm, level, story, liveness, save: no wait. Save try 2 is unchanged.
- M4, `clouddesimwake`: `Ft4Wake`, `Ft4DueNote`, `FhsAny` also know stub claims. Due alarms only if the description owns them (ageing),
  not the job's: else every removed worker is made in the same frame at work start.
- Elder: EA's day pass sets the alarm again, body or not [verified, AgingManager.DayPassedCallback]; the due-alarm wake makes the body first.
- M4, `clouddesimtied`: one predicate, `UdTieWhy` (`UdTied`), for an NPC that must not lose its body. Unreadable or no household = tied.
  - Reasons: pregnant; romance with a household Sim; guest or invited (on the way to the household's home, a situation shared with a
    household Sim or held at its home, a party invitation); phone (a household Sim has a call queued or running).
  - Callers: `UdOdd` (so `ClearArea`, `UdKeepers` and the NPC car clean-up), the walk-off in `UdTick`, `RcRouteClear` and `FpoResetScan`
    (both cancelled the NPC's interaction and faded it after 2 s).
  - Carried, carrying, and a household Sim on or heading to the lot were kept before this switch; they are only counted here.
  - Counter 9305: lots kept, one per lot and reason. Per reason: log line `farrebuild: tied lot=... why=... lots=...` and `tied-lots=` in
    `cloudedborn desimstate`.
- M1: the comment of `kUnloadDesimFarSave` is corrected.
- Counter array: `kCounterSlots` is 10000 already, 9300-9307 fit [verified].

## Known limits
- Phone: EA keeps the other Sim in private fields of private call classes (`mSimToCall`), not in `SelectedObjects` as the earlier plan said
  [verified, decompiled Phone.CallChat / CallInviteOver]. So any household call ties every NPC asked about until it ends.
- A far take in flight (`FarTake`) that times out goes to the stub without asking `UdTied` again.
- Far-Sim's own takes of unseen Sims outside an unload do not ask `UdTied`.

## Plan text correction (belongs in docs/handoff/far-sim-on-1212d.md on feature/far-sim-on-1212; not edited there)
- Row "B save" and the line "vanilla loads the save with nobody lost": with `unloaddesimfarsave` on and `kDirectSimSave` off, `DsBeforeSave`
  gives every held NPC a Sim beside its home before EA writes, so the file holds every body. The switch skips the rebuild on the clouded
  lot and the page-in at the save; it does not leave far Sims bodiless in the file.
- Fallback (a): keep `unloaddesimfarsave` ON and set `kDirectSimSave` off. `unloaddesimfarsave=0` only brings the page-in back.
- docs/handoff/integration-1212d.md: the same pair. The three switches above are not in its `-on` list yet.

## Open
1. refs-resolve-check did not run: it needs a game-copy folder in the worktree (the build used `TS3_REF_DIR`).
2. Repro clouded-desim-return-far-sv: wake by call and elder, and a tied NPC (none yet). `age_up` needs a live Sim, so it cannot age a
   removed elder; no op for a call was found.
3. Mutants: 22 of 22 killed (UnloadDesimCore 14, FarSimRebuild 8).
4. PLAN, ledger, index, docs/51 (20 s). No registration, gate or merge. Full selftest-all not run.
