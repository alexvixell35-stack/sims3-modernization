# 12404: friends talk more

Status 2026-12-25: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/FriendsTalk.cs`; `friendstalk` runs inside `SreMultHook` (`SocialRel.cs`, docs/2026). No tuning value changes.

| Switch | Kind | EA | Now |
|---|---|---|---|
| `friendstalk` | beyond EA | Party guests want to talk with a weight of at least 1.2. Friends on a community lot get only the relationship's weight (friend 0.8) and lose against one good object. | Friends and closer on the same community lot get the party weight too. |
| `talklonger` | beyond EA | After 2 to 4 socials the next social is weighed against all objects and all but always loses. Best friends stop like strangers. | Once per talk the count starts again. The chance is EA's relationship weight (friend 0.8, stranger 0.05). |
| `dislikeschildrenvisit` (docs/2026) | probable EA bug | The weight 0 for a strange child is overwritten at parties and on visits. | The 0 stays. Was built in docs/2026 and off; on from here. |
| `divaask` | contradictory EA data | "Request Compliment" is marked for free will and for orders only at once; the second wins. | The second mark is taken off the loaded data. |

## Rules

- `friendstalk`: Friend, Good Friend, Best Friend, BFF, Romantic Interest, Partner, Fiancee, Spouse, of the same home or not. Not enemies, exes, old friends. Both human, neither on service or in an active role, same community lot (not the world lot). A weight of 0 stays 0. A Sim with Inner Beauty keeps EA's fixed weight, as at parties.
- A played Sim as the target: yes, EA's score path is the same; not while the Sim has a player's order. A played Sim as the one who starts: `friendstalkhh`, OFF.
- `talklonger`: as today when any member has an order in the queue, works (service, role, job or school hours) or has a need in distress. Played Sims in the talk count like others while they have no order. In a group the warmest relationship of the Sim who thinks of leaving counts.
- `divaask` allows free will for NPCs, and for played Sims as far as the player's free will setting goes. Side effect of the mark: a player's Diva can now also order it towards a Sim in a role (bartender and so on).
- Our own number: the last 32 talks are remembered as already drawn.

## Who else works here

- `SocializeWithMultiplier`: one hook in main (`SreMultHook`); #1522, #1785 and #1870 do not replace it. The s17 patch (docs/data/ilpatch-convert.csv) rewrites only the household test inside the game's own body, with the same result; the hook runs whichever body is installed. EA's chair choice (`SittingOnChairMultiplier`) reads the same weight, so a seat beside a friend counts a little more too.
- Autonomy worker: the method is on none of the worker's lists (`AutShadow*Lists.cs`, docs/data/autonomy-allow.csv), so it only runs on the main thread.
- simler90's core changes neither of the two methods (docs/data/mod-method-diff.csv); the installed bodies run.
- Cost: the weight costs two field tests for everybody who is not a friend. No allocation for an NPC pair. `talklonger`: one small object per drawn talk.

## Limits

A Sim who was just created starts with Social near 100, and then the raised weight changes little. No needs are written. How much more friends talk in a running town is not measured.

## Proof

Queue `friendstalk-1225`: `friendstalk-force`, `talklonger-force`, `dislikeskids-force`, `divaask-force`. All simulated: prepared test Sims, EA's own method called directly.
