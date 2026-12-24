# 12341. Counters on a Sim that EA takes more often than it gives back (2026-12-23)

Status: built from code, NOT RUN in game. All switches ON by default, read per call. Code: `mods/ts3fixes/src/PairsReturn.cs`.

EA counts walk style requests (`SimRoutingComponent.mWalkStyleRequests`) and "autonomy off" (`Autonomy.mAutonomyDisabledCount`) on the Sim. Both are saved, both stop at 0, and neither a load nor a reset clears them. They end with the Sim's body (a trip makes a new one).

| Switch | Counters would / fixed / errors | Hook |
|---|---|---|
| `candyrun` | 117671-117673 | `BuffSugarHigh.OnRemoval` |
| `walkerwalk` | 117674-117676 | `WalkerClassic.InWalkerPosture.OnExitPosture`, a look after each load |
| `stagedeathautonomy` | 117677-117679 | `Sim.Kill(DeathType, GameObject, bool)` |
| `gnomegrabwalk`, `snoopleak` | 7440-7442, 7443-7446 | docs/986, only the default changes: now ON |

## candyrun

- Shipped tuning: Sugar High from piece 3 (`kNumPiecesForSugarHigh`), tooth ache after piece 6. The code defaults 5 and 10 are not used.
- EA asks for "run" at piece 3 and at every later one, and gives back one at the end. 4 pieces leave 1 request, 6 pieces leave 3: the Sim runs everywhere.
- After 1 or 2 pieces EA asks for nothing and still gives one back: somebody else's request (a fire, for example) goes.
- Fix: at the end exactly the number asked for goes: pieces - 3 + 1, or 0 below 3. The piece count is saved with the moodlet, so nothing of ours is in the save.
- Old save, Sugar High running: right at its end. Old save, Sugar High over: the leftover stays. "Run" is also asked for directly on a Sim by fires and others, so an old leftover cannot be proven.
- Without the mod afterwards: EA's behaviour, nothing worse.
- A mod that changes the threshold during a Sugar High makes that one count wrong.

## walkerwalk

- `PutCarriedChildInWalker.Run` asks for "walk" on the toddler, the class never gives it back. A request switches off EA's own choice of jogging and running, so the Sim walks slowly until he gets a new body.
- Fix: every way out of the walker (taken out, reset, sold) ends its posture once; there one request goes back.
- Callers checked by script over all decompiled game code, Store included: the walker is the only place that asks for a literal "walk" directly on a Sim. Orders and situations keep their own list. Two orders pass on a style they are given (`GoHome`, `GoToVirtualHome`) and never give it back; such a leftover has no owner either. One NRaas order (Career, assassination) asks directly.
- Old saves: one Sim minute after a load, then every Sim hour while somebody is busy, 48 looks at most (both numbers are ours). For a Sim who stands with an empty queue and no running order, the requests on no list of any order or situation go. The steps inside a situation (EA keeps them outside its list of situations) are asked too.
- Why more than one look: orders are saved, so a played Sim is mostly busy right after a load and would be missed at every load. When nobody waits any more, the looks end.
- Pregnancy, old age, moodlets and occult states ask for other styles than "walk" or choose one without asking. A Sim carried, wading or in any other posture is not standing and is left alone. EA's count stops at 0.
- Save made in the walker: the walker's request counts as owned and goes when the toddler leaves.
- If the toddler is reset in the short wait between sitting down and EA's request, the request comes late; the look after the next load takes it.
- Without the mod afterwards: healed Sims stay healed, new ones get the bug again.

## stagedeathautonomy

- A failed Box of Danger trick on stage switches autonomy off, the show then calls `Kill`, whose order switches it off again. The Reaper's rescue switches it on once. The Sim never does anything by himself again.
- Fix: when `Kill` accepts a Sim who is no ghost but already carries Human Statue or Watery Grave, may not be talked to and has autonomy off, one goes back. EA's death order then takes its own. An ordinary death gets its style inside that order, after `Kill`, and is not touched.
- Save during the show: fixed, the state is EA's own and saved. Save between the death and the rescue, or after it, from before the fix: stays, because nothing tells the extra count from another lock.
- Without the mod afterwards: a Sim already killed with the fix is right, EA's one give-back is enough.
- The way out after `Kill` does not matter: rescued, dead for good or the order reset, EA gives back one lock, its own.
- Not covered: `Kill` refuses (pregnant, for example), then EA's stage lock stays; and a show cut short after the trick, where `Kill` never comes (docs/973 `showstagerelease`).
- #1432 and #1656 name `Sim.Kill` too. All three hook it through the same `Patch`, which chains, and each calls the body before it once; read, not tested in a merged build.

## gnomegrabwalk, snoopleak

Built earlier (docs/986), off by default, never run. The only reason they were off is that they had never run in game; no fault is known, and both were read again against EA's code for this change. They cover both leads (walk style after a reset, the firefighter, the snooping walk), so nothing new was built. Both have a forced repro now. `snoopleak` also removes EA's lost "snoop finished" alarm. An order running during a save loses its note of the counts; a reset after the load then leaves the style.

## Tests

- Queue `pairs1223`: `candyrun-force`, `walkerwalk-force`, `stagedeathautonomy-force`, `gnomegrabwalk-force`, `snoopleak-force`. Queue `walkerwalk-saveload-1223` alone: one real save and load.
- `walkerwalk`: no pack holds the walker. EA's class stands on the body of a toy xylophone, and the posture is set by the test on a grown-up.
- `stagedeathautonomy`: EA's `Kill` runs, the death order is taken away; its count and the Reaper's are done by hand.
- `gnomegrabwalk`: SIMULATED. EA's `StartSneaking` and `Cleanup` are called on a real order; nobody walks.
- `gnomegrabwalk`: the reset case only, on the same stand-in body; not the firefighter.
- `snoopleak`: EA's order runs on a resident without EA's test for an open opportunity. Control: a short snoop ends by itself, nothing is left. Then a reset in the middle: off leaves one sneak request and one alarm, on none; somebody else's sneak request stays.
