# 8603. Performers and their crowd (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ShowCrowd.cs`, checks in `ShowCrowdChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `crowdsong` | on | 73090 / 73091 / 73092 | the crowd is happy when a singer sings the song it asked for |
| `crowdmime` | on | 73093 / 73094 / 73095 | the mime's human statue counts as that, not as the magician's box trick |
| `levitatemeter` | on | 73096 / 73097 / 73098 | levitating a volunteer counts for the crowd like every other trick |
| `heckleonce` | on | 73099 / 73100 / 73101 | a heckle stops counting when it is over, not at the end of the career |
| `singerguitar` | on | 73102 / 73103 / 73104 | a singer who is cut off gets the guitar back and leaves the stage kit |
| `singagramkids` | on | 73105 / 73106 / 73107 | children get the sing-a-gram gifts that are meant for children |
| `tipsjig` | on | 73108 / 73109 / 73110 | a performance that did not find its place leaves no invisible blocker |
| `showidle` | on | 73111 / 73112 / 73113 | a performer for whom no act was found is asked again |

73114-73119 are spare.

## crowdsong

- Cause: the crowd asks for a song, or for one with guitar, but the stage hears only of the parts of songs (intro, verse, chorus), which never match. Two kinds of song are missing in the comparison altogether.
- When: Somebody in the crowd asks for a rock song, the singer sings a rock song, and nothing happens. After half an hour the singer is marked down for not having listened. No request to a singer can ever be fulfilled.
- Fix: the first part of a song stands for the song: if its kind, or a song with guitar, is what the crowd asked for, EA's own reward follows. The two missing kinds are fulfilled by exactly that song. A song that is already running when the crowd asks for it does not count; it has to be sung again.

## crowdmime

- Cause: the mime's human statue tells the meter the name of the trick with the Box of Danger.
- When: The crowd asks a mime for the human statue, sees it, and still marks the mime down.
- Fix: the stage takes the report of a performance artist as the mime's statue.

## levitatemeter

- Cause: every trick on the stage moves the meter of the crowd, only this one never calls it.
- When: The hardest trick without a box gives nothing. A crowd that asks for it is never satisfied by an NPC magician, whatever happens.
- Fix: after the trick the meter gets EA's bonus or penalty for tricks (`kTrickBonus`, `kTrickPenalty`). Only during a show.
- Test: read in EA's code, not forced in game; there is no repro. `MagicianSocialTricks.Run` ends without the `PerformanceMeter.AddPerformanceProgress` that the other tricks call. Showing it needs the whole trick with a volunteer who takes part on the stage (routes and a social of two Sims); the forced runs did not bring that about, and calling only the last lines would prove nothing. The agent step `levitatemeter_force` stays for a try by hand.

## heckleonce

- Cause: a heckle sets two marks, one on the Sim and one on the career. The cooldown and the end of the show take down the one on the Sim; nothing ever takes down the other.
- When: One heckle, and every trick and song of this performer has 10 points more chance to fail for the rest of the career; EA's own text says "on next interaction". Since `hecklefailscale` made that bonus work for the Box of Danger, a magician who was heckled once also risks death more often for life.
- Fix: when the chance is asked for and the Sim is no longer heckled, the forgotten mark is taken down too. This also repairs old saves, at the next trick.

## singerguitar

- Cause: the song takes the guitar out of the inventory and gives it back only at its normal end; Cleanup does neither that nor leave the stage kit.
- When: A singer is reset in the middle of a song: the guitar is no longer in the inventory, and the stage kit stays in use.
- Fix: Cleanup calls EA's own `CleanupStageAndInstruments` when the song did not reach its end.

## singagramkids

- Cause: gifts for children are left out when the singer is a teen or older, which a singer always is; the listener was meant.
- When: The toys in the gift list are never given to anybody.
- Fix: for a child one gift is drawn from the whole list; if it is one for children, the child gets it, else EA draws among the others as before. Adults get what they got before.

## tipsjig

- Cause: the place for the performance is put into the world before the walk; when the walk fails, Perform for Tips and the mime's human statue forget it.
- When: Cancel the walk, or block it: an invisible object with a footprint stays on the spot, is saved, and Sims walk around it. Each failed try leaves one more.
- Fix: when the walk fails, the object is destroyed at once and the caller gets none. Callers that destroyed it themselves find nothing to do.

## showidle

- Cause: the next look for an act is planned only when the performer begins to idle; a look that finds nothing plans none.
- When: No fitting act is found, or the crowd asks for one the performer cannot do: the performer stands idle on the stage until the gig is over.
- Fix: when a look finds nothing and the performer still idles, the next look is planned after the time EA uses for the first one.

## Overlap

- `heckleonce` and `hecklefailscale` swap the same getter, `singerguitar` and other fixes the same Cleanup, `levitatemeter` and the volunteer fix the same Run. All of them call the original, so they stack in any order.
- `heckledstuck` repairs a stuck mark on the Sim; `heckleonce` follows that mark, so it needs no order either.
- docs/data/mod-method-diff.csv: simler90's core mod changes `ShowStage.ResetAudienceCanRequestTrickTimeoutAlarm`, `PerformanceTrick.Run` and `PerformerPerformForTips` (`Test`, `LoopHandler`). None of them is swapped here.

## Looked at and left alone

- An NPC singer who is asked for a song with guitar sings any song: NPCs own no guitar, so the request stays open. Low.
- `PerformanceMeter` makes one effect object for every Sim on the lot and uses it only for watchers. That is garbage at each trick, minutes apart; a fix would need a copy of EA's scoring method. Not worth it.
- `PushAutonomousShowInteraction` tries up to 101 random tricks, and the show loop asks for Sims on the stage in every step. Both are small and run only during a show. Not worth it.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. `levitatemeter` has none. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

A repro that needs a show stage and finds none gets it from its agent step: made by its key
(the buy catalogue does not list it), on the home lot, else on the first lot with room; undo removes it.
