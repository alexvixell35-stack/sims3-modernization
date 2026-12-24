# 12313: a pet adoption visit to a family with no grown-up and every teen away

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/PetAdoptTeen.cs`, check `PetAdoptTeenChecks.cs`, repro steps
`mods/ts3agent/src/plugin/Handlers/ForcePetAdoptTeenHandlers.cs`. No tuning value changes. The hook is always installed and reads the switch per call.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `petadoptteen` | on | 116713 would (switch off) / 116714 fixed / 116715 errors / 116716 of the fixed ones: nobody at all could be named | the visit ends normally when EA's two draws for the one who receives the pet are both empty |

116717-116732 are spare.

## petadoptteen

- Cause: when the social worker delivers a pet, the pet joins the family first. Then EA draws who receives it: a human teen or older who is at home, otherwise a grown-up of the family who is away. With no grown-up in the family and every teen away, both lists are empty and the draw throws. Everything after it is lost: the arrival message, the payment, the worker's drive home.
- What the player sees: the pet is in the family, but nothing is said and the worker stays. The visit stays alive (EA's "pet is on the way" stays set while the visit lives, read in code, not run), so the next adoption may stay blocked.
- Very rare: it needs a family of teens (and children) only, with every teen out of the house at the moment the worker arrives.
- Fix: the hook sits on the step that delivers the pet. Only when both of EA's draws would be empty, a teen who is away takes the place of the grown-up who is away, and EA's own next step runs as always (EA's message, events, liking, the payment once, the drive home). Taking the away teen is our choice; EA takes an away grown-up the same way. With no teen who has a body either, the car or houseboat step is done without a receiver and then EA's own ending runs; EA's ending allows for that (no adoption events and no liking bonus, as in EA's own empty path). Every other delivery goes through EA's body unchanged.
- Not changed: what the game does with the worker after EA's error was read, not run.
- Child adoption sibling (the social worker for children): not changed here. It is covered by `emptypickendhh` (docs/929, PR 950); how that visit ends is handled there.

## Overlap

- `petadoptcaller` (docs/12288) hooks `IsAdultSimOnLot`, which this hook calls through `Bind`: different methods, any order. Another change to the same visit (#1923) may touch it too; method names not compared.
- simler90's core: no social-worker row in `docs/data/mod-method-diff.csv`.
- The fruit stand's daily alarm (`fvstandalarm`, docs/4901) is not part of this.

## Saves

Nothing of ours is saved and no static survives a load.

## Limits

- Not tested in game. Read only in code, not seen.
- Our own numbers (EA gives none): the repro gives the test family 10,000 starting funds and waits up to 300 s for the visit to end. The fee is whatever the service's cost is at run time (code default 50; the shipped value was not looked up).
- EA charges only the played family. The test family is not played, so for the one call that runs the hand-over the test child is the selected Sim, then the real one is put back. This is a test aid; the fix does not do it.
- The drive to the lot is left out of the repro: the worker is put on the lot and EA's next step is started as EA's waiting alarm would. The drive away at the end runs.

## Test

Repro `petadoptteen-force` (queue `force-petadoptteen-1223`), a family made for the test, everybody on another lot:
- case `teen`, switch off: `verdict: BROKEN` (an ArgumentException "The list is empty." in EA's step, nothing paid, the next adoption blocked); switch on: `verdict: FIXED` (no error, fixed +1, the fee paid once, one notice, the kitten in the family, the worker gone, the next adoption possible);
- case `nobody` (the teen has no body), switch on: `verdict: FIXED` and "nobody named" +1;
- case `grownup` (a young adult in the family), control: `verdict: CONTROL`, would and fixed stay 0.
Undo removes the kitten, worker, car, visit and the test family. Setup clears the notices of the test game.

`petadoptteen-force`, game run of 2026-12-24: the off arm showed EA's fault (would +1, "The list is empty" out of the draw in the hand-over step, no payment, no notice, the kitten
already in the family, the next adoption blocked), but the repro then waited 300 s for the worker to leave, which the fault itself prevents, so the arms with the fix never ran.
The off arm no longer waits for that. Only this one error out of the hand-over step counts as the fault. The arms with the fix leave out the drive away (SIMULATED): when EA's visit
has reached its last step, EA's own answer to a finished drive is called, and the next adoption must be possible.

Game run of 2026-12-24 (job r37-big01), case `teen`: off `BROKEN`; on: no error, fixed +1, one notice, the kitten in the family, EA's last step reached, the next adoption possible. The test did not call that FIXED, because it asked for a fee above 0 and the service costs 0 in the test game. It no longer asks for that, so the test does not show that a fee is paid; that EA's payment step runs again is read in code. Cases `nobody` and `grownup` have not run.
