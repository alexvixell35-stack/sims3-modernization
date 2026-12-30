# Clouding switched-off tests L2: catch-up on an inhabited NPC home (design)

Branch `test/clouding-off-l2-1231` from 0f5a441107. Test only. NOTHING HAS RUN IN GAME. History and build hashes: `docs/handoff/clouding-off-l2-1231.md`.

## What it tests and why

`kCloudedGenericProducers`, `kCloudedGenericProcesses` and `kCloudedGenericDecay` ship OFF (`kCloudedCatchUp` ships ON) and have no game proof on an inhabited NPC home with a save afterwards. Queue `clouding-off-l2-1231-ea.json`, EA 1.69, set `clouding-off-l2-1231-ea169`:

- `l2-npc-save-on` (three switches on): pick an inhabited NPC home, place a junk pile, dishwasher and terrarium, re-cloud it, move the clock, bring it in, expect one replay line per mechanism, re-cloud, save with the lot out, reload, compare object counts.
- `l2-npc-save-off` (three switches off, `kCloudedCatchUp` on): same lot flow; the catch-up judges the lot but no callback may replay.
- Household home: counts marked before and compared after ("left alone").

Test ops in ts3fixes (reached only by a harness `CloudedBornCheck` call): `catchuppick-npc`, `catchupcontrol:<hh|pick>[:mark]` (reads only), and `catchupplace` widened to the one picked NPC home.

## How each job can fail

- Version or settings lines: wrong set, `Born`/`SaveLoad` off, `kCloudedCatchUp` off.
- ON: a missing `JunkPile.RollForFillUp` (count 2 or more), `Dishwasher.DishwasherFinishedCallback` or `MinorPetTerrarium.OnIncreaseDirtiness` catch-up line; dishwasher still running; household or NPC counts differ.
- OFF: a replayed mechanism name on a catch-up line.
- Both: `threw=`, `^FAIL`, a native or born fault, a census/twin/household-born line, any script error (`scriptErrorsMax: 0`).
- Not proven (marked hollow or N/A by the repro): no NPC home accepts, a placement fails, the re-cloud is refused, no running dishwasher, the lot is in before the save, the marks are lost over the reload.

## What a PASS does not show

- Page-in at save is not asserted by any step. The job ends in a reload, so it shows the state after the save barrier paged the home in, not "saved while out".
- The household comparison shows the lot was left alone, not that the replay exemption works.
- The junk pile replay on the picked lot is bound by a repro step; the queue's `logRequire` counts any lot.

## Pre-mortem

1. No NPC home passes `RcHomeRefusal` in Sunset Valley: job ends without a result. Fix: check which refusal, the de-sim setting first.
2. Static `sCxPick` / `sCpMarks` do not survive `load_save`: comparison hollow (inferred they survive).
3. A catch-up line is cut at 470 characters inside a mechanism name or right after `threw=`: a replay or throw is missed. Open.
4. The automatic re-cloud trigger takes the home out between steps: queue.ts turns `cloudedrecloudauto` off without `recloudAuto`; that this holds over `load_save` is inferred.
5. Game time or speed leaves an alarm not yet due: missing catch-up line reads as a switch fault.
6. A harness op stocks the wrong lot: see review point 1.

## Static review (diff 0f5a441107..HEAD)

1. [verified] `catchupplace` accepts an inhabited lot only when it equals `sCxNpcPick` and `CpNpcHome` still holds at place time. It refuses the player household's home, the active lot, the selected Sim's lot, a missing selected Sim, special households, any player member (a null member counts as player) and `TlHousehold`.
2. [verified] `CpNpcHome` calls a missing active household not eligible (unknown scope). `GenericCatchUpCore.NpcHome` has 10 cases in the `genericcatchup` selftest.
3. [verified] `catchupcontrol` changes no game object; `mark` writes only an in-memory dictionary.
4. [verified] The three generic switches are declared `false` and no shipped default changes; the repro sets them at run time.
5. [verified] The save the job writes is its own (`CloudL2NpcSave1231`); no save format change.
6. [inferred] The op strings cannot be reached in normal play: nothing but the harness calls `CloudedBornCheck` with them.
7. [inferred] EA's producer, finish and dirtiness callbacks run safely once on a re-clouded occupied home; this is what the run is for.

Ran on this branch per the handoff: ts3fixes compile with 0 unresolved refs, `genericcatchup` selftest, queue `--dry-run`, test-audit at write and start. Gate and game run are open.
