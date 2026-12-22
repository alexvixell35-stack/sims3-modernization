# 7902. Bands, party games, hot tubs and dance floors (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PlayFixes.cs`, checks in `PlayFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `serenadepiano` | on | 67100 / 67101 / 67102 | a serenade at a piano or keyboard plays its music and ends |
| `jamownkeep` | on | 67103 / 67104 / 67105 | a jam guest does not destroy or carry off an instrument of the house |
| `bandgone` | on | 67106 / 67107 / 67108 | a band member who left town for good gives the place in the band free |
| `resetusers` | on | 67109 / 67110 / 67111 | after a reset of a shuffleboard or a gift pile its users can use it again |
| `gamespectator` | on | 67112 / 67113 / 67114 | watchers of shuffleboard and gnubb no longer count as beaten opponents |
| `pausedbuffreset` | on | 67115 / 67116 / 67117 | a moodlet that the bubble bar or the hot tub paused runs on after a reset |
| `arcadefreehome` | on | 67118 / 67119 / 67120 | a household without money can play its own arcade machines |
| `dancefloornear` | on | 67121 / 67122 / 67123 | the dance floor right next to the music is taken first, as EA wrote |
| `dancemusiconce` | on | 67124 / 67125 / 67126 | dancers on one floor share one search for music per sim-minute |
| `bubblewatchend` | on | 67127 / 67128 / 67129 | Sims stop watching a bubble bar when nobody uses it |
| `lightsafterreset` | on | 67130 / 67131 / 67132 | hot tubs and half pipes keep switching their lights at dusk and dawn after a reset |
| `foosballstuck` | on | 67133 / 67134 / 67135 | a foosball table forgets Sims that never arrived |
| `kegstandself` | on | 67136 / 67137 / 67138 | a Sim does not pick itself as the helper for a keg stand |
| `kegstandreset` | on | 67139 / 67140 / 67141 | a keg is free again when a Sim is reset in a keg stand |

67142-67149 are spare.

## serenadepiano

- Cause: BandInstrument.Serenade.SoundControl reads the amp of a jig without a null test, and Piano.RouteBeforePlaying gives no jig.
- When: The other five playing interactions test the jig first. Without the sound there is no broadcast and no end-of-song signal, so the serenade has no natural end. With simler90 core loaded the result is NOBUG.
- Fix: for the length of EA's sound event the serenade gets a jig without an amp, so EA's own code plays the song. It stands aside when EA's class has a jig, and the interaction has none before and after.

## jamownkeep

- Cause: BandInstrumentSituation.JoinJammingSession sets its two flags on the first try and never clears them.
- When: With nothing free the guest gets a temporary instrument. The next try, five minutes later, takes a free one of the room first, and the flags then hit that one. The temporary one stays with the guest.
- Fix: the flags are set fresh in every try. When another instrument is taken, the lent one is destroyed, and only that one. When the lent one is taken again, the flags stay.

## bandgone

- Cause: RockBandInfo keeps the ids of its members, and only a death, a quit or a kick takes one out.
- When: A member who moved away or was deleted cannot be clicked on. A band of four stays full, a band of two never breaks up.
- Fix: ids without any record are dropped with EA's `RemoveBandMember` when the band is asked for its members or whether it is full. A Sim with only EA's short record is dropped in its own home world, never during a trip.

## resetusers

- Cause: Shuffleboard.DoReset and GiftPile.DoReset do not call the base method, and Shuffleboard.Quit takes only a Sim with a team off the list.
- When: Join refuses everybody who is on the list and allows four. After one reset the others are locked out, later everybody.
- Fix: the users go back to the list of Sims to reset and the use list is cleared, as in the base method. `Quit` always takes the Sim off.

## gamespectator

- Cause: SendGameEvents loops over everybody who targets the table; a Sim without a team is not the winning team.
- When: The winner gets a "beat a Sim" event for each watcher. Dartboard uses its list of players.
- Fix: the watchers are off the reference list for the length of EA's loop, which does not wait.

## pausedbuffreset

