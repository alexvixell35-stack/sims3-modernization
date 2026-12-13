# 2017. Never-clouded control test (`clouded-control-sv`)

2026-12-13, branch `feature/clouded-control-1213`, from preview `31018a672`. Test only: no switch, no game change.

## Why

Clouding pages lots back in with catch-up for the time they were out. Nothing compared that catch-up with a lot that stayed loaded the whole time. Other lazy-load projects found drift exactly there: Kerbalism #1191 and Cataclysm DDA #73924.

## How

Run the same steps three times from the same new game (Sunset Valley, two loads, the second a born game):

| Arm | Clouding | During the sim day |
|---|---|---|
| A | off (`[Clouded] Born=0`) | every lot loads the EA way and stays loaded |
| B | on | born lots held out (`CloudedBornCheck("hold")`), then paged in (`unhold`) with catch-up |
| A2 | off | as A: the run-to-run noise floor |

Steps after the loads: hold, 1 sim day at ultra, unhold, wait until every born lot is in, 1 sim hour, pause, then `Fixes.CloudedControlDump("dump")`.

The dump writes, per lot (Sims left out):
- `clockstate: lot=0x.. objs= plants= growth=State:n,.. water=`
- `clockstate: lot=0x.. classes[i]=Class:n,..` (every class, 30 per line)
- `clockstate: lot=0x.. out=1` for a lot still clouded (not compared)

## Compare

`node tools/harness/clouded-control.ts A.log B.log A2.log`
- A B-vs-A difference on a lot counts only past the A-vs-A2 spread on that lot.
- Systematic = one class or plant growth state off in the same direction on 3 or more lots. That is catch-up drift, not autonomy noise.
- Self-check: `--self-check`.

Queue: `clouded-control-1213a` (arms A, B, A2).

## Limits

- One world, one sim day. Longer holds and other worlds come after a first clean result.
- NPC visits differ between arms (held lots get no visitors). The A2 spread and the same-direction rule keep most of that out; a class flagged systematic still needs a look before it is called a bug.
- Fields covered: class counts and plant growth/water. Spoil, dirt and fish-tank state are not read yet.
