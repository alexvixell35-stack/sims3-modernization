# Clouding on-proof, urns and queued saves (2026-12-30)

Branch `test/clouding-on-proof-1230` from 0252ff0f2e. Status: urn ownership fix done with selftest; **the forced-repro queue is NOT written**. No game run, no gate, not pushed, no package registered.

## When an urn is destroyed (CloudedBornUrn.cs) [verified: read]
`BuLastTry` marks and `BuDestroyDoomed` (called by `BuDestroyAtWrite` in the write, after our refusals) destroys, with `BuMayDestroy` asked both times. All must hold: the urn is parked and neither attached nor stuck, its object is loaded and has no dead Sim linked after a repair try, its record has no living or playable Sim and no household, no Sim claims the grave, and the urn is not the player's or unclear (`BuOwnUrn`).

- Lot out, or a born urn whose object is not there yet: `f == null`, kept.
- Restore failed after the link: `BuUrnHolds`, kept.
- The mark is asked again at the write, so an urn repaired in between is kept.
- In normal play `BuReattach` links before anything else that can throw, so a mark seems reachable only through the test op `urnbreak` [inferred: whether EA's `DeadSimsDescription` is a plain field was not checked].

## Fault found and fixed
1. A played family that died out: `PlayedWorldLoad` fills `sPlayed` only from `Household.sHouseholdList`, so a family with no household left was not in it, although the store knows it. Its urns counted as NPC urns. `BuOwnId` now asks the store about the id.
2. A town played before the mod (or without it): `sPlayedKnown` is true but `sPlayedComplete` is false. Earlier families counted as NPCs. Not complete now counts as own.
3. An NPC urn on a home the player plays or played, or on no known lot, is now kept.

Effect: destroying now happens only in towns recorded since they were new (`ClearNpcCore.Complete`). In other saves the urn is left out of the file with the old save copied first, as for own urns.

## Static review
Only more cases are kept; no new destroy path. The same `BuOwnId` feeds `BuStaysBroken` and `BuTestOp`, so `urnbreak` also refuses those urns.

## Pre-mortem
- The feature rarely acts: intended, a leftover is better than a wrong delete.
- Store not answering or line not sent: own, kept.
- The store question runs per urn id during a save: only for parked urns that were not repaired.
- A travel world without its own stamp is not complete: nothing is destroyed there.

## Next: the queue (one EA queue, separate jobs, new save names, pins on a placeholder)
Ini from the release-queues one. The `bornurn:` lines go to the native log too (`DiagLine`). Queue lines use only `ShortcutLog`: raise `UserDiag.LinesPerPrefix` or add a counter.

1. **urn-destroy.** Start a NEW game with the mod, else the set is not complete and the job is hollow. `kCloudedUrnTestOps` on in a test package. With a cemetery out: op `urns`, op `urnbreak` (needs `testbreak urn=0x...`; `none parked` = HOLLOW), page the lot in, save under a new name. PASS: `bornurn: broken urns destroyed 1 kept 0`, counter 9696 = 1, op `urns` shows one live urn less, reload clean. FAIL: `kept 1`, or more than one gone.
2. **urn-kept.** Same without `urnbreak`: the lot comes in, the save is written, counter 9696 = 0, live urns and ids equal before, after and after reload. HOLLOW if no urn was parked and restored (`bornurn: in urn=`). For a household urn use `hhurnmark`, a household death, `hhurnref`, `hhurn`. `urnbreak` skips household urns, so a broken household urn is covered by the selftest only.
3. **save-queue.** Start save A, and while it runs ask for B from a context that cannot yield and not synchronous (`SbLater`, DisposeSpread.cs). A request from a yielding task waits in `SbWait` instead and does not log the line. PASS: `save-barrier: queued behind the running save` once, file B written exactly once after A, B reloads clean. HOLLOW: A had ended before B was asked. Check first whether ts3agent has a non-yielding save command; a new one needs its preconditions.

## Tests run
`node tools/selftest/saveaudit/run.ts`: exit 0 with 6 new mutants killed (died-out, unsent, gaps, no-lot, home, played-home). `build-fixes.ts` compiles. Not run: selftest-all, gate-check, queue dry-run.

fix reaches: needs fold (clouding release, merge/clouding-final-1231).

## Queue written (2026-12-31), not run
`tools/harness/queues/clouding-on-proof-1230-ea.json`: job `save-queue` (repro `save-queue-onproof`). Agent op: `save_game second=NAME`; `save_result.second` is `queued`, `not queued` (FAIL) or `not asked: ...` (A had finished: HOLLOW). Set pins are `clfinal1231d-ea169`.

**No `urn-destroy` job [verified: read]:** at release defaults no gravestone is ever parked, so the delete is unreachable (`BuOn()` is false with `kCloudedKeepObjects` + `kCloudedKeepUrns`, CloudedBornUrn.cs:35; `BuWorldLoaded` returns when `kCloudedBornScriptState`, :140). Its rules are covered by the `saveaudit` selftest. This replaces items 1 and 2 under "Next". Product code and switches are unchanged.

Limits: the `roundtrip` check compares object counts only (census differences pass) over every listed lot. The `save-barrier: refused before its pre-work` line is not written to the native log, so `logForbid` does not see it.

Not checked: anything in game. Unproven: MF first family has 2+ Sims (else HOLLOW); the save yields inside `SaveGame` so the second request lands (else HOLLOW).
