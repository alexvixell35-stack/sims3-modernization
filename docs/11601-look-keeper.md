# 11601. Clothes, skin and names of a Sim (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LookKeeper.cs`, checks in `LookKeeperChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

`occulttan` and `giface` change what is seen. The repro of `occulttan` can only read the state, because the game has no question for the skin that is shown: it needs a look at the screen as well.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `careeroutfitflag` | on | 103030 / 103031 / 103032 | trying on a uniform deletes only uniforms tried on before, never a work outfit the player made |
| `surgeryoutfit` | on | 103033 / 103034 / 103035 | plastic surgery also works in a coat, in work clothes or in a costume |
| `occulttan` | on | 103036 / 103037 / 103038 | vampires, werewolves, genies and aliens show a tan, a sunburn or frostbite while playing, not only after a load |
| `giface` | on | 103039 / 103040 / 103041 | the martial arts suit gets the new face, hair and skin after Create-a-Sim |
| `blankname` | on | 103042 / 103043 / 103044 | a first name, last name or family name of blanks only is no name |

103045-103059 are spare.

## careeroutfitflag

- Cause: the mark "the player made this work outfit" is one static value for all outfits of all Sims (`SimOutfit.mCareerUserFlag`), and false after every start of the game.
- When: "Put on uniform" at a dresser, a graduation, the fairy house or a school uniform: every work outfit after the first is deleted. If one was edited in Create-a-Sim before, the opposite: no tried uniform is ever removed and each one goes into the save.
- Fix: the uniforms put on through EA's method are remembered per Sim, in memory. EA's own deletion is held back for that one call, and only the remembered ones that are not worn are removed. After a load nothing is remembered, so an outfit from before counts as the player's and stays; at most one tried uniform per Sim is left over from an older session.

## surgeryoutfit

- Cause: the hospital knows five kinds of clothes. For any other it shows the text of the cheat "Edit Sim in CAS" and gives up. The cheat itself knows coats since Seasons, the hospital does not.
- When: In winter, or straight after work: the Sim goes in, waits, gets an odd window and the money back.
- Fix: for clothes the hospital does not know, EA's own steps run with the everyday outfit. `CASLogic.LoadSim` does the same for a Sim in a costume. A new face and body go to all outfits anyway. In the five known kinds EA's method runs unchanged.

## occulttan

- Cause: the colour is faded in, and right after it the skin of the occult is set, whatever the colour is. Only one of the two can be active. EA wanted the tan: aliens have seven colour tables of their own, a load shows it, and a tanned vampire is left alone there.
- When: Every tan, sunburn, frostbite and spray tan of these Sims: the moodlet comes, the skin does not change. And when a tan is taken away at once, an alien, werewolf or genie looks like an ordinary Sim.
- Fix: when the fade is over and a colour is asked for, EA's own way after a load (`SetSkinColoration` without a fade) sets it again. When the colour is taken away at once, the skin of the werewolf, genie or alien comes back, as EA does it for the vampire.

## giface

- Cause: Create-a-Sim gives a new face or hair to eight kinds of outfits, and the martial arts suit is not one of them.
- When: After a mirror, a haircut or surgery, a Sim who trains has his old face and hair back until he changes again.
- Fix: before the Sim changes into the suit, its face, skin and hair are compared with the everyday outfit, once per new everyday outfit. If they differ, every suit is made again with EA's `ApplyUniformToOutfit`, as at a birthday, with the old suit as the uniform: clothes and jewellery stay as they are, also if the player changed them. A new suit that does not have the same clothes is thrown away and nothing changes.

## blankname

- Cause: the method that takes the blanks out throws its four results away and gives back the name as it was.
- When: Create-a-Sim: only blanks typed as a name are accepted.
- Fix: the four results are used. The callers only ask whether something is left; the name itself is not changed.

## Overlap

- simler90's core mod changes `CASLogic.PropagatePhysicalProperties` (it leaves the first work outfit of some careers alone). This is why `giface` hooks the change into the suit and not that method. The hooked methods are not changed by that mod.
- `fix/uniterm1222` calls `Sim.CreateAndAddTempOutfit` for the graduation; it goes through this hook like EA's calls.

## Looked at and left alone

- `AuxCareer`, `ChildImagination` and `Special` outfits are missing from the same list of Create-a-Sim. They are costumes and uniforms that are made again when they are used, or not traced: left.
- Vampire and werewolf cures set "no skin" and forget an alien's one; with `occulttan` the next tan or cure of a tan sets it right.
- A botched operation is drawn before the clothes are looked at (shipped chance 0.4 cheap, 0.1 expensive); that is EA's order and stays.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
