# 2142. Sliding bookcase left open when the walker's close alarm is lost (bookcaseclose, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `bookcaseclose` (tuning `kBookcaseClose`), default ON: it sits in a
routing portal (routing and movement changes usually start off), but it only runs EA's own close step on a bookcase
left open, so it is ON because it is a clear improvement. Source `mods/ts3fixes/src/BookcaseClose.cs`, check
`Fixes.BookcaseCloseCheck run|result` (`BookcaseCloseChecks.cs`). Found by the 2026-12-22 "leaks" sweep.

## EA's code

- [verified, decompiled `SlidingBookcase+SlidingBookcasePortalComponent`] `OnPortalStart` refuses a Sim with a route failure
  while the component's state machine client `smc` is set. When it opens the bookcase it acquires `smc`, plays the open state and
  then adds the close step as `AlarmManager.Global.AddAlarm(2 minutes, CloseBookcase, ..., AlarmType.DeleteOnReset, sim)`: the
  alarm belongs to the Sim walking through.
- [verified] Only `CloseBookcase` (close state, dispose, `smc = null`, the routing Sim off the use list) and the component's own
  `OnReset` clear `smc`.
- [verified, decompiled `AlarmManager`] a `DeleteOnReset` alarm is dropped when its owner is reset, and all alarms of a disposed
  owner are dropped. A Sim reset (a stuck-Sim reset is common right after a route problem) or a Sim leaving the world within the
  2 minutes therefore leaves the bookcase open with `smc` set: every later Sim gets a route failure at it until the bookcase itself
  is reset. Inside a tomb this can block progress.
- [verified] `OnPortalStart` writes `mCurrentlyRoutingSim` before its two refusal checks, so a refused second Sim replaces the
  Sim walking through, and the close step later takes the wrong Sim off the use list.

## Fix

A swap of `OnPortalStart` (method-body swap with an original stub). Before EA's body, a set `smc` with no pending
`CloseBookcase` timer for this component in `AlarmManager.Global` runs EA's own `CloseBookcase` first (what the lost alarm would
have done); EA's body then opens the bookcase for the new Sim as usual. When EA's body refuses the Sim, the routing Sim it
overwrote is put back. A pending close step, or an alarm table that cannot be read, leaves EA's state. No walk, teleport or
player order changes: the Sim walks through the bookcase as EA would have let it once the door had closed.

- Cost: the hook goes in only when the switch is on at load. The alarm table is scanned only when a Sim arrives at a bookcase
  that is open.
- Unbounded worlds: per-object work; the scan is proportional to pending alarms and only runs at an open bookcase.

## Counters

| Slot | Meaning |
|------|---------|
| 28632 | stuck-open bookcase closed with EA's CloseBookcase |
| 28633 | would: a stuck-open bookcase seen with the runtime switch off |
| 28634 | routing Sim kept on a refusal |
| 28635 | errors (EA's state kept) |

## Proof status

Pure check `bookcaseclose-check`, queue `tools/harness/queues/check-bookcaseclose-1222.json` (the default
package: the switch is on at load, so the hook is in). Not a forced repro: `OnPortalStart` yields in the bookcase's state machine while the door
opens, so the agent cannot call it, and the bug needs a Sim reset inside the 2-minute open window of a bookcase built into a wall.
The check runs the decision rows, confirms EA's members resolve, and counts stuck-open bookcases live; in play the counters show
it (28633 off, 28632 on). Built from code, not yet run in game.
