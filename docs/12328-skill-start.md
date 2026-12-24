# 12328 Orders that promise skill points but never start the skill (2026-12-23, decompiled, built, NOT RUN)

**Fault.** An order's shipped tuning can list skill points. EA's update (`InteractionInstance.BeginSkillUpdate`) does nothing for a skill the Sim does not have, except the influence skills. Most orders add the skill first; those below do not, or (whiteboard, sleep pod) add it after the updates began. The Sim gains nothing from the list and nothing says so.

**Fix** (`mods/ts3fixes/src/SkillStart.cs`): one hook on `BeginSkillUpdate`, acting only on the pairs of order and skill in its table (the order's class or its nearest base class in the table). It adds the skill with `AddElement` right before EA starts the gain, if `SkillManager.SimCanLearnSkill` allows it for the Sim's age and species. EA's rates; no number of our own.

| Switch | Counters (would / fixed / errors) | Orders | Default |
|---|---|---|---|
| `skillsport` | 117131-117133 | kick in a door, flying disc (both), collegiate sport, surfing: Athletic | ON |
| `skillcontest` | 117134-117136 | gardening competition: Gardening; trivia: Charisma, Logic, Writing | ON |
| `skillcampus` | 117137-117139 | radio station, presentation: Charisma; whiteboard: its main skill; group science lever: Science | ON |
| `skillfood` | 117140-117142 | futuristic bar: Future; ice cream maker: Cooking | ON |
| `skillopen` | 117143-117145 | aroma machine: Martial Arts; watching a show, also in a group or on a date: Future | OFF, EA's intent is open |
| `skillrepair` | 117146-117148 | repairing the futuristic sleep pod: Handiness | ON |

**Visible change.** After one such action a new skill stands in the panel; after a trivia competition up to three.

**Who.** Every Sim, not only the played family. Evidence: EA's own orders call `Actor.SkillManager.AddElement` with no test for the played family (read: podium, vanity table, chess, golf tee, sonic shower, College of Arts). Cost: one skill object per Sim and skill, saved with the Sim. Robots need the learning chip, EA's own rule in the same method. Children and dogs (a dog can be the second player of the flying disc) get nothing where the skill is not open to them.

**Cost per call.** One dictionary lookup by the order's type; no allocation and no reflection after the first order of a class. The hook goes in at `Fixes.Apply()`, before any order can run.

## Repair and upgrade orders (script over all classes, then the shipped tuning)

- Real: only the sleep pod's Repair (200 an hour). It begins its updates, then `StartRepair` adds Handiness. The first repair still gives the small share `StopRepair` pays, but not the hourly gain.
- The other Repair orders have the same order of steps, but their tuning lists Handiness with 0: EA pays through `StopRepair`. Nothing is lost.
- Not real: ElectroDanceSphere (repair and upgrades ask for Handiness first), all Tinker orders (Handiness 1), RoutineMachine and gas leak (skill first), servo bot repair (adds with the chip).

## Not touched

- The two deep-fried ice cream orders list Cooking 500 but only push another order and never begin updates of their own.
- The side skills of the whiteboard (`GrantSkill` names one skill per board).

## Repros

`<switch>-force`, queues `force-<switch>-1223`, agent command `<switch>_force` (ops setup, trigger, read, undo). One order per switch, two NPCs, the second one has the skill (control).

| Switch | Order in the repro |
|---|---|
| `skillsport` | kick in a door |
| `skillcontest` | gardening competition |
| `skillcampus` | whiteboard Solve Equation, then the skill is added as EA does |
| `skillfood` | futuristic bar, else ice cream maker |
| `skillopen` | aroma machine Meditate |
| `skillrepair` | sleep pod (SIMULATED: Store content, so without one in the world EA's class stands in without a body; the tuning of its orders comes with the game), then the skill is added as EA does |

SIMULATED: nobody plays the order. EA's `CreateInstance` makes it, then in one step EA's `BeginCommodityUpdates`, `Skill.UpdateSkill` for 30 minutes (our number, only the length of the test) and `EndCommodityUpdates` are called. The way there and the animation are not proven. The other orders of the table have no repro.

Why not the game's own update: `Autonomy.Update` pays all the minutes since the Sim's last update at once, at the gain of that moment, and an NPC nobody watches can go hours without one. A first run in the game (2026-12-24) gave the test Sim 2262 Future points that way (450 to 500 an hour in the shipped tuning, so about four and a half to five hours) and the control Sim nothing. This is EA's rule for every skill order and for Sims who had the skill before; the fix adds no points.
