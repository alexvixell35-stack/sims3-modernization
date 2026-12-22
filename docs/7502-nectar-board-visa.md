# 7502. Nectar, the university job board and visa rewards (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/NectarFixes.cs`, checks in `NectarFixesChecks.cs`. A swap is installed,
with an original stub, only when its switch is on at load. No tuning value changes. All code and data claims are [verified, decompiled and
EA's tables] unless marked otherwise. All switches are on by default.

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `nectarmixtrip` | `kNectarMixTrip` | 64080 / 64081 / 64082 |
| `nectarpredict` | `kNectarPredict` | 64083 / 64084 / 64085 |
| `nectarmixbadge` | `kNectarMixBadge` | 64086 / 64087 / 64088 |
| `nectarcellar` | `kNectarCellar` | 64089 / 64090 / 64091 |
| `nectarmenufast` | `kNectarMenuFast` | 64092 / 64093 / 64094 |
| `uniboardtabs` | `kUniBoardTabs` | 64095 / 64096 / 64097 |
| `visarandom` | `kVisaRandom` | 64098 / 64099 / 64100 |

64101-64119 are spare.

## nectarmixtrip

On a world change `NectarSkill.ImportContent` reads the recorded mixes, but then asks whether the list of **Sims served** is empty. A nectar
maker whose nectar nobody has drunk yet loses every mix, and the Mix Master challenge starts again. Fix: the mixes are read once more and
set. Mixes lost on earlier trips cannot be brought back.

Every "read into X, then test Y" pair in the tree was scanned; this is the only wrong one.

## nectarpredict

The nectar maker takes the mean of three random draws around the median. The Mix Master's prediction takes only the first draw, on a
straight line from the lowest to the highest value. A simulation with EA's tuning gives the wrong word ("poor", "average", "good") for about
half of the mixes. Fix: when the two disagree, the prediction uses `CalculateHashMultiplier`, the nectar maker's own formula.


## nectarmixbadge

`MixMaster.IsNew` uses the flag of Nectar Master. Its own flag is saved and never read. Fix: its own flag. A Sim who has already looked at
the challenge sees its badge once more.

## nectarcellar

The lifetime wish for 80 bottles worth 10,000 is looked at only when a bottle is placed, although nectar gains value with age. Fix: once a
game day a Sim of the played household who has this wish and nectar in the basement gets the same event. No other wish or code listens to
it. EA's own test decides.

## nectarmenufast

The "place grapes for" menu goes through the whole inventory for each ingredient of each recipe. Fix: once per recipe, and counting stops at
the number needed. Same answers and the same tooltip. The saving is not measured yet.

## uniboardtabs

The university board has three tabs (dares, social groups, day jobs) and one list of five offers for all of them. Whoever looks at five
dares finds "no valid opportunities" on the other two until the next day. Fix: offers that were only looked at count for their own tab.
**The five jobs a day that can be taken from the board stay EA's limit for the whole board.** Until the five are used up EA's code runs
unchanged. The World Adventures board has one tab and is not affected.

## visarandom

Three Dream Pod rewards give visa points for a random country. The country is rolled when the data is loaded and stays the same until the
game is started again. Fix: it is rolled when the reward is given. The preview text of such a reward names no country; for a Sim with the
highest visa level in one of them it can still say "points" where coins follow, as before.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. For `nectarmenufast` "BROKEN" only says that EA's way ran. `nectarcellar` and
`uniboardtabs` have none: the first needs that wish and an old cellar, the second the university world and a player at the dialog.
