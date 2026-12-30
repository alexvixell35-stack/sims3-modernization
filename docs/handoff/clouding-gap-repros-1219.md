# Repros festival and claims-tied with situation_clear (2026-12-19)

Branch `test/clouding-gap-repros-1219`, from `6cab01acf`. Causes and the command: `clouding-gap-forced-1219.md`. No game run, no build.

**Built**
- Harness step `recloud_free` (`tools/harness/recloud-free.ts`, wired in `repro.ts`). It asks for the re-cloud. When the answer names a situation blocker, it ends the NPC visit with `situation_clear`, reads back `refused`, `errors`, `still_listed` 0 and `exited` = `found`, then asks again. Any blocker left, any refused clear, or an NPC party at the timeout = `FAIL: hollow repro: ...`. It never ends a party.
- `clouded-festival-sv`: the three re-clouds use it (120 s each). Accepted only: `recloud out` with a census. Its later steps are unchanged.
- `far-claims-tied-sv`: the tied and the control re-cloud use it (60 s). The tie checks (`romance:[1-9]`, then the same Sim taken) are unchanged.
- Queue `clouding-gap-lenovo-rerun2-1219.json`: festival, festival-vanilla (control arm, Clouded.Born=0), claims-tied.

**Corrects the earlier handoff:** no step key is needed for the lot id. The refusal line names the lot, and `keep` / `{{name}}` exists in `repro.ts`.

**Before the run**
- Repin `agentPackage` to the combined EA build. Today's pin `situationclear-1219-ea169` is not in the main `game-copy`, so preflight refuses. With the old agent pinned in a scratch copy, the dry run passes. `reach-check` does not look inside `recloud_free`, so it does not notice an agent without `situation_clear`; the step then ends hollow.
- `gateBranch` names this branch; repoint it after the merge. selftest-all was not run.

**Not proven**
- [inferred] A visit caused the claims-tied refusal. A role or service request gives the same text and ends hollow.
- The festival blocker of the last run was an NpcParty; see the next section. It can still be HOLLOW.
- A cleared guest still on the lot can get a new visit before the next ask; the step then clears again.
- The tied Sim could leave the lot during retries; that would read as FAIL, not HOLLOW.
- `desimrefs: kept` is logged once per Sim, so its situation and lot can be old.
- The vanilla arm's `festival-state` lines are compared by hand.

## The festival party (second pass, 2026-12-19)

Evidence from job `gap2-festival` of `clouding-gap-lenovo-1219`:
- [verified: log] The party is an `NpcParty` at `0x6C11001CBE300EE0`, the home of Xander and Bessie Clavell. It is not on the festival lot `0x7D6F001A00D62480` (Central Park).
- [verified: log] The repro has no save: it starts a new Sunset Valley game (Sunday 08:02), so the party object was made during the run. The first line that names it is at about 00:21 to 00:23 on the third day, after the clock jumps 08:02 to 04:00 to 00:00. Its start time is not logged; that the jump over the evening started it is [inferred].
- [verified: log + `RcRouteLots`, `RcRouteClear`] The party alone does not refuse the lot. Xander refused it because he was routing (`route=near`) at that moment. A named Sim that is not routing passes this check.
- [verified: log] The old job asked for the re-cloud once (one `recloud begun`) and then read the same stored answer for 97 s. It does not show that the lot stayed blocked.

**Route taken:** `recloud_free` asks again every 1 to 2 s while a party Sim blocks (was about 8 s), to hit a moment between two routes. It ends nothing, the party stays, and every accept pattern and the HOLLOW rule are unchanged. The hollow text now gives the number of asks. No repro step, queue job or control arm changed, so the two arms stay comparable.

**Not chosen**
- A longer wait: case 1 was asked at 01:27 and 120 s is about 1.6 game hours, so it already ends near 03:00, the festival change. Case 3 must be out before 03:00.
- An extra skipped day: it crosses one more evening and can start another party. EA's party schedule was not read (no IL reader on this machine's path).
- Cloud before the evening: the lot has a pending 08:00 notice then, and never clouds.

**If it is HOLLOW again on the party:** read the asks and the `recloud_free blocked` lines. If Xander routes near the lot in all of them, read EA's party schedule (`NpcParty` in `Sims3GameplaySystems.dll`) and pick a weekday without one, the same day in both arms (`clock_hour` takes `day`).
