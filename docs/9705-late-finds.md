# 9705. Finds in the dumpster, the sports agent and the hospital (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LateFinds.cs`, checks in `LateFindsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `diveluck` | on | 84140 / 84141 / 84142 | traits and skills change what a Sim finds in the dumpster and in the college of arts |
| `agentearned` | on | 84143 / 84144 / 84145 | the wish "earn money as a sports agent" counts the pay of each day once |
| `advicewhy` | on | 84146 / 84147 / 84148 | medical advice is shown greyed out with the reason when money is short |

84149-84159 are spare.

## diveluck

- Cause: EA adds a tuned bonus for nine traits and three skills to two numbers, and then rolls with the plain values of the tuning. The college of arts has a copy of the same code.
- When: A Sim with high skills, who by the tuning should find good things more often, finds the same junk as anybody else.
- Fix: the numbers EA worked out are used for the two rolls, with EA's own steps after them. A Sim with one of the traits that EA gives a minus finds good things less often than today; that is what the tuning says.

## agentearned

- Cause: the career reports the total of the whole career every day, and the wish adds up what it hears.
- When: After ten days of 500 the wish has counted 27,500 instead of 5,000 and is done far too early.
- Fix: the total is set aside while EA ends the day, so the event carries the pay of that day; then the total is put back together.

## advicewhy

- Cause: the option of the hospital disappears when the family has too little money, while the other treatments say why.
- When: A pregnant Sim with 150 Simoleons finds no "get medical advice" and no hint.
- Fix: the test stays "no" and gets EA's reason "Your Sim cannot afford this".

## Overlap

- `hospitalexactcost` covers the prices of three other treatments, in other methods.
- The wait times of these buildings after leaving a game are `cooldownquit`.
- simler90's core mod replaces none of the methods swapped here.

## Looked at and left alone

Read and clean, or covered before: hospital, science lab, equestrian centre, observatory, the colleges, the administration centre, the rest of city hall, fortune teller, art appraiser, sports agent, game developer, bot arena, astronomer, science.
- The observatory says "nothing found" when only star dust was found: already fixed on main.
- The traits of the horse in competitions, frozen needs after one, and the wait after a psychic or game convention: already fixed.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
