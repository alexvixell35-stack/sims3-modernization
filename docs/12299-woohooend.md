# 12299: five endings of WooHoo and Try for Baby that go wrong (caravan, underwater cave, conception sound)

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/WoohooEnd.cs`, checks `WoohooEndChecks.cs`, repros
`mods/ts3agent/src/plugin/Handlers/ForceWoohooEndHandlers.cs`. No tuning value changes. All five are EA bug fixes and ON by default. The hooks
are always installed; each switch is read when the hook runs. Prefix in code: `Wec`.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `caravancancel` | on | 116463-116465 | a cancel of the partner in the caravan no longer throws the asking Sim out of the act; a partner who breaks off before the act walks out |
| `cavecancel` | on | 116466-116468 | the partner of the underwater cave who is clicked away does not swim off while the act goes on |
| `cavebusy` | on | 116469-116471 | the first Sim in the cave does not block his partner's waiting order |
| `trailersting` | on | 116472-116474 | the conception sound in the seven WooHoo places that lack it |
| `caravanfxreset` | on | 116475-116477 | the caravan's WooHoo effect ends when the partner is reset in the act |

Slots 116463-116492 (`kCounterSlots` 116493); each switch: would / fixed / errors. 116478-116492 are spare.

## caravancancel

- Cause: the two Sims of the caravan act hold one order each, linked. A click on the partner's order in the act ends the asking Sim's order too,
  and EA then sends him out of the caravan while the act goes on (and the partner is cancelled before the act: the partner plays the act alone).
- What the player sees: one Sim climbs out in the middle of the act, the other goes on; or, when the partner is cancelled on the way in, the
  partner plays the act alone.
- Fix: when the partner's cancel ends the asking Sim's order IN the act, the hook takes him back in the same tick (invisible, on the use list,
  standard entry), waits until the partner is through or the partner's order is gone (reset, dead, caravan destroyed), sends the place event,
  walks out and returns true. His commodity updates are not started again. When the partner is cancelled BEFORE the act, the asking Sim walks out,
  the partner leaves by EA's own branch as soon as the asking Sim's order has ended: no act, no results (EA's game: the partner plays the act alone).
  Whoever ends with false and is still in the caravan's posture gets EA's own exit.
- r38-big01 (switch on) showed the partner still playing the act alone after a cancel BEFORE it: the first version took her mark "is in" back only when
  she still stood in the rabbit hole posture, and in this case she did not. Why not is open (the trace now prints her posture and exit reason). The mark
  is now taken back whenever her order ends without the act having begun, also by a reset or an error; not yet run in the game.
- Limits (EA's waits, not faults of ours): a cancel of the partner BEFORE the act takes effect only when the asking Sim has got in (EA's waits look at
  the other Sim only); the asking Sim's own cancel before the act works at once, as in EA's game. A cancel in the very last moment, when the
  asking Sim is already climbing out, hides him until he comes out of the door (EA shows him, we hide him again).
- Case 2 of the repro (cancel before the act) writes a trace: the partner's exit reason after the click, when it was gone, when the asking Sim got in, and
  who was in when the act began. SIMULATED there: a reason that is gone before the asking Sim is in is given back, so EA's one look at it always finds one;
  "given back 0 times" means the player's click alone was enough. If both play the act all the same the line says "not reached: ... both played it": no verdict.
  Job r35-big01 (2026-12-24): the act took place after the cancel in both arms and the asking Sim was out at the end; the old test called that "alone" without looking at the asking Sim.
- "A Sim still counts as inside" is printed in both cases of the repro but decides the verdict only in the case before the act.

## cavecancel

- Cause: the partner's order in the cave waits for the master's act; a cancel on the partner's order ends that wait at once.
  Read again in EA's code 2026-12-24: the swim to 3 m away that follows is cut off by the same cancel, so he ends his order rather than swims off.
- What the player sees: the partner's order ends in the middle of the act and he is free for his next one, while the other Sim's act goes on.
- Fix: the partner's order waits for the master to the end (hook on the routing call right after his wait). If he is not finished and the master still
  runs, EA's own wait for the master is run first. The cancel is NOT copied to the master.
- Limits: a cancel between the partner's arrival and the act does not stop the act (EA's too); he now stays to the end. A cancelled partner may stay
  in front of the cave instead of swimming off: INFERRED (his cancel is still on him when EA routes him), to be seen in game.

## cavebusy

- Cause: the cave's own test refuses the partner when the master is using it.
- What the player sees: the partner who has another order first is thrown out of the cave order once the first Sim is inside.
- Fix: only the partner's order passes the test (use count 1 and the user is the master's WooHooer), only on the Sim's own task. The partner's order
  always has the cave's own definition, also for Try for Baby. With two pairs only the partner of the Sim inside passes; two first Sims inside = EA's refusal.

## trailersting

- Cause: seven places start a pregnancy without the conception sound that the others play (the sound is only in EA's other places).
- Fix: `Pregnancy.Start` plays it when it comes from that Sim's own task, by the type of the current order (all seven). A pregnancy from elsewhere while a
  Sim visits a rabbit hole stays silent. The plant Sim case is left to EA (it plays one); the other two sound sources (train station travel, breed mare)
  are other kinds of order and do not match: no double sound. One of the two Sims has to be playable. Stacks with the hook of `plantwoohoonull` on the same method.

## caravanfxreset

- Cause: a reset of the partner in the act leaves the caravan's WooHoo effect on for good.
- Fix: on the reset of the partner's order at the head of his queue, effect on, and no other pair in the act on the same caravan, EA's own
  `TurnOffWooHooEffect` is called. Only calls that method, so it works together with #1984.

## Left out

`woohoopairlink` (stop the partner's results when the other order is cancelled in the act): rare and needs other hooks (results, clothes, wardrobe exit).
EA's link only cancels the other order; the partner looks at no exit reason after the act begins.

## Numbers of our own

240 Sim minutes limit per repro step; 240 ticks until the asking Sim's order ends in `cavecancel`; a household of at most 5 humans. None in the fixes.

## Test (nothing run in game)

Repros `<switch>-force`, queues `force-<switch>-1223`, agent steps `<switch>_force` (setup | trigger | read | undo). Two test Sims of our own join the
active household, the same pair in the off and the on arm; undo resets them between the arms, `undo all` removes them. Off `verdict: BROKEN`, on
`verdict: FIXED`, errors 0. "not finished" and "not reached: ..." lines are no verdict. Order: caravancancel, caravanfxreset, trailersting, then cavecancel, cavebusy.

REAL: EA's own orders (PushWooHoo / the cave's order), EA's code for the act, the player's cancel is `HudModel.CancelInteraction`, the call the queue on
screen makes (PlayerClick.cs is not in this branch: none of the five switches asks it); the reset in `caravanfxreset`.
SIMULATED in `caravancancel` and `caravanfxreset`: the test itself gives the two orders that EA's social would give, the partner's first.
SIMULATED: in the caravan the social before the order is skipped (EA's `PushWooHoo` is called directly); in the cave nobody dives, swims or plays the
act: EA's own orders of the cave stand at the head of both queues for a moment, and the test calls EA's lines on them (`cavecancel`: the cancel,
`DoLoop`, `RouteToObjectRadius`; `cavebusy`: `Test` of the partner's order on his own task, as the queue asks it, diving posture put in for that tick). `trailersting`: SIMULATED, no visit is played; an order of the seventh kind
(a visit to a rabbit hole) makes the one call all seven places make, EA's `Pregnancy.Start`. **The proof there is only our own counter, the sound is not heard**: BROKEN/FIXED shows that the hook ran and a conception
happened, no more.

- The cave repros need a new Isla Paradiso game with an underwater cave on a dive lot. **Whether that world has one is NOT checked.** Without one the setup
  stops ("no free underwater cave on a dive lot"), no result; nothing stands in for the cave.
- Only a look at the game shows: the exit animation of the Sims leaving the caravan (INFERRED: the partner's exit with the asking Sim already in the shared
  state machine; two Sims walking out at once), whether the hidden Sim is really invisible in the act, and the cave swim-off.
- Unproven pieces of the repros, look here first when a run fails: catalogue names `gypsy`, `trailer`, `sarcoph` for placing objects (only `gypsy` is
  used elsewhere); PushWooHoo without a running order; the click from a watcher task; the cave's effect as the sign of the act; removing the test Sims.
