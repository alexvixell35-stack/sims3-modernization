# 12224. After a death: rescued Sims, second losses (2026-12-23)

Status: built from code, NOT RUN in game. Sources in `mods/ts3fixes/src`: `SavedSimKeep.cs`, `SecondGrief.cs`, `KinMourn.cs`, `HeirRoyalties.cs`, each with its `*Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Strengths, lengths and conditions are EA's own, read from the shipped values (Mourning -50 for a person, -40 for a pet, kPercentLevelRehired 0.5, kMinLikingAddMourning 101, kRoyaltyLength 6).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `savedsimkeep` | on | 114200 / 114201 / 114202 | a Sim won back from Death at chess or by a pet keeps spouse, job, school, pension and band, as with a Death Flower |
| `secondgrief` | on | 114203 / 114204 / 114205 | a second death counts fully after the first is mourned, and a pet's death does not replace grief for a person |
| `witnessgrief` | on | 120450 / 120451 / 120452 | who loved the dead and cannot get through to the body grieves where he stands |
| `widowgrave` | on | 120453 / 120454 / 120455 | a widowed Sim or partner visits the grave by himself, as a friend does |
| `kinmourn` | off | 114206 / 114207 / 114208 | parents, children, siblings and the spouse of a dead Sim mourn when they live in another household |
| `heirroyalties` | off | 114209 / 114210 / 114211 | the household a writer died in gets the weekly royalties that are left |


## savedsimkeep

- Cause: Death ends marriage, job, school, pension and band membership before the chess match or the pet's try, and the return gives back life, age and household only. The Death Flower and the Unlucky trait bring a Sim back before that step, so those Sims keep everything. EA's own way to take the old job again does not restore it: the shipped kPercentLevelRehired is 0.5, so a Sim of level 8 starts at 4, with no performance and none of the raises.
- When: A friend wins the chess match against Death, or a pet growls Death away. The rescued Sim is divorced and out of work a minute later.
- Fix: what a death takes away is noted at the start of EA's step and put back when the Sim returns by the interaction that Death itself queues (chess or pet). The partner comes back only when alive and when neither of the two has a new partner; somebody who has remarried stays as he is. The wedding anniversary, the family tree and the relationship return with it. The job is taken up at its old place by EA's own call, then the noted level, performance, raises, days off and hiring date are written back. Jobs by experience are taken up the way EA does after a load, because the rehire would hand out the level's rewards again. School, homework, pension and band follow. Ambrosia, the genie and the time machine stay as they are: days have passed there. A note lives one game day (no match lasts longer) and is not saved: a game saved and loaded in the middle of the match gives EA's result.

## secondgrief

- Cause: Mourning is one moodlet per Sim. When a second death adds it again, EA keeps the old value unless the new one is milder, and then it drops the old one. Grief that was halved at the grave and by consoling stays halved and both ways of relief stay used up, only the time and the name are new. A cat (-40) deletes the grief for a grandmother (-50). Heart Broken has the same rule and the same two marks.
- When: Two Sims of a family die within two days, or a pet dies in the days after a person.
- Fix: after EA has added the moodlet for another dead Sim, the stronger of the two values and the later end apply. The grief is for the last person who died, and mourning and consoling help again. A pet's death while a person is mourned makes the grief stronger when it is, but the grief stays with the person. The same dead Sim seen twice (as a bystander, then as family) stays as EA has it. Heart Broken follows the same rule. Both places where EA adds the moodlet at a death are covered: the family's, and the bystander's reaction.

## witnessgrief

- Cause: `Sim.DeathReaction.Run` first walks to a ring of 2 to 6 m round the body, in the same room. When that walk fails it ends, before the event `kSawSimDie` and before the moodlet. `FinalizeSimDeathRelationships` covers lovers and the household only, so for a best friend or a relative from another household this reaction is the only source of grief, and EA's broadcaster calls a Sim only once.
- When: a best friend from next door stands in a crowded or tiny room when a Sim dies. He gives up on the way and feels nothing. The same friend with free floor in front of him mourns.
- Fix: when EA's reaction ended without its walk, a human who would get Mourning or Heart Broken turns to the body and does the rest of EA's reaction on the spot. Only in the same room, only while the body lies there, and not when the player or another action called him off.
- Test: `witnessgrief-force`, simulated (nobody dies, the walk counts as failed). NOT RUN yet.

## widowgrave

- Cause: `Urnstone.Mourn.Definition.Test` lets a Sim go to the grave by free will for 72 hours when the relationship is friendly or romantic. The death itself has just ended the couple (`FinalizeSimDeathRelationships`), and EA's relationship table says `IsFriendly` false for `Ex` and `ExSpouse` (printed in the game on 2026-12-26).
- When: a Sim dies; the friends come to the grave, the widowed Sim never does unless ordered.
- Fix: who has Mourning or Heart Broken for this very Sim may go too, within EA's 72 hours. Holograms of the future keep EA's answer.
- Test: `widowgrave-force`, simulated: EA's own death step, grave and test with a made-up dead Sim. NOT RUN yet.

## kinmourn

- Cause: At a death EA gives grief to romantic partners, to the household, and to anybody above a liking of kMinLikingAddMourning. The shipped value is 101 and liking ends at 100, so friends are switched off on purpose, and relatives who live elsewhere are switched off with them.
- When: A mother dies; her daughter, who has moved out, feels nothing, unless she happens to stand by.
- Fix: after EA's step, parents, children, brothers and sisters (half ones too) and the spouse get EA's own moodlet with EA's strength, when they are in town, child or older, and don't grieve for this Sim already. Friends stay as EA tuned it. Relatives at home who are passed over because story progression took the dead Sim out of the household first are covered too. With `secondgrief` on, this grief is merged with an older one in the same way.

## heirroyalties

- Cause: The weekly royalty alarm returns when the writer has no Sim, before it pays or counts. It is saved with the game and rings on every week for nothing.
- When: A writer dies with books that still pay: up to 6 weekly payments a book (kRoyaltyLength) reach nobody, without a message.
- Fix: when the writer is dead and no longer lives in a household, the household he died in gets the payment. It is read from his gravestone, where EA notes and saves it, so nothing new is saved. EA's count goes on (6 payments in all) and the alarm ends with the last one. The active household sees EA's own message with the writer's name. A living writer without a Sim, at boarding school or on a trip, stays as he is: his payments wait. A ghost who lives with a family is paid by EA. When the household is gone, or the grave, nobody is paid. In a save with writers who died earlier, their payments start again.

## Overlap

- simler90's core mod replaces `FinalizeSimDeathRelationships`. None of the fixes touches that method; `savedsimkeep`, `secondgrief` and `kinmourn` read the state before and after `FinalizeSimDeath`, so they work with his body too. His body already lets blood relatives in other households mourn, so with his core `kinmourn` finds nobody left to help: its repro needs the load without his core.
- `simbotwater` hooks `FinalizeSimDeath` as well, for the traits only; the hooks chain. `lifestage` hooks `GhostToSim`; `savedsimkeep` hooks the callback above it.
- `revivemarry-1218` makes a revived Sim marriageable again, `petsavechess` and `ghostlife` let the rescue itself succeed; this one gives back what the death took. Merge in any order.
- `buffrefreshfold-1222` changes `Buff.OnReAddition` itself; `secondgrief` compares before and after, whatever that method did.

## Looked at and left alone

- What the dead Sim carried goes to a relative at the death and stays there. Open.
- A student at university is dropped by the death and is not enrolled again. A player's daycare or active job starts again without the children or tasks of that day.
- A mummy's curse makes a dead Sim evil; a Sim won back from it stays so. Open.
- Travel: a Sim who died abroad is mourned at the return by another call of `FinalizeSimDeathRelationships` (GameStates), which `secondgrief` does not cover. Open.
- `heirroyalties`: a Sim killed off by story progression is taken out of his household before his grave is made, and a grave that a ghost hunter or a display case makes anew has no household on it. EA notes none there, so nobody is paid.
- `kinmourn`: relatives who have no relationship with the dead Sim (never met) stay as they are, as do pets. In-laws, grandparents, cousins and an ex don't count as close.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

Save (2026-12-26): while EA's death and bystander methods wait, the hooks of `secondgrief` hold only a `SaveHold` number and `kinmourn` no enumerator, so a save made meanwhile can write them. After a load in between EA's own grief stays.
