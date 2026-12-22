# 8502. Group science, whiteboards, study objects and samples (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ScienceFixes.cs`, checks in `ScienceFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `helpercolor` | on | 72060 / 72061 / 72062 | a helper called to the group science project charges the colour of the Sim who called |
| `boardpresent` | on | 72063 / 72064 / 72065 | a whiteboard whose presentation was cut off is free again |
| `studyitemback` | on | 72066 / 72067 / 72068 | a skeleton or a specimen put down from the pocket goes back there when the work does not begin or is reset |
| `melderphone` | on | 72069 / 72070 / 72071 | the smartphone of a reset Mind Melder worker is removed |
| `testsubjectgone` | on | 72072 / 72073 / 72074 | the researcher stops waiting for a test subject who is not coming |
| `samplestation` | on | 72075 / 72076 / 72077 | a sample is taken to a research station that works and is free |
| `samplenobody` | on | 72078 / 72079 / 72080 | a DNA sample of a Sim who no longer exists is not cloned |
| `studytestfast` | on | 72081 / 72082 / 72083 | the autonomy tests of whiteboard and brain machine ask the cheap questions first |

72084-72089 are spare.

## helpercolor

- Cause: EA stores the colour of the caller for the helper (ChargeColorOverride) and reads it for autonomous work only, but pushes the helper with isAutonomous false.
- When: Charge one colour and call for help: each helper adds the colour of his own piece, and the planned result turns into the white one.
- Fix: while the loop of such a helper runs, the action counts as the autonomous kind EA's loop looks for, so EA's own line picks the stored colour and the helper's rate. The flag is off again after each tick, so the order stays an order everywhere else.

## boardpresent

- Cause: GivePresentation sets the mark on the board and takes it off at its normal end only; no clean-up and no reset clears it, and it is saved.
- When: The presenter is reset or removed in the middle. From then on every use of the board is greyed out with "Object in use", and those who watch go on watching.
- Fix: when a board is asked whether it is in use, or a watcher looks at it, the mark is taken off if nobody is giving a presentation there and no lecture holds the board. Old marks in saves go the same way.

## studyitemback

- Cause: BoneUp, TestSkeletal and ScienceAnalyze put the item down first; when the line, the walk or the way back fails, or the Sim is reset, nobody takes it back (StudyBrain of the brain machine does).
- When: A student studies on campus with his own skeleton and his spot is blocked: the skeleton stays there and is lost at the end of the term.
- Fix: an item that came from the pocket and is still in the world after such an end goes back into the pocket, unless someone else is using it. For the skeleton the watchers and the owner are ended too, as at EA's normal end.

## melderphone

- Cause: the phone is a local variable of Run and is destroyed at the normal end only; the sibling PadTieNode keeps its laptop in a field and removes it in Cleanup.
- When: A Sim at the Mind Melder is reset: a phone floats at the machine for good.
- Fix: the clean-up looks for a phone in the world that this Sim is using and removes it, only when the work did not reach its normal end.

## testsubjectgone

- Cause: ObserveBase waits up to 500 sim-minutes for the subject to get ready; the subject has an action of his own that is not linked.
- When: Cancel the test subject or let his walk fail: the researcher stands at the machine for up to eight hours.
- Fix: when the subject has no action at the machine any more and has not finished, the wait ends and the researcher is free. As long as the subject has the action in his queue, the researcher waits as before.

## samplestation

- Cause: ResearchSample and CloneFromSample make a list of the stations that work, test that it is not empty, and then take the first of all stations.
- When: With two stations on the lot, a broken or busy first one is used, or the action ends there, while the second stands idle.
- Fix: the first station that works and is free is taken; if all are busy, the first that works. A sample used at a station itself stays there.

## samplenobody

- Cause: DnaSampleSubject.Subject is looked up by id, and every outcome reads it unchecked after two hours of work.
- When: The Sim has been removed from the town since the sample was taken: the experiment ends in a script error and the sample is gone. EA calls such a sample invalid and deletes it at the next load.
- Fix: the action ends at once, as EA ends it without a station, and the sample stays in the pocket.

## studytestfast

- Cause: GivePresentation.Test builds two lists of all Sims on the lot, with greetings and relationships, before it looks whether there is a drawing; the three Observe tests of the brain machine run one loop over the lot inside another when no Sim fits.
- When: Every Sim who looks for something to do near an empty board pays for it. The answer is the same.
- Fix: in autonomy the drawing, or the question whether any Sim fits, comes first. Menus go through EA's code unchanged and show the same greyed-out reasons.

## Overlap

- simler90's core mod changes `AnatomySkeleton+BoneUp.Run` and `TestSkeletal.Run` (docs/data/mod-method-diff.csv). `studyitemback` swaps their `RunFromInventory` and `Cleanup`, so both work together. The other methods are not in that table.
- Tiny UI Fix changes the two sample pickers of the research station, not touched here.
- The lecture code of docs/8501 marks boards through `SetInUseInLecture`; `boardpresent` asks the lecture before it frees one.

## Looked at and left alone

- Free-will work at the group project charges nothing. EA passes the colour "None" and `AddCharge` has no case for it, so this may be meant: random colours would spoil the result the player plans, and a station filled by passing students would gather a crowd until someone pulls the lever. Left alone. For the same reason `ScienceActivationGatheringSituation` stays: it runs only while a full station waits for its lever, with at most 14 Sims.
- `BrainEnhancement.Run` gives its two skill levels when something other than the player ends the half hour. The test sits in the middle of `Run`; it cannot be changed without rewriting the method. Rare.
- `PersonalityProgramming` does not release its outfit helper after a shock: a small object left to the garbage collector, nothing to see.
- "The clone picker offers human samples with a full household": wrong lead. `ShowSingleSampleSelectionDialog` filters them (`CanAddSpeciesToHousehold`).
- The same station choice sits in `GameObject.ScienceExperiment<T>.RunFromInventory` (insects, herbs, plants, seeds). It is a method of a generic class, which our hook tool does not swap. Started from the station itself, these are right.
- Samples of one kind share a stack, and the clone menu judges a stack by its first sample, so a pumpkin sample on top hides the others. Splitting the stack by hand helps; not worth a hook.
- `ScienceComponent.UseMoodlet_SimEnteredArea` reads the timeout of the wrong column; in EA's data all rows use the default there, so nothing happens.
- Video camera: read to the end, clean.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
