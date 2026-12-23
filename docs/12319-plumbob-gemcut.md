# 12319: the plumbob when another Sim climbs into a rift or wormhole, the cut of a second Sim at a gem cutter

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/Hideouts1223.cs`, checks `Hideouts1223Checks.cs`,
repro steps `mods/ts3agent/src/plugin/Handlers/ForceHideoutsHandlers.cs` (agent commands `plumbobkeep_force`, `gemcutown_force`, each with the ops
setup, trigger, read, undo). No tuning value changes. Counters are would / fixed / errors. All hooks are always installed and read the switch per call.
The rules below were read in EA's code; none was seen in the game.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `plumbobkeep` | on | 116846 would / 116847 fixed / 116848 errors | the plumbob over the Sim you play stays where it is when another Sim climbs into a geyser rift or goes through the stasis chamber's wormhole |
| `gemcutown` | on | 116849 would / 116850 fixed / 116851 errors | every Sim at a gem cutter gets the cut that was picked for him |

Slots 116846-116875 are reserved for this doc (`registry-reservations.json`, `fixes-116846`); 116852-116875 are spare. `kCounterSlots` is 116876.

## plumbobkeep

- What the player sees: another Sim (a visitor, a family member you do not play) climbs into a geyser rift or enters the stasis chamber's wormhole, and the plumbob over the Sim you play disappears, or comes back over a Sim who is hidden himself.
- Cause: the game has one plumbob, and the calls that hide and show it do not say whose it is. EA's code at the fairy house, treehouse, resort tower, all-in-one bathroom, UFO, repairs as a fairy and the boat first asks whether the Sim who disappears is the active one. The geyser rift order and the two wormhole handlers (enter, exit) do not ask.
- Fix: a hide or show call that comes from one of these two places for a Sim who is not the active one does nothing, in both directions. The rift's calls are recognised by the exploring Sim's running order; the wormhole's by marks set only while the two handlers run (nothing outlives one call). The active Sim, and all calls when nobody is active, run EA's code.
- Counters: would = such a call seen while the switch is off (EA's code runs); fixed = such a call seen while it is on (left out); errors = something threw or a Sim could not be read, EA's code runs then.
- Left alone on purpose: easel, phone, cell phone and video camera hide the plumbob only while a picture is taken, and it has to be out of the picture whoever has it. A reset inside the rift needs no fix: EA's reset puts the active Sim's plumbob back.
- Downside: none known.

## gemcutown

- What the player sees: two Sims at two gem cutters, each chose a cut; the one who chose first gets the cut the other chose.
- Cause: the order that cuts the gem is created from one shared definition. The order that opens the picker writes the chosen cut and the gems into that shared object, and the cutting order reads the cut again after the walk and during the animation. A second choice meanwhile changes the first Sim's cut.
- Fix: right after the cut is chosen (the step before EA creates its cutting order, with no pause between), the shared definition is replaced by a new one, so each order has its own. Orders that already run keep the one they were created with. The shared field is marked read-only in EA's code; that is no obstacle in this game (its writer only refuses constants and the interpreter reads the static's memory at every use; the same is done by an existing fix in this repo). The new definition is read back the way EA's code reads it; not seen = error. If another mod has put its own definition there, nothing is replaced and nothing is counted.
- Counters: would = a cut was chosen while the switch is off (counted for every choice, also where no second Sim was involved); fixed = the same with the switch on, the definition was replaced; errors = something threw or the new definition was not seen.
- Downside: a cutting order of another mod in EA's place is left alone, and the bug stays for it.

## Test

Repros `plumbobkeep-force` (cases geyser rift and wormhole for another Sim: BROKEN off, FIXED on; the same two cases with the played Sim as CONTROL in both arms) and `gemcutown-force` (two Sims: BROKEN off, FIXED on; one Sim alone: CONTROL, in which would / fixed move by one because every choice is counted). Queues `force-plumbobkeep-1223`, `force-gemcutown-1223`. A line with `setup:` is no verdict; `verdict: VOID` (for example the first gem was cut before the second choice) is neither proof nor fault. Needs Baseline-BP-Spring with an active family, a house with free outdoor space near the entry point, a played Sim teen or older; plumbobkeep: Into the Future (rift), the wormhole cases also the store's stasis chamber; gemcutown: Supernatural. Object keys of the rift and cutter were read from the game's packages.

## What the tests leave out

- Wormhole: EA's two handlers are called directly for the test Sim, because the real order opens a map dialog. No walk, animation or trip.
- Gem cutting: EA's own cut picker is opened and answered with a chosen row. The cutting order is made as EA's code makes it, but put into the Sim's queue; EA runs it inside the order at the cutter. The walk of that order and the picker for the gem are left out. Two cutters, one per Sim; the first Sim starts about 8 m away (our number).
- Open until a run: that the test Sims reach the rift and the cutters, that free places are found, that the picker can be answered, and that the second choice comes in time. The rift lasts 10 sim minutes by EA's tuning (read from the packages), so the repro samples the plumbob at every tick.

## Limits

- Not tested in game. Run lengths in the inbox (about 30 and 20 minutes) are estimates.
- Our own numbers (EA gives none): the 8 m start distance of the first Sim at the cutters; the other waits and real-time limits of the repro steps are in the code and have not been tuned by a run.
- Other mods: a mod that puts its own cutting order in EA's place is left alone (gemcutown). Plumbob calls of other places are not touched.
- A load or trip during an order: our marks live only inside one handler call, so nothing survives; EA's behaviour stands.
