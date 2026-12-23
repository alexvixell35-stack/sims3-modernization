# 12328 Orders that promise skill points but never start the skill (2026-12-23, decompiled, built, NOT RUN)

**Fault.** An order's shipped tuning can list skill points. EA's update (`InteractionInstance.BeginSkillUpdate`) does nothing for a skill the Sim does not have, except the influence skills. Most orders add the skill first; those below do not, or (whiteboard) add it after the updates began. The Sim gains nothing and nothing says so.

**Fix** (`mods/ts3fixes/src/SkillStart.cs`): one hook on `BeginSkillUpdate`, acting only on the pairs of order and skill in its table. It adds the skill with `AddElement` right before EA starts the gain, if `SkillManager.SimCanLearnSkill` allows it. EA's rates; no number of our own.

| Switch | Counters (would / fixed / errors) | Orders | Default |
|---|---|---|---|
| `skillsport` | 117131-117133 | kick in a door, flying disc (both), collegiate sport, surfing: Athletic | ON |
| `skillcontest` | 117134-117136 | gardening competition: Gardening; trivia: Charisma, Logic, Writing | ON |
| `skillcampus` | 117137-117139 | radio station, presentation: Charisma; whiteboard: its main skill; group science lever: Science | ON |
| `skillfood` | 117140-117142 | futuristic bar: Future; ice cream maker: Cooking | ON |
| `skillopen` | 117143-117145 | aroma machine: Martial Arts; watching a show: Future | OFF, EA's intent is open |

**Visible change.** After one such action a new skill stands in the panel; after a trivia competition up to three.

**Who.** Every Sim, not only the played family: EA's comparable orders (hacky sack, food synthesizer, podium) add the skill for all. Cost: one skill object per Sim and skill, saved with the Sim. Plumbots need the learning chip, EA's own rule. Children get nothing where the skill is not open to their age.

**Open.** No forced repro yet, not run in game. The first repair of some store objects has the same order fault and is not touched.
