# 12409: neighbours' children join after-school clubs

Status 2026-12-25: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/NpcClubs.cs`. NPCs only; the played household is never touched.

| Switch | Kind | EA | Now |
|---|---|---|---|
| `npcclubs` | beyond EA | `AfterschoolActivity.AddNewActivity` is only called from the player's menus (computer, school), so no neighbour's child is ever in a club. | An NPC pupil joins the one club that suits him, as a real member of EA's own class. None suits: no club. |

## Which club

- Teens: a club suits when EA lets the pupil learn one of its skills faster for a trait (`SkillManager.GetSkillGainModifier`). Examples: Artistic, Brooding, Savvy Sculptor, Virtuoso, Handy, Charismatic, Athletic, Perceptive, Genius, Photographer's Eye.
- Three clubs teach skills without such a trait, so other terms of EA decide:
  - Study club: Workaholic and Bookworm, the traits that do homework faster.
  - Scouts: Angler and Loves the Outdoors, the traits EA's tuning for fishing calls. Scouts learn fishing.
  - Ballet: Athletic, the trait EA's tuning for the ballet barre calls.
- Several suit: the one whose skill he knows best, then a fixed order per Sim.
- EA's own conditions hold (`MeetsCommonAfterschoolActivityRequirements`): not in boarding school, a school building in town, no clash with a job, not just before the birthday.

Our own numbers: one club per pupil (EA allows teens several), and each pupil looks on one fixed weekday, so joining spreads over a school week.

## What EA does from there

`GoToSchoolInRabbitHole` handles members without asking whether they are played: they stay on club days, learn the skills, get on better with classmates in the building and go home at the end. Recital and audition are only offered to played Sims.

- A club that meets makes EA keep some other NPC pupils too, by its own coin flip. So more children leave school later than before.
- The end: the club belongs to EA's School object. A child who becomes a teen gets a new one, and leaving school drops it. A neighbour ages without a body, so EA's trophy for club members is not given to him.
- Art club: EA makes a picture at each new Painting level, but `Inventory.AddInternal` destroys such an object at once when the owner is an NPC. Nothing piles up, so no limit of ours is needed.
- Study club: uses the pupil's one homework object, which EA gives to every pupil anyway.

## Save

Only EA's own data: one `AfterschoolActivity` per member on his School, plus skill points. Nothing of ours is stored. With the switch off, or without the mod, nobody new joins; members stay members until they become teens or leave school. That is the same state a played child has whose household is no longer played. If such a pupil is played later, he can leave the club in EA's menus.

## Other fixes

- #1802 (`schoolstaylate` and others) repairs the school's flag for "a club meets today" and hooks other methods. No shared code. With clubs in town the flag is set by real members.
- #1814 (homework by magic) and #1325 (refused visit) touch other methods.
- #2109 (`npcgrades`) counts at `School.FinishWorking`, this one works at `School.StartWorking`. Homework done in the study club can raise the grade there, as EA rates it.
- simler90's core replaces none of the methods used here.

## Dropped: `npcplaydates`

Two neighbours' children going home together after school. Read in EA's code:

- `School.SimToBringOver` and `SimToVisit` are only cleared by `School.StartWorking`, the next time the pupil begins a school day. After a Friday that is Monday.
- While either is set, `AfterExitingRabbitHole` does not send an NPC home. The travel comes from the carpool of the active household only, so two NPCs would stay at the school.
- EA's rule for late guests is part of `VisitSituation`. It begins when the guest arrives at the house, so a guest who does not arrive has no end.

A safe version needs its own travel for both children, its own clearing and its own watch for a failed trip. That is neither EA's way nor small.

## Tests

Queue `npcclubs-1225`:

- `npcclubs-force`, off and on. SIMULATED: our step at the start of a school day for one NPC pupil, as he is and with a fitting trait. Controls: as he is he joins nothing, a second day adds no second club, a played Sim stays untouched.
- `npcclubs-save`, alone and last: join, save, load, compare, then one real school day.

Not covered: the pupil's weekday, a birthday, the town after weeks.
