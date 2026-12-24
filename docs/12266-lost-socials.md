# 12266: two socials that run without their own class, and two that stay out

**Status:** built 2026-12-23 from code and shipped data, NOT RUN in game. Source `mods/ts3fixes/src/LostSocials.cs`, checks
`LostSocialsChecks.cs`, repros `ForceLostSocialsHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `mindcontrolfx` | on | 115613 / 115614 / 115615 | Mind Control (Seasons) hands its two light effects to the animation |
| `theoryballoon` | on | 115616 / 115617 / 115618 | the listener to Postulate Theory (University) answers with the like or dislike balloon |

115619-115642 are spare.

## Cause of both

`SocialComponent` builds every social of the availability list as plain `SocialInteractionA`. For these two EA wrote an own class
(`AlienUtils.MindControl`, `ScienceSkill.PostulateTheory`), but nothing uses either `Singleton`, so the class is never made and what
it adds never happens.

## mindcontrolfx

- What is lost: `MindControl.StateMachineSetup` creates `ep8AlienMentalServant` and `ep8AlienMentalServantFail` and hands them to the
  animation as `alienMentalServantFx` and `alienMentalServantFailFx`.
- Checked in the shipped data: the graph `MentalServant` names both effect actors, and both effects exist.
- Fix: after `SocialInteractionA.SetupAnimationParameters`, the last step before the place where EA's class would do it, a Mind Control
  that is not of EA's class gets the same two effects under the same names. They are disposed in the social's `Cleanup`, as in EA's class.
- Not covered: a Mind Control from the saddle or while seated. Those orders have their own classes and EA's effect class would not run there either.

## theoryballoon

- What is lost: `InstanceData.OnFriendlyPostulation` and `OnInsultingPostulation` show the speaker's topic over the listener, with the
  like or dislike sign, only when the social is a `PostulateTheory`. The skill points below that test are given in any case.
- Checked in the shipped data: the graph `postulateTheory` has the states `friendly` and `insulting` the handlers wait for, and the
  social has a balloon entry (a random topic).
- Fix: while EA's handler runs, it is given a `PostulateTheory` that knows the topic of the balloon the speaker showed. Afterwards the
  real social is put back. The balloon itself is made by EA's code.
- A theory that is taken as awkward has no balloon in EA's code, and gets none here.

## Not built: "Mock ... Degree" (University)

`MakeFunOfDegree` is complete as a class, and `Sim` adds its three sisters but not this one. What is there: the action data, the
tuning, the menu text ("Mock ... Degree"), the speech balloon and the animation suite. What is missing: the text of the target's side. The action data names
`BeMadeFunOf`, and the shipped text table has no such entry under `Gameplay/Excel/Socializing/Action`, nor under six other prefixes that
were tried. The same look-up finds the sister's `BeComplimented`. The mocked Sim's queue would have no proper name for the social. The game has a text "Be Mocked" (`BeMocked`) that would fit; using it is a decision, not a repair of
EA's data, so nothing is built.

## Not built: sabotage at the roulette table (Store)

`BlackjackTable` adds `SabotageTable`, `RouletteTable` has the same class and does not add it.

| Piece | Blackjack | Roulette |
|---|---|---|
| Class, with the effect on the odds | yes | yes |
| Animation (`Hack`, `Electrocuted` in the graph) | yes | yes |
| Chance values (`kChanceOfFailedSabotage`, `kChanceOfShock`) | yes | yes |
| Tuning file of the order | `SabotageTable_BlackjackTable` | **missing** |
| Texts | come with the Store item, not checked | come with the Store item, not checked |

The order's own test asks only for the trait, not for an age; age limits and motive gains come from that file. These numbers would have to be invented or copied from the other
table. Roulette's missing file and missing `AddInteraction` fit together: the order was left out there.

## Repros

`mindcontrolfx-force`, `theoryballoon-force`, queues `force-<switch>-1223`. SIMULATED: the social is built as the menu builds it, with two NPCs as speaker
and listener, and never queued. One command calls EA's method with it and takes everything back, so nobody has to walk, stay or agree.

- `mindcontrolfx-force`: the social gets its animation, then `SocialInteractionA.SetupAnimationParameters` is called. Off: 0 of 2 light effects in the
  animation; on: 2 of 2. The animation is not started.
- `theoryballoon-force`: the social gets a speech balloon, then `InstanceData.OnFriendlyPostulation` and `OnInsultingPostulation` are called. Off: 0 of 2
  answers with the speaker's topic; on: 2 of 2 (the like and the dislike balloon). For each call the listener has a balloon manager of the test's own that only keeps what it is
  given. Run r41-big01 (2026-12-24) had one manager for both: off BROKEN (0 of 2), on 1 of 2 with fixed 2, because EA's `AddToQueue` drops a
  second balloon with the same picture until the manager's next update. A fault of the test: in the game a theory gets one answer.

The earlier form played the real social. It got a full off arm once (theory: BROKEN, with the balloon missing); the on arm showed the fix at work (fixed 1),
but the balloon was not seen, because EA shows none over a Sim far from the played household. Later runs failed because an NPC left or was gone.

A line that starts with "setup:" is no verdict. How the light looks is not measured; it needs a look at the screen.