- Cause: BubbleBar.BlowBubbles and HotTubBase.GetOut let the moodlet run on only at the end of Run.
- When: A reset skips that line. HotTubPosture.OnExitPosture does it for three other moodlets.
- Fix: the clean-up lets the moodlet run on. A change of seat in the hot tub is left alone.

## arcadefreehome

- Cause: ArcadeMachineBase and CocktailTableArcadeMachine test the price always and charge it only away from home.
- When: The menu entry says "free" on a residential lot. MechanicalBull asks first whether there is a price.
- Fix: on a residential lot a refusal for want of money is turned round. The table machine is then asked again for its other tests with the price in hand; nothing is charged.

## dancefloornear

- Cause: DanceFloor.GetDanceFloorsNearObject compares two distances and drops the result.
- When: The next line decides by the number of dancers. A full floor at the stereo loses to an empty one far away.
- Fix: the same rules in EA's order: near floors first by distance, then the number of dancers, then distance.

## dancemusiconce

- Cause: DanceFloor.Dance asks GetCanDanceOnFloor per dancer and tick, and that builds the list of all objects of the room.
- When: Only a yes is kept. A dance starts as before; when the music stops, dancers may go on for up to a sim-minute.
- Fix: the answer of a floor is kept for one sim-minute when there is music for both kinds of dance.

## bubblewatchend

- Cause: BubbleBar.Watch.Loop never looks at the bar.
- When: The menu needs a user, and the watchers of darts and arcade games end with the game. A watch the player ordered goes on.
- Fix: an autonomous watch ends when no Sim uses the bar.

## lightsafterreset

- Cause: DoReset removes both light alarms and only OnCreation sets them.
- When: A reset happens each time a Sim is reset in the tub. The alarms are of the persistent kind and are lost in the save too.
- Fix: the two alarms are put aside while EA resets the object. Objects that have lost them in a save get the same alarms again at load.

## foosballstuck

- Cause: FoosballTable.NumSimsRoutingToTable and SwitchTeamIsInProgress are taken back only at the end of the walk.
- When: A reset on the way skips that. Both are saved. While they are set nobody changes sides, so two players stay on one side.
- Fix: when the last player leaves, the flag is cleared and the count goes down to the Sims that have a running game order.

## kegstandself

- Cause: JuiceKeg.GetSims returns the actor too, and KegStand.ConfigureInteraction draws from it.
- When: The helper then waits for itself, and the stand fails after the walk.
- Fix: another Sim from EA's list is drawn. With nobody else there EA's menu test refuses the stand already.

## kegstandreset

- Cause: JuiceKeg.KegStand clears mIsKegStandActive only at the end of its loop.
- When: Watchers cheer until the flag goes. Only a reset of the keg itself clears it.
- Fix: the clean-up of a stand that had begun clears the mark.

## Overlap

- simler90's core mod (version 242) replaces `Serenade.SoundControl` and mends the same fault. With that mod installed nothing changes for the player: our hook stacks on it and its repro reads NOBUG. It also replaces `JuiceKeg.KegStand.Run`, `HelpWithKegStand.Run` and `PourJuice.Run`; the two keg fixes hook other methods.
- `bubblingspringsreset` (on master) covers the third class with a `DoReset` that does not call the base.
- `bandjam`, `foosballteams`, `bubblebarstop`, `hottubseats` and the pinned teams of `deadrefs` hook other methods of these classes.
- `docs/data/ilpatch-convert.csv` lists the light alarms (`o2-hottub-*`, `o2-halfpipe-*`) as converted, but no switch had them.

## Looked at and left alone

- The gig booking (`GigOpportunity`, the two "bring the band" orders) reads well. Its clean-up clears one alarm field twice, without effect.
- Other moodlets that are paused in a `Run` without a clean-up (Bathtub, Sink, ShowStage, Jetpack, Stroller, MartialArts, jogging, CatToy, HoloComputer, three store objects) were found by script and not read one by one.
- A free replay won at an arcade machine away from home is still refused to a household without money.

## Repros

`jamownkeep`, `dancefloornear` and `dancemusiconce` have none (exempt in `fix-repro-check.ts`, with the reasons): only their counters in
normal play can show them. `resetusers-force` covers `Quit`, not the reset itself. The others:
`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
