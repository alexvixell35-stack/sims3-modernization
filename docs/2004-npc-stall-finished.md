# 2004: npcstallfinished: npcstallend's limit counted from EA's Finished flag

Status: built 2026-12-12 from decompiled code and soak logs, default off, NOT RUN on its own (see "Soak").
Sub-switch of `npcstallend` (`NpcStallEnd.cs`, docs/649). On the fork this was docs/719 §11; docs/719 (npcloopexit,
posturecastguard) is in a separate PR, and nothing here needs it: npcloopexit's log suffix (`ea3h:`) and the
watchwaitdead step are not part of this change.

**Why.** npcstallend counts its 3 h from the first pass that saw the head instance (its start, to 10 sim-minutes). In the
combo-1211 Bridgeport soak residuals, 18 of 21 npcstallend stalls had the Sim already in EA's exit steps when our cut
landed, 0.1-0.2 sim-h after EA ended the loop: the band Jam `stopwait` (capped by waitbound at 20 sim-min) and
`watcherwait` (EA waits up to `Tuning.LongestWatcherWaitTimeMinutes`, 120). So the cut mostly cancels an exit EA is
already running, and its own exit steps then run on top.

**EA's flag** [verified, decompiled]. `ExitReason.Finished` = 0x40. EA's own loop end (`InteractionInstance.UpdateLoop`'s
3 h fun/stress exit) adds it to the Sim inside `DoLoop`; the steps after the loop
(`StopPlaying` / `RemoveJammer`, the watcher wait, WorkOut's `RequestWorkOutExit`) run with it set. EA clears exit
reasons only before a new `Run` or a transition, and a new head starts a new npcstallend track.

**Fix** (`NpcStallEnd.cs`, rule `NpcStallEndCore.FinishedSet / FinishedVerdict`; switch `npcstallfinished`, tuning
`kNpcStallFinished`, default off; acts only with `npcstallend` on). Each 10 sim-minute pass records the first pass at
which the tracked Sim's exit reason holds Finished. When a cut falls due (npcstallend's verdict "ended", nothing else
changed) and the flag was seen:
- on: the cut waits until `kNpcStallEndHours` (the same 3 h, same bounds) after that pass. (Since v0.3.6 a household Sim has npcstallend's own 12 h limit; for it the hold is 12 h.) Past it the cut runs as
  before: an exit step that itself hangs (`RemoveJammer`'s unbounded waits) is still cut, once, and the watchdog's
  sim-day reset stays the backstop.
- off: the cut runs as before and is counted (9621).
No EA value is changed (`kTimeoutForFunOrStressInteractions`, `LongestWatcherWaitTimeMinutes`, npcstallend's 3 h and
waitbound's 20 sim-min all stay). Scope is npcstallend's (since v0.3.6: every Sim, but a household, selected or
unknown-scope Sim only after 12 h and never in a player-ordered interaction), so the switch belongs in both soak arms.

**Counters 9620-9623** (`npcstallfinished_*` in the agent's `patches`):

| Counter | Meaning |
|---|---|
| 9620 | cuts held (once per stall) |
| 9621 | cuts into EA's exit with the switch off |
| 9622 | cuts after the hold ran out |
| 9623 | held stalls that left the head without our cut |

Log: `npcstallend: <Sim> <kind> stuck H sim-h, held: EA's Finished flag seen F sim-h ago (npcstallfinished)`; the
"ended" line says `(in EA's exit: Finished flag set, npcstallfinished off)` or `(Finished flag seen past the limit too)`.

**Pre-mortem.**
- **A loop whose mask leaves Finished out** (`SocializingFailed` of the social halves) keeps running with the flag set:
  its cut comes up to 3 h later than today (bounded, once). 9622 counts those.
- **The flag is set between two passes.** The hold counts from the pass that saw it, up to 10 sim-minutes late.
- **The flag is left over on a Sim whose head never ran** (a queued head): the track is per head instance, so the
  flag read is the running instance's; a later head starts a new track and a new read.

**Self-check.** `TS3_CSC=ts3-csc node tools/selftest/npcstallend/run.ts`: 8 new checks (Finished bit alone and among
others, no bit, off never holds, the BP cases 0.1 / 0.2 / 2 h held, the limit edge 3.0 / 3.01 with Decide's `<=`, the
tuning bounds, an exhaustive verdict table). 4 hand mutants, each killed: `<=` -> `<`; off -> hold; the bit 0x40 -> 0x200;
the raw tuning instead of `Limit`.

**Soak.** In the fork's combined soak sets combo-1211k and combo-1211m (both arms `--on kNpcStallFinished`, with npcstallend
on and many other fixes on), on Isla Paradiso and Sunset Valley: 9620 held 1-2 per IP run and 4-5 per SV run, 9623 equal to
9620 on every run (each held stall left the head through EA's own exit, no cut needed), 9622 = 0, 9621 = 0, no errors. Stalls of
3 h+ stayed at the low level the earlier combo sets already had (IP 3 / 7 / 8, SV 1 / 3 / 4 / 0 against 35 and 55 on the
release baseline); that drop came with the earlier sets, so it is not this switch's.

## Forced repro (2026-12-21)

Repro `npcstallfinished-force`, queue `tools/harness/queues/force-pr1067-1221.json` (package built with `--on kNpcStallFinished`).
It picks an NPC whose head npcstallend would cut, backdates only npcstallend's own track past the limit, sets EA's Finished
flag with `Sim.AddExitReason` and runs npcstallend's pass for that Sim. Off: the cut lands in EA's exit (would 9621).
On: the cut is held (fixed 9620). `NpcStallFinishedCheck "result"` logs one line with would / fixed / errors (4103, shared
with npcstallend). Built from code, not yet run in game.
