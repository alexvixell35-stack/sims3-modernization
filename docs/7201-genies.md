# 7201. Genies in the family and the town (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/GenieFixes.cs`, checks in `GenieFixesChecks.cs`. A swap is installed,
with an original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless
marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `ensorcelhomekeep` | `kEnsorcelHomeKeep` | on | 61030 / 61031 / 61032 |
| `geniepanel` | `kGeniePanel` | on | 61033 / 61034 / 61035 |
| `geniecureskin` | `kGenieCureSkin` | on | 61036 / 61037 / 61038 |
| `genierunclamp` | `kGenieRunClamp` | on | 61039 / 61040 / 61041 |

61042-61059 are spare.

## ensorcelhomekeep

An ensorcelled Sim joins the genie's household for four hours. `BuffEnsorcelled.OnAddition` takes the Sim out with `Household.Remove(desc)`.
That call also ends a household that has nobody left: `HandleLastSimsDeath` gives up the home and destroys the object. The moodlet
keeps the reference, so afterwards the Sim is added to a household the game no longer lists: no home, no story progression.

Fix: during that one call the household is kept, as EA's own `RemoveSimKeepHousehold` does. The house stays theirs and empty for four hours.

When the spell ends and the household is gone all the same, the Sim gets a new household with a virtual home. That happens when the game is
saved and loaded during the spell: the load removes households without members (`Household.Cleanup`), so the house itself is still lost
then. Role and service Sims go to the service household, as before.

All 60 calls that take a Sim out of a household were read. This is the only one that gives the Sim back later.

## geniepanel

`HudModel.CurrentRelationships` leaves out a genie without a Sim object. That is meant for the genie in the lamp. A freed genie, or one from CAS,
vanished from the panel whenever she was not in the world. Now only a genie who still belongs to a lamp is hidden.

## geniecureskin

`OccultGenie` stores the human skin shade only when it paints the Sim blue itself. Genies from CAS, genie babies, and genies restored from the
library never get there, and a birthday loses the stored value. The cure then gives the lightest human skin.

- Nothing stored: the shade the Sim has now is kept.
- A birthday hands the stored shade on.
- Nothing stored and exactly EA's painted shade (0.68): EA's 0 stays. That can be the lightest human turned by an elixir, and the two cases look the same.

## genierunclamp

`SimWalkStyleRules.PostProcessWalkStyle` returns the genie's floating run at once. The fairy branch above it sets the style and goes on. So
genies alone ran in elevators, over routes too short to run, and with a cane. In those cases EA's own rules for a walking Sim are asked now.
Nothing else about genie movement changes.

## Not built

- "Ensorcel does nothing on a Sim that cannot marry": the only such Sims that reach the menu were brought back from the dead, and
  `resurrectmarryable` (docs/2037) fixes the cause.

## What "fixed" counts

`fixed` goes up only after the hook has read the changed state back. When it is not there, `errors` goes up instead. Read back: the emptied household still
exists, the new one has a home (when the world has a shell lot), the panel list has the genie, the outfit has the shade after the cure, the
walk style is no longer the genie's run. A spell that EA's `OnRemoval` leaves early counts nothing.

The first `geniecureskin_force` read the shade from the Sim's description. The cure changes the outfits only, so its off arm could never
read BROKEN. It now reads the outfit.

## Forced repros

| Repro | What it does | Off | On |
|---|---|---|---|
| `ensorcelhomekeep-force` | a Sim who lives alone is ensorcelled and released | home lost | same home |
| `geniepanel-force` | the panel list with a genie friend who is not in the world | missing | listed |
| `geniecureskin-force` | a genie added as a born one is cured | shade 0 | own shade |
| `genierunclamp-force` | the walk style of a run over 0.1 m | GenieRun | Walk |
