# 2000: Clumsy "Propose Marriage" cut halfway (proposebothhalves)

Status (2026-12-12): built from code, default off, NOT RUN in game. Branch `fix/clumsypropose-1212`. Switch `proposebothhalves`
(`kProposeBothHalves`), counters 9720-9729, repro `clumsypropose-force`, self-check `tools/selftest/proposebothhalves`.

## 1. Report and code path

Player report: in Paris, a Clumsy Sim's "Propose Marriage" animation glitches about halfway through.

[verified, decompiled] The propose action has a jazz graph function: `SocialCallback.ProceduralPropose` answers
`FumblePropose` when the proposer has the Clumsy trait and `NormalPropose` otherwise (`ActionData.GetJazzGraph`, called from
`SocialInteractionA.GetStateMachine`). Nothing on this path reads the world, so the bug is not Paris-specific in code.

[verified, decompiled] `SocialInteractionA.Run` plays the outcome state (`mTargetEffect.RHS.JazzState`: Accept, Reject or
HarshReject) with `RequestStateForActors(state, ...)`: `RequestState(yield: false, "x", state)` for the proposer, then
`RequestState(yield: true, "y", state)` for the partner. `StateMachineClient.RequestState` with yield waits in its event loop
until SACS event 11 (became idle) arrives for that one actor (or the wildcard actor) in the requested state; the proposer's
own idle event is not waited for. Run then adds `ExitReason.Finished`, updates the relationship and ends; `Cleanup` disposes
the state machine (`mSmc.Dispose()`).

[inferred, not yet measured] FumblePropose's proposer half is longer than the partner's half, so the proposer's clip is
still playing when the state machine is disposed and the next posture or interaction takes the Sim over: the "glitch about
halfway". The game data (jazz graphs, clips) is not on this machine (no game-copy of the packages), so the clip lengths were
not read; the repro measures them in game instead (§3).

None of the switched-on fixes acts during the propose animation (checked before this work).

## 2. Fix

`ProposeBothHalves.cs`, hook on `SocialInteractionA.RequestStateForActors(string, bool, bool)` (stub
`RequestStateForActorsOrig`), installed only when `kProposeBothHalves` is True in the package (`ApplyTuned`):

- Only the Propose Marriage action's outcome request (`ProposeBothHalvesCore.IsCase`: action key `Propose Marriage`, state
  not `init`). Every other social runs EA's method unchanged.
- The signal [verified, decompiled; native side inferred]: the SACS events EA's own `RequestState(yield)` loop ends on.
  With `kRequestEmulateEdith` (part of `DefaultRequestFlags`, added unless `kRequestDoNotWaitForAnimation`) an actor's half
  of a state ends with StateEntered (subtype 3, id = `HashString32(state)`) followed by AnimationDone (subtype 5, id = the
  actor's hash, `"x"` / `"y"`, or the wildcard 1109422689), or with a became-idle pair (subtype 11 + actor hash, then an
  event whose id is the state hash). Every delivered event passes `StateMachineClient.EventFired` (EA's yield loop through
  `GetNextEvent`, afterwards the async queue callback; `HandleEventsAsynchronously` is true for an acquired client). EA's
  loop opens its filters for the partner only and drops them when it returns, so the hook adds persistent handlers for
  subtypes 5 and 11 with the hash of `x` (`AddEventHandler(0, 5|11, hash x, ...)`); EA itself listens to AnimationDone on
  state machines (`Sim`, `OverlayComponent`: `AddPersistentSacsEventHandler(kSacsEventAnimationDone, ...)`).
  `PbhEventLog` (Core) stores the events (heartbeats and log messages only counted) and answers "the actor's half of S ended
  at tick t".
- Before EA's call: attach the listener (EventFired + the proposer filters).
- After EA's call returned (partner done): the partner's end not seen = no signal, no wait (counted). The proposer's half
  ended already = nothing to wait for (counted). Otherwise the hook sleeps a tick at a time until the proposer's half ended,
  at most `kCapTicks` (375 ticks, about 10 s at speed 1), and stops at once on an exit reason (player cancel), a destroyed Sim
  or a replaced state machine. The listener is detached in a `finally`.
- Tried and dropped:
  - clip lists from `AnimationUtil.GetActiveClips`: run 1 (2026-12-12) showed no clips at all for either Sim (`x [] y []`);
  - became-idle pairs alone: run 2 (6e2412520) logged none at all, on either arm (`idle []`); the log then stored only
    those pairs, so it is not known whether other events came; the log now keeps every subtype and prints counts;
  - a second yielding `RequestState(true, "x", outcome)` ("let EA wait for x"): with the default flags the request is
    redundant [inferred: `kRequestAllowDuplicateRequest` 0x80 / `kRequestAllowRequestForCurrentState` 0x100 unset; EA
    sets 0x100 exactly where it wants to restart a state, e.g. idle loops of store objects and `CuttingBoard_Prepare`],
    so no StateEntered comes; the yield loop's AnimationDone path needs StateEntered first, so only a became-idle pair or
    the request's timeout (`DefaultTimeout` 60 sim minutes) would end it, with no exit-reason check in between, and it
    would also wait for a proposer who is already done (NormalPropose). With 0x80/0x100 set it would replay the clip.
    `StateMachineClient` has no "wait until actor idle" or "current state of actor" call (public API: RequestState,
    EnterState, event handlers, Poll/WaitNextEvent, AbortRequested).
