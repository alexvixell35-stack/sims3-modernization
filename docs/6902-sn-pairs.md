# 6902. Pair actions and conventions (three switches, 2026-12-22)

Status: built from code, no full in-game proof yet (see below). Source `mods/ts3fixes/src/SnPairs.cs`, checks in `SnPairsChecks.cs`. Each fix has its own switch,
all ON (EA bugs; EA's own neighbours do it right). Swaps are installed, with original stubs, only when on at load. No tuning value changes.
All code claims are [verified, decompiled]; in-game effects are inferred from the code.

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `pairjigspot` | `kPairJigSpot` | 58060 / 58061 / 58062 |
| `bonechatend` | `kBoneChatEnd` | 58063 / 58064 / 58065 |
| `conventionflag` | `kConventionFlag` | 58066 / 58067 / 58068 |

58069-58079 are spare.

## pairjigspot

Golden Touch on a Sim, Tutoring, Adjust Trait Chips, Give Simoleons and the SimBot's Scan pass one of the two Sims to
`FindGoodLocationNearby` and then put a two-Sim jig at the answer. The partner's spot is never tested, so it can be inside a wall or an
object. The first Sim then fails its route or stands in something. Throwing an elixir and dew bubbles pass the jig.

Fix: right before the first Sim walks, the same search runs for the jig, from EA's place. When the pair fits there nothing changes. When it
does not, the jig moves to the place the search found, or turns when the pair fits at the same place in another heading (added 2026-12-23:
before, that case was taken for a fit). When nothing is found, EA's place stays. No order is blocked, and no Sim is moved.

The place can therefore differ from EA's, but only where EA's did not fit both Sims.

## bonechatend

The player's Sim waits until Bonehilda arrives or her half of the chat is gone. After the wait EA leaves only when her route failed or the
player cancelled. If her half ended for another reason (she is called to work or returns to the coffin), the chat is played with nobody
there. Fix: the Sim also leaves when her half is gone and she never arrived. EA's steps run in our body; her own half stays EA's.

## conventionflag

`HoldPsychicConvention` and `HoldGameConvention` set "is hosting" on the career before their loop and clear it after it. A reset in between
leaves the saved flag set, and `IsMissingWork` returns false as long as it is: the Sim can skip work for good. Fix: `IsMissingWork` clears
the flag when the career's Sim has no such convention running or queued. This also repairs saves. Work missed from then on counts as usual.

## Checked and not built

| Lead | Result |
|---|---|
| The robot dance (`InstructToEntertainMe`) searches with a Sim too | Its jig only brings the Sims close; the dance then places its own jig correctly. |
| Private readings are not reset on promotion | Deliberate. The targets in the career data grow with the level (2, 4, 6, 6 for a Scam Artist; 7, 15, 20, 25, 30 for a Mystic), so the count is meant for the whole career. Concerts in the Music career work the same way. |
| A refused private reading has no cooldown | Looks deliberate: the time is stored in an explicit "accepted" branch, and EA has no number for a refusal. |

## Works with

- `conventioncooldown` (docs/2155) repairs the cooldown flag after a trip, not this flag.
- `BonehildaCoffin` spawning, dismissal and removal belong to another branch and use other methods.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force` (`ForceSnPairsHandlers.cs`). Off must
read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `bonechatend` is judged by its
counters, which rise only in the fault case. `undo` takes every test change back.

`pairjigspot` in game on 2026-12-23, switch off: `would` 1, so EA's place was not the one the search gives for the pair (BROKEN). Switch on:
no verdict, no counter rose. The log shows that order running and asking for its route, so it was not held back; the switch is read only
after the search, so it cannot be the cause. EA's place simply needed no other one for the pair by then. Why is not in the log: the step put
the target on its spot 2 s before the order, so it could walk off, and it did not look where the jig stood.

The step now keeps both NPCs still (`ready`: standing, no autonomy until `undo`), puts both in place and gives the order in one call, uses
the same Sims and spot in both arms, and asks EA's own test whether the pair fits where the jig stands. Made by the test: the spot, the
moodlet Honored Philanthropist (EA's tuning asks for it, Into the Future) and the order. This form has not been run yet.
