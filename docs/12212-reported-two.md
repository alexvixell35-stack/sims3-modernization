# 12212. Roommates who join a strange family, Ambrosia in the replicator (2026-12-22)

Status: `ambrosiabowl` proven in game 2026-12-23 (off BROKEN, on FIXED, errors 0). The results of the other switches are in the PR. Source `mods/ts3fixes/src/Reported2.cs`, checks in `Reported2Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `towniepoolid` | on | 112300 / 112301 / 112302 | a roommate who leaves gets a household of his own instead of joining a family found by an old id |
| `ambrosiabowl` | on | 112303 / 112304 / 112305 | the food replicator refuses Ambrosia in the mixing bowl, as it refuses the finished plate |

112306-112329 are spare.

## towniepoolid

- Cause: a roommate who leaves is put into the household whose id was noted the last time. The id is not saved and not reset when another game is loaded, where the same number is some other family, and the household found is not looked at, except for room. It can be a family with a home, also the played one.
- When: A roommate leaves in one game, then another save is loaded without closing the game, and a roommate leaves there. Or the household made for such roommates gets a home later. Story progression removes roommates from dorms and apartments on its own.
- Fix: the id is forgotten when the world is left, and before a roommate is put away the household found must have no home and be neither the played one, the travelling one nor one of EA's special ones. Otherwise the id is dropped and EA's own code makes a new household, as it does for the first roommate. A roommate who has joined a family in a save stays there; nothing is undone. The fix wraps the installed method, so it also works beside simler90's core mod.

## ambrosiabowl

- Cause: EA refuses Ambrosia in the food replicator, but only the finished plate asks for the recipe. The mixing bowl in which it is made is a dish too and says yes to everything, and the replicator then hands out finished Ambrosia.
- When: Cancel the cooking of Ambrosia when the bowl is out and store the bowl.
- Fix: a dish other than the finished plate gives EA's answer, except that it says no when the recipe is Ambrosia. The menu entry is then greyed out with EA's own text. Ambrosia that is already stored in a replicator stays and can still be made from it. **On by default since 2026-12-23**: EA refuses the finished plate, so the bowl is a gap and not a feature. What gets smaller for the player: the known trick of copying Ambrosia through the mixing bowl no longer works. Turn the switch off to keep it.

## Overlap

- Pager call-outs that never end are handled by `careerbeeper` (#852), not here.
- simler90's core mod replaces `PutRoommateInTowniePool` with a body that refuses the played, the travelling and the special households. A family with a home that is not played can still be hit there [verified in game, 2026-12-24, switch off: the roommate joined it]; the fix runs before his body and drops the id in that case too. It does not touch the replicator.

## Looked at and left alone

- Whether `towniepoolid` is the cause of what players have reported is only likely: the error is proven in the code, but the reports say no more than that random Sims appear, and nobody has seen this path happen in game. Tourists are not explained by it.
- Any half-made dish can be stored in the replicator and comes out finished. Only Ambrosia is refused by EA on purpose, so the others are left alone.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
