# 3601: promrelated, the ask-to-prom phone branch throws for uninstantiated teens

2026-12-22. Static read of the decompiled 1.67 code (kept local in `game-copy/`). Built, forced repro written, not yet run in game.

Switch `promrelated` (tuning `kPromRelated`), **default ON**: an EA bug fix, every Sim. Counters 35210-35213. It fixes the root cause behind `phonecallrearm` (docs/573 §3), which stays as the safety net.

## The bug [verified, decompiled]
- `Phone.FindCallParticipants`, branch `RandomCallType.kAskToProm`, tests `sim.IsRelated(callerDescription.CreatedSim)`.
- `Sim.IsRelated` reads `other.SimDescription.Genealogy`, so it throws `NullReferenceException` for a caller who is not instantiated: homeless townie teens, teens at boarding school or on a trip.
- `PromSituation.IsGoingToProm(SimDescription)` is true for every teen while a prom exists, so the test is reached as soon as such a teen has liking above `kLTRThresholdForSimToBeCalledChatMin` with a household teen.
- `ConsiderGeneratingPhoneCall` tries the prom branch on `kChanceToAskToPromWhenChatting` (0.75 shipped) of chat attempts. Each throw ends the attempt: no chat call, no invitation, no prom call. Before `phonecallrearm` it also stopped every later random call for the session; with it, the alarm is re-armed but the call is still lost.
- A prom call can never come from an uninstantiated teen, who is the usual caller.

## The fix
- `FindCallParticipants` is hooked. Every call type except `kAskToProm` runs EA's method unchanged.
- For `kAskToProm` the fix runs the same selection with every EA test in EA's order (`GetAppropriateCallers`, `IsSimAvailableForCall`, `IsGoingToProm` for both, relatedness, `HasPromDate` for both, weight from `RomanceVisibilityState.GetWeightToPlaceCallOrInviteOver`, weighted pick). Relatedness uses EA's own rule on the two descriptions: `Genealogy.IsBloodRelated || IsStepRelated`, which is what `Sim.IsRelated` does with the Sims' descriptions.
- No tuning changes. No Sim is moved. The random pick uses `RandomUtil.GetWeightedIndex` instead of EA's `GetWeightedRandomObjectFromList` over private `CallCandidate`s: the same weights.
- With the runtime switch off the method runs as EA's, the throw goes on, and it is counted.

## Counters
| Slot | Meaning |
|---|---|
| 35210 | would: EA's prom branch threw (runtime switch off) |
| 35211 | uninstantiated prom callers tested instead of throwing |
| 35212 | prom selections run by the fix |
| 35213 | errors |

## Proof status
No verdict from the game yet (2026-12-22 load: the household had no teen, so no arm ran). Forced repro `promrelated-force`, queue `tools/harness/queues/force-promrelated-1222.json`: a teen in the active household (made by the step when there is none, removed at the end), a bare prom record if no prom exists, an uninstantiated outside teen with liking 50; then EA's `FindCallParticipants(-25, kAskToProm)`. Off: it throws, would 35210 up (BROKEN). On: no throw, 35211 up (FIXED). Errors 0.

## Overlap
- `phonecallrearm` (docs/573 §3) hooks `ConsiderGeneratingPhoneCall`, this fix hooks `FindCallParticipants`; they chain cleanly and both stay on.
- `datecallhours` (#1456) touches the date-call alarm only.
- A widely used gameplay core mod (simler90's Gameplay Core Mod) replaces `Phone.FindCallParticipants`: for the prom only teens call who suit each other's gender preference. The throw is in its body too. Our own draw left that condition out, so the wrong teens called. Since 2026-12-22 the draw asks EA's `CheckAutonomousGenderPreference` as well when that body is installed (`BodyOwner.cs`, docs/11900). Without the mod EA's rule stays: no such test. On any other body the fix is not installed.
- No code of a third-party mod is used.

Load of 2026-12-22: no verdict, the step threw `ArgumentException: parameters`. While the hook is in, reflection shows its signature, with an int in
place of EA's private enum. The step now passes the type that is asked for.
