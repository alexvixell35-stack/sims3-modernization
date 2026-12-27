# 953. Turned away from a private bathroom while another stands free (`bathtwin`, `bathtwinhh`)

2026-12-04, `post/hhwait-1204`. Built from code, **not yet run in game**. Default off. Counters 6190-6196.
Rules: `mods/ts3fixes/src/BathTwinCore.cs`; game side: `BathTwin.cs`, called from `StandWaitLocked.cs` at its give-up.
Offline check: `node tools/selftest/bathtwin/run.ts` (18/18). Live check: `BathTwinCheck run`.

## 1. Review of what already covers household bathroom waits (upstream/main)

| Case | Covered by |
| --- | --- |
| Autonomy picks a fixture in a room with privacy | `privacyroom` (ON) |
| Autonomy picks the fixture that frees later | `facilityplan` + `facilityplanhh` pick hook (ON) |
| Waiting in a toilet / sink / shower / bath line while a twin frees sooner | `facilityplan` wait step (ON), `lineswitch` / `lineswitchhh` (off) |
| A household Sim whose bladder is low with every toilet busy | `bathroomwait` (ON), planner order |
| Family may use another fixture in a private room | `familybath` + `familybathhh` (ON, changes an EA rule) |
| Standing at the door of a room that went private on the way | `standwaitlocked` + `standwaitlockedhh` (ON): ends the wait, the route fails |
| **after that give-up, the need is dropped while a free twin exists** | **nothing: this doc** |

## 2. What EA does [verified, decompiled `Toilet.UseToilet.Run`, `SimQueue.WaitForTurn`, `PrivacySituation`]

`UseToilet.Run` waits in the toilet's line first (`WaitForTurn`, the only place EA ever substitutes another object:
`TryReplacementInteraction` on the first pass), then routes to the slot. A privacy situation that starts in that room
while the Sim walks locks the room's portals for an autonomous action; the Sim's obstacle stand-and-wait replans each
cycle and fails with "destination portal locked". `standwaitlocked` ends that after `kStandWaitLockedCycles` cycles the
game's way: the route fails and `UseToilet` (or `TakeShower`, `TakeBath`, a sink use) returns false. Nothing offers the
house's other toilet: the Sim picks again only at its next autonomy pass, often the same room once privacy ends.

## 3. Fix

At that give-up, if the Sim's running action targets a toilet, sink, shower or bath (lineswitch's bathroom group), is
autonomous (`HhDirected` false) and the Sim is human: lineswitch's own search (`LswFind`: same kind, not the waited
object, no user, no line, nobody else heading there, the same definition's `Test` passes, a plan to it succeeds, same
room / level / nearest first) finds a free twin outside the locked room; the same definition on it is pushed as a
continuation (`WasInUse` as EA's substitution). The failed route ends, the Sim walks to the twin.

- Kinds (`BathTwinCore.Kind`, added 2026-12-04 after the PR #916 sibling triage): lineswitch's toilet / sink / shower /
  bath, plus `AllInOneBathroom` (its `UseAllInOneBathroom` only) and `SonicShower` (`QuickieCleanse`, `PowerCleanse`),
  which derive from `GameObject` only and which `LswKind` leaves out. Their repair, vomit, put-out-self (on fire), woohoo
  and upgrade interactions are never moved. The search is lineswitch's `LswFind` with the kind passed in; lineswitch's
  own lines are unchanged (`LswKind` still answers null for these two).
- A player-locked door makes the plan fail: never crossed. Another private room fails the plan too.
- A player's order is never redirected (the game never privacy-locks one, and `HhDirected` is checked anyway).
- No teleport, no lock opened, no line jumped.
- Scope: `bathtwin` NPCs; `bathtwinhh` household and selected Sims. Off = compare mode ("would" counted).
- Needs `standwaitlocked` (and `standwaitlockedhh` for household Sims) on: both are ON on main.

Related, not duplicated: PR #913 (`post/sweep-1204`) adds `standwaitnodest` / `standwaitnodesthh`, which end a blocked
stand-wait after 2 "no destination" replans in a row (UseToilet waits among them). That is a different plan result
from the "destination portal locked" give-up bathtwin hooks; bathtwin does not end any wait itself. Once both are on
main, the same twin push could be offered at the `standwaitnodest` give-up for a bathroom fixture (follow-up, not built).

Counters: 6190 sent, 6191 would (off), 6192 household exempt, 6193 no free twin, 6194 player's order kept, 6195 errors,
6196 privacy give-ups at a bathroom fixture. Line `bathtwin: sent: ...` with `lineswitchlog` or `standwaitlog` on.

## 4. Siblings (rule `hhwait-line-without-substitution` in `tools/static/hhwait-siblings.semgrep.yml`)

79 `WaitForTurn` calls with a behaviour that never substitutes. Bathroom ones `Shower`, `ShowerOutdoor`,
`ShowerPublic_Dance` (`IShowerable`) and `Bathtub` are covered by lineswitch's free-twin rule and by the planner, and
bathtwin acts for them. `AllInOneBathroom` and `SonicShower` (Into the Future) derive from `GameObject` only, so lineswitch and the
planner leave them out (`LswKind` answers null); **bathtwin now handles them** (§3).
**Lead (facilityplan, on main):** the planner's kinds (`FacilityPlanCore.kKindNames`: toilet, shower, bath, sink, fridge;
`FpObjects`) do not include them either, so their busy-until, pick factor and line moves are EA's. Adding them needs
their motive (an all-in-one fills Bladder and Hygiene in one use) and is a follow-up for facilityplan, not built here. Leads, not changed (not household waits at a bathroom; a twin rule there would be a new
feature): dressers / wardrobes / mirrors (`CutAheadOfLowerPrioritySims`, `DefaultEvict`), fridges and dishwashers
(fridgeshare, fridgeline exist), bookshelves and computers (`lineswitchpc`), bars and kegs. In mods/: `FridgeShare.cs`
(its own wait, by design).

## 5. How to prove it in game

Two-bathroom household storm (6-8 Sims, the docs/686 §44 s691 house plus a second bathroom), `bathtwin` +
`bathtwinhh` + `standwaitlog` on vs off: count 6196 / 6190 / 6191 and the toilet waits (`hhwait` per Sim-day).
Expected: every "would" becomes "sent", no new route-fail loops, no script errors (6195).
