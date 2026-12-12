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
- Before EA's call: the proposer (state machine actor `x`) clip names (`AnimationUtil.GetActiveClips`).
- After EA's call returned (partner done): clips on the proposer that are new since then and in the body band (the state
  machine's own priority, or 10000-17499; facial idles, look-ats and carry layers do not count) are the proposer's half still
  playing. If there are any, the hook sleeps a tick at a time until none is left, at most `kCapTicks` (375 ticks, about 10 s
  at speed 1), and stops at once on an exit reason (player cancel), a destroyed Sim or a replaced state machine.
- Switch off at runtime with the hook installed: compare mode, the case is counted as "would" and nothing waits.

EA's tuning, clips, outcome and relationship effects are unchanged; only the end of the social (and so the dispose) waits for
the proposer's half. Propose Marriage is never autonomous (`SocialTest.TestProposeMarriage` refuses autonomous), so the
proposer is always a player's Sim: the fix is an EA bug fix (an animation played to its end), not a cap, skip or shortcut,
and there is no `hh` variant. Saves: the hook body yields; a save made during the wait keeps the frame through the stub remap
(docs/242, `swap-stack-audit.csv`).

Counters: [9720] propose state requests seen, [9721] waited (on), [9722] would (off), [9723] no proposer clip left after the
partner's half, [9724] waits ended with the proposer's clip, [9725] capped, [9726] ended by an exit reason or a gone Sim,
[9727] ticks waited (sum), [9728] errors, [9729] probe sessions closed. Log lines `proposebothhalves: <proposer> -> <partner>
graph <FumblePropose|NormalPropose> state <S>: waited, proposer's half ended <n> ticks, clip <name> ...` (capped).

## 3. Probe and repro

`ProposeBothHalvesCheck("watch")` needs no hook (it works in an all-off package): every tick it reads the active
household's Sims, opens a session for each Propose Marriage social, and records per Sim and clip the first and last tick
(from the tick the social's `mSmc` exists), the outcome state, and the tick `mSmc` turns null (Cleanup's Dispose). It
closes the session 75 ticks after the dispose and writes one line:

`proposebothhalves probe: graph FumblePropose state Accept proposer Ann Wed clumsy yes partner Ben Wed: proposer half <a> ticks, partner half <b> ticks, state machine ended at <c> ticks, proposer clip live at dispose <yes|no>, seen after dispose <yes|no>, partner clip live at dispose <yes|no>; smc pri <p> x [clips] y [clips]`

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

Reading the result: off, Fumble `proposer clip live at dispose yes` with proposer half > partner half proves the cut; `no`
disproves the hypothesis (then look at what follows the social instead). On, Fumble `live at dispose no`, waited >= 1,
ended >= 1, cap 0, errors 0. "seen after dispose" says whether the dispose itself stops the clip or the next animation does.
Reject / HarshReject durations come only when EA's roll rejects (liking 100 makes Accept likely); the state is in the line.

## 4. Open

- Not run in game. Clip names, priorities and lengths unknown until the first run; if the proposer's clips use a priority
  outside the body band, the hook sees no clip ("no clip" counts up, nothing waits) and the band needs widening.
- Paris itself not tested (a vacation world needs a trip); nothing in the code path is world-specific.
- Siblings: every `SocialInteractionA` social has the same x-without-yield shape; only propose has a known longer proposer
  half. The probe's session code can be pointed at other action keys if more reports come.
