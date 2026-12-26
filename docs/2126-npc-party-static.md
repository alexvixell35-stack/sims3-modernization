# 2126. NPC party: the link to the pending party is not saved (npcpartystatic, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `npcpartystatic` (tuning `kNpcPartyStatic`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/NpcPartyStatic.cs`, check `Fixes.NpcPartyStaticCheck run|result`.

## EA's defect

- [verified, decompiled `NpcParty`] `sNpcParty` (the one pending or running NPC party) and `sLastPartyLot` are plain
  statics. `sNpcPartyType`, declared next to them, is `[PersistableStatic]`.
- [verified, `Situation`, `AutonomyManager.Startup`] The party situation is saved: `Situation`'s parameterless
  constructor puts each loaded situation back into `sAllSituations`, and `Startup` only ends them for a new game.
  Nothing re-links `sNpcParty` after a load.
- With the link null while the party lives:
  - `TryGetNpcPartyOnLot`, `LotHasNpcParty` and `IsHostAtNpcParty` answer null / false: no party map tag, a plain
    visit instead of "Attend / Crash party", the celebrity-lot and banned-Sim tests are skipped.
  - `ReadyNpcPartyHostAndGuests` refuses only when `sNpcParty != null`, so the daily roll can start a second party.
  - `CleanUp` sets `sNpcParty = null` without checking it is this party, so the orphan's end erases the new party's
    link. It also zeroes the two forced-celebrity-level statics.
  - `PushPartyOpportunities` returns at once while `sLastPartyLot` is null (fraternity / sorority party
    opportunities); `sLastPartyLot` also keeps a `Lot` of the world that was quit.
- In game [inferred from the code]: save after the invitation and reload before or during the party: the map tag and
  the attend option are gone, and a second invitation can arrive the same day.

## Fix

- World load finished: if `sNpcParty` is null, the first live `NpcParty` in `Situation.sAllSituations` is linked again,
  and `sLastPartyLot` is set from it when null.
- `NpcParty.CleanUp` (swap; EA's body runs unchanged): when the link named another party before the call, it and the two
  celebrity-level statics are put back afterwards.
- World quit: `sLastPartyLot` is cleared.

The save/load system is not touched and nothing new is saved. Cost: one pass over `sAllSituations` per world load.

## Counters

| Slot | Meaning |
|------|---------|
| 28810 | would: switch off, orphan party at load, another party's `CleanUp`, or lot kept at quit |
| 28811 | party linked again at load |
| 28812 | link kept through another party's `CleanUp` |
| 28813 | `sLastPartyLot` cleared at quit |
| 28814 | errors |

The slots were picked by hand above every reservation: `tools/registry.ts` has no free contributor block left, so they
are not in `registry-reservations.json` and may need renumbering at import.

## Proof status

Not run in game. Offline: Roslyn build, refs-resolve-check, fix-repro-check, swap-stack-audit, queue dry-run.

Forced repro `npcpartystatic-force`, queue `tools/harness/queues/force-npcpartystatic-1222.json`. `setup` takes the
scheduled party (or EA's `StartNpcParty`, 12 h ahead), clears the link as a load does and lets EA start a second party;
`trigger` runs the load step and ends the second party with EA's `Exit`; `read` asks `TryGetNpcPartyOnLot`. Off: the
party is live but not linked (BROKEN, would 28810). On: linked, and still linked after the other party's `CleanUp`
(FIXED, fixed 28811, kept 28812). The setup needs a household that EA's `StartNpcParty` accepts as host; if none, the
step says so and the job fails without a verdict.

Overlap: none. kegleftover (#1296) and hostleftscore (#1298) touch party end states only. NRaas Overwatch removes
hostless NPC parties on load (another thing; its code was not read for this).
