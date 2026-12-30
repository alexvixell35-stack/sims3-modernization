# Far-Sim timed moodlet rule (2026-12-12)

Branch `feature/far-buff-rule-1212`, holds `bugfix/far-search-1212` @10b704400. Switch `farsimbuffs` (off).
**Compiled, selftested, mutants killed. Not run in the game, not registered, no gate, selftest-all not run on this head.**

- **EA [verified, read]:** `Sim.Dispose` removes every moodlet (`OnRemoval` runs) and the description keeps none, so they are lost. A save
  keeps them only inside the live Sim. EA's travel path (`SimDescription.TravelBuffs`, not persisted, and `BuffManager.LoadBuffsFromTravel`)
  puts instances back. A T3 park needs nothing: the first `Autonomy.Update` takes off the whole gap.
- **Rule** (`FarBuffCore.cs`, game side `FarBuff.cs`): carried when the buff class overrides none of OnTimeout, OnRemoval, OnAddition,
  OnPostAddition, the instance class overrides neither OnTimeOutUpdated nor Dispose, and the moodlet starts no auto-solve action.
  Endless or unreadable = refused. Of 422 EA buff classes 250 override the end and 77 only OnAddition [counted, text scan].
  Moodlets with no class of their own are plain.
- **Put back** in `Ft4Ops.Forget`: our rebuild, a build by EA, the flush before a save. With `unloaddesimfarsave` a kept take is not
  rebuilt: its moodlets come back in the session, but that save does not have them (the unload stub loses them today as well).
- **The put-back starts nothing again [verified, read].** `LoadBuffsFromTravel` uses the private `AddBuff(BuffInstance)`, not the normal
  add: no `kGotBuff` event, no delay timer, no `OnPostAddition`, no balloon. It does call `OnAddition(travelReaddition: true)`; classes that
  override it are refused, the base is empty. The mood effect is added once to the new Sim's mood, which starts without it.
  One start effect was left: for a moodlet with `AttemptAutoSolve` and a solve commodity, `AddBuff` searches an action and queues it on the
  Sim, for NPCs too, also inside the save flush. Those moodlets are now refused ("other").
- **Careers stay refused** (comment at `Ft4CareerOk`): farcareer removes the docs/349 C-a alarm, but the end of a running beeper page is an
  alarm on the Sim. It dies with the Sim, `mPunishForMissingWork` stays set and `HoursUntilWork` is 0 for good [verified, read].
  Next step if wanted: refuse only while a page runs (flag by reflection, unknown = refuse).
- **Counters 9324-9329** (`fixes-9324`, moved from 9289-9294, which the far search uses in part): saved (switch off: would be saved),
  refused for an end effect, refused other, put back, ran out while away, errors. Counted per offered take, not per Sim.

## Checks
`tools/selftest/farsimbuffs/run.ts`: 121 cases (the put-back runs against the real hold table `FarSimT4Core`: every wake kind, EA's own
build, save flush, kept take, drop, world quit, failed rebuild) plus source lines. Mutants: core 9 of 9, `FarBuff.cs` 6 of 6 killed.
`householdexempt` ok, 87 of 87; no scope line changed (`FsExcl` asks household, selected and unknown scope first).
Compile: `TS3_REF_DIR=<main checkout>/game-copy/assemblies node tools/setup/build-fixes.ts`.

## To do
1. Repro: an NPC with a plain moodlet goes far and returns, minutes left = before minus time away; one with an end effect is refused.
   It also shows whether the game's Mono answers `Type.GetMethod(...).DeclaringType` as used in `FbOverrides` [inferred]; a failure there
   refuses the Sim and counts an error (9329).
2. `farcensus` (`bugfix/far-tpgate-1212`, that branch was not edited): compute the far answer twice per Sim, read-only: as now, and with
   the timed buff fact replaced by `FarBuffCore.Refuse(FbClass(s), true)`. Pass on/off as an argument, do not flip the switch. Print
   `far-old`, `far-new`, `buff-end`, `buff-other`. The tie rule is asked after the buff, so a Sim the new rule lets through must still pass it.
3. Full selftest-all, docs/51 section (no number reserved), `ts3agent` build (new switch name, not compiled here), fold, register.

## Open
- Untimed moodlets (count -1) and delayed ones are lost at a take, as before. `mStartTime` restarts, as in EA's travel.
- A moodlet the Sim gets during the fade (about one sim-minute) after an unload take is lost.
- Instance classes may hold references to objects of the old Sim [inferred harmless: EA saves them too].