- Switch off at runtime with the hook installed: compare mode, the case is counted as "would" and nothing waits.

EA's tuning, clips, outcome and relationship effects are unchanged; only the end of the social (and so the dispose) waits for
the proposer's half. Propose Marriage is never autonomous (`SocialTest.TestProposeMarriage` refuses autonomous), so the
proposer is always a player's Sim: the fix is an EA bug fix (an animation played to its end), not a cap, skip or shortcut,
and there is no `hh` variant. Saves: the hook body yields; a save made during the wait keeps the frame through the stub remap
(docs/242, `swap-stack-audit.csv`).

Counters: [9720] propose state requests seen, [9721] waited (on), [9722] would (off), [9723] no idle signal (no wait),
[9724] waits ended with the proposer's half, [9725] capped, [9726] ended by an exit reason or a gone Sim, [9727] ticks waited
(sum), [9728] errors, [9729] proposer done first (before the partner's request returned). Log lines `proposebothhalves:
<proposer> -> <partner> graph <FumblePropose|NormalPropose> state <S>: waited, proposer's half ended <n> ticks; events ...`
(capped).

## 3. Probe and repro

`ProposeBothHalvesCheck("watch")` needs no hook (it works in an all-off package): every tick it reads the active
household's Sims and opens a session for each Propose Marriage social; when the social's `mSmc` exists it attaches the same
listener, and when `mSmc` turns null (Cleanup's Dispose) it detaches and writes one line:

`proposebothhalves probe: graph FumblePropose state Accept proposer Ann Wed clumsy yes partner Ben Wed: state entered at <e> ticks, partner done at <a> ticks, proposer done at <b> ticks, state machine ended at <c> ticks, proposer half cut <yes|no|unknown>; hook <none | EA returned at <r> ticks, <what> <n> ticks>; events <total> (entered .., anim done .., idle .., heartbeat .., message .., result .., interrupted ..) [<subtype> <x|y|*|state|init|hash> @<tick>; ...]`

Ticks count from the first tick `mSmc` existed; -1 = never. "cut yes" = the partner's end seen, the proposer's never before
the dispose; "unknown" = the partner's end not seen (no signal) or no dispose. The hook part (on arm) gives the timing view
without events: the tick EA's partner request returned and how long the hook then waited for the proposer (or why not).
The event counts show what reached the listener even when the expected ones did not.

`ProposeBothHalvesCheck("result")` returns the counters and every closed session after a
`proposebothhalves check: hooks live <bool>, rule ok, proposebothhalves <on|off>; ...` head.

Repro `clumsypropose-force` (Sunset Valley new game, empty lot): four young adults in one household, Ann (Clumsy, Hopeless
Romantic) and Ben going steady (LTR `Partner`), Cal (Hopeless Romantic, control, not Clumsy) and Dee going steady; Ann
proposes to Ben, then Cal to Dee, at speed 1.

Why Hopeless Romantic [verified, decompiled + NRaas copy of EA's social data]: Propose Marriage has one STC availability row,
STC `Hot` with LTR `Partner` (SAA table); `Conversation.GetSocialsForSTC` offers a player order only the current STC's row
(the first Amorous STC when the conversation is not Amorous), plus every STC's socials whose `ActorTraitsEncourage` /
`ActorTraitsRequired` holds one of the actor's traits. Propose's encourage list is Inappropriate, FamilyOriented,
HopelessRomantic, and its data bits (0x18) do not set DoesSocialOnlyAppearWhenSTCIsCurrent. The first run (Partner, liking
100, no conversation) did not offer it. Conditions the setup now meets: ages Y/A/E both sides; `CanHaveRomanceWith` (both
young adults, not related); `TestProposeMarriage`: player order, relationship exists, liking 100 >= 80
(`kLikingThresholdForMarriageAvailability`), no `Propose` interaction bit (Partner's LTR bits are MakeCommitment);
`CanGetMarried`: Partner's LTR row has SetsPartner 1, so `ForceChangeState` sets each as the other's partner (the home-world
branch is skipped), neither married, Marryable (default flag), same household, not ghosts, not the University world. Run it in two
loads: package with every fix off (no hook) and package with only `kProposeBothHalves` True.

Reading the result: off, Fumble "proposer half cut yes" proves the cut; "no" disproves the hypothesis (then look at what
follows the social instead); "unknown" means the signal did not work (read the event counts). On, the hook waited >= 1 and
ended >= 1 with cap 0 and errors 0, and the Fumble session shows "cut no" with a hook wait > 0 ticks, while the Normal
control shows "proposer done first" or a short wait. The verdict regexes are anchored on the `proposebothhalves check:`
result line (`| graph ...` parts), not on the repro's own text. Reject / HarshReject durations come only when EA's roll
rejects (liking 100 makes Accept likely); the state is in the line.

## 4. Open

- The event signal is not yet seen in game (run 2 saw no became-idle pairs; other subtypes were not logged then). If
  EventFired never fires for this state machine (counts all 0), both arms say "unknown" and the hook never waits; then the
  next step is a native look at how the SACS driver hands events to the script queue.
- Paris itself not tested (a vacation world needs a trip); nothing in the code path is world-specific.
- Siblings: every `SocialInteractionA` social has the same x-without-yield shape; only propose has a known longer proposer
  half. The probe's session code can be pointed at other action keys if more reports come.
