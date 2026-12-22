# 3501. A career transfer offer can be accepted and then do nothing (careertransfergate, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `careertransfergate` (tuning `kCareerTransferGate`), default ON:
no offer that EA's own transfer code then refuses. Source `mods/ts3fixes/src/CareerTransferGate.cs`, check
`Fixes.CareerTransferGateCheck run|result` (`CareerTransferGateChecks.cs`). Counters 34608-34611 (34612-34615 spare).

## What EA's code does

- [verified, decompiled `RunEvent` of `Military.TransferFromMilitary`, `LawEnforcement.TransferFromLawEnforcement`,
  `Science.TransferToMilitaryCareer`, `Science.TransferToMedicalCareer`, `Business.TransferToPoliticalCareer`] the card
  rolls `GetNewCareerLevel` (current level -1 .. +1; Business clamps to 1..10), looks the level up in *any* branch of
  the target career, shows the Yes/No dialog naming that job, and on Yes calls `DoTransfer`.
- [verified, decompiled `Career.EventTransferToDifferentCareer.DoTransfer`] `DoTransfer` moves the Sim only if
  `CanSimTransferToThisOccupation(level, BranchName)` holds (BranchName is "Base" in all five) and, when the Sim once
  quit the target career, `QuitCareers[target].HighestLevelAchieved >= level`. Otherwise it does nothing, with no
  message.
- [verified, Careers table] Law Enforcement's Base branch has levels 1-5; 6-10 are SpecialAgent and ForensicAnalyst.
  `MilitaryCareer_LawEnforcementTransfer` runs at Military levels 4-6 (weight 0.3125), so rolls of 6 and 7 offer a job
  the player can never get: 1 roll in 3 at level 5, 2 in 3 at level 6. Every other target career is Base-only, so there
  only the quit-career test bites (a Sim who once quit that career at a lower level).

## Fix

Each of the five classes gets two swaps, installed only when the switch is on at load:
- `RunEvent` sets a context (the career being run) and runs EA's body.
- The class's own `GetNewCareerLevel` override runs EA's roll. Inside that context, a rolled level that some branch
  shows but `DoTransfer` would refuse (same two tests, same data) becomes -1, a level no branch has. EA's `RunEvent` then
  finds nothing and shows nothing: the card is skipped for the day, as EA already does for a roll of 0.

Valid rolls, the dialog text, `Display` and `DoTransfer` are EA's own; no tuning changes. `DoTransfer` is not hooked:
NRaas Careers' OmniCareer transfer calls it, and its `CareerTransfer` event overrides `GetNewCareerLevel` and `RunEvent`
itself, so it is untouched. It applies to every Sim (only a dialog that leads nowhere is dropped).

With the runtime switch off after load, a refused roll is only counted (would).

## Counters

| slot | meaning |
|---|---|
| 34608 | would: a refused roll offered (runtime switch off) |
| 34609 | card skipped |
| 34610 | of those, refused by the branch test (the rest by the quit-career test) |
| 34611 | errors |

## Forced repro

`careertransfergate-force`, queue `tools/harness/queues/force-careertransfergate-1222.json`, agent step
`careertransfergate_force` (`ForceCareerTransferGateHandlers.cs`). The step builds a detached Science career object at
level 5 owned by the active Sim (its real job is untouched) and puts a bare `QuitCareers[Medical]` entry with highest
level 1, so every roll of Science's `TransferToMedicalCareer` (4..6) is shown by EA and refused by `DoTransfer`. It runs
EA's real event's `RunEvent` as a script task; `auto_dialog {accept: true}` answers a shown offer with Yes.

- off arm: `verdict: BROKEN`, the offer was shown and accepted, no transfer set up, would 34608 up.
- on arm: `verdict: FIXED`, no offer, skipped 34609 up.
- errors 34611 stay 0. The Law Enforcement branch case is covered by the check rows (`run`).

## Not built (lead B1)

Pacing repeated transfer offers after a No (a 7-day lockout) would add a new pacing value to EA's tuned event weights;
left out.

## Overlap

No other ts3fixes switch swaps these methods. simler90's core does not patch them. NRaas: see above.
