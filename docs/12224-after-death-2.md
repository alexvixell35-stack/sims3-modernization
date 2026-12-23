# 12224. After a death: rescued Sims, second losses (2026-12-23)

Status: built from code, NOT RUN in game. Sources in `mods/ts3fixes/src`: `SavedSimKeep.cs`, `SecondGrief.cs`, each with its `*Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Strengths, lengths and conditions are EA's own, read from the shipped values (Mourning -50 for a person, -40 for a pet, kPercentLevelRehired 0.5).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `savedsimkeep` | on | 114200 / 114201 / 114202 | a Sim won back from Death at chess or by a pet keeps spouse, job, school, pension and band, as with a Death Flower |
| `secondgrief` | on | 114203 / 114204 / 114205 | a second death counts fully after the first is mourned, and a pet's death does not replace grief for a person |


## savedsimkeep

- Cause: Death ends marriage, job, school, pension and band membership before the chess match or the pet's try, and the return gives back life, age and household only. The Death Flower and the Unlucky trait bring a Sim back before that step, so those Sims keep everything. EA's own way to take the old job again does not restore it: the shipped kPercentLevelRehired is 0.5, so a Sim of level 8 starts at 4, with no performance and none of the raises.
- When: A friend wins the chess match against Death, or a pet growls Death away. The rescued Sim is divorced and out of work a minute later.
- Fix: what a death takes away is noted at the start of EA's step and put back when the Sim returns by the interaction that Death itself queues (chess or pet). The partner comes back only when alive and when neither of the two has a new partner; somebody who has remarried stays as he is. The wedding anniversary, the family tree and the relationship return with it. The job is taken up at its old place by EA's own call, then the noted level, performance, raises, days off and hiring date are written back. Jobs by experience are taken up the way EA does after a load, because the rehire would hand out the level's rewards again. School, homework, pension and band follow. Ambrosia, the genie and the time machine stay as they are: days have passed there. A note lives one game day (no match lasts longer) and is not saved: a game saved and loaded in the middle of the match gives EA's result.

## secondgrief

- Cause: Mourning is one moodlet per Sim. When a second death adds it again, EA keeps the old value unless the new one is milder, and then it drops the old one. Grief that was halved at the grave and by consoling stays halved and both ways of relief stay used up, only the time and the name are new. A cat (-40) deletes the grief for a grandmother (-50). Heart Broken has the same rule and the same two marks.
- When: Two Sims of a family die within two days, or a pet dies in the days after a person.
- Fix: after EA has added the moodlet for another dead Sim, the stronger of the two values and the later end apply. The grief is for the last person who died, and mourning and consoling help again. A pet's death while a person is mourned makes the grief stronger when it is, but the grief stays with the person. The same dead Sim seen twice (as a bystander, then as family) stays as EA has it. Heart Broken follows the same rule. Both places where EA adds the moodlet at a death are covered: the family's, and the bystander's reaction.

## Overlap

- simler90's core mod replaces `FinalizeSimDeathRelationships`. Neither fix touches that method; both read the state before and after `FinalizeSimDeath`, so they work with his body too.
- `simbotwater` hooks `FinalizeSimDeath` as well, for the traits only; the hooks chain. `lifestage` hooks `GhostToSim`; `savedsimkeep` hooks the callback above it.
- `revivemarry-1218` makes a revived Sim marriageable again, `petsavechess` and `ghostlife` let the rescue itself succeed; this one gives back what the death took. Merge in any order.
- `buffrefreshfold-1222` changes `Buff.OnReAddition` itself; `secondgrief` compares before and after, whatever that method did.

## Looked at and left alone

- What the dead Sim carried goes to a relative at the death and stays there. Open.
- A student at university is dropped by the death and is not enrolled again. A player's daycare or active job starts again without the children or tasks of that day.
- A mummy's curse makes a dead Sim evil; a Sim won back from it stays so. Open.
- Travel: a Sim who died abroad is mourned at the return by another call of `FinalizeSimDeathRelationships` (GameStates), which `secondgrief` does not cover. Open.
- `kinmourn` and `heirroyalties` (wishes, not bugs) are not in this branch.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
