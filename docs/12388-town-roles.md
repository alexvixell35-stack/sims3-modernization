# 12388: the people around the player are chosen with sense

Built 2026-12-23 from code, **not run in game**. Branch `fix/townroles1223`, `mods/ts3fixes/src/TownRoles.cs`. Four switches, all ON.
EA draws these people blindly. That is no fault, so **all four go beyond EA**. No shipped tuning value changes and nothing of ours is saved.
Counters are would / fixed / errors.

| Switch | Slots | EA | With the switch |
|---|---|---|---|
| `bossrank` | 119211-119213 | A new boss is any worker of the place who is not a co-worker yet. | Any of those who stand above the Sim, if there is one. If only co-workers do, one of them, and a new co-worker is added, as EA does it. Else as EA. |
| `datingfit` | 119214-119216 | 20 to 25 grown-ups of the town, shuffled. | The same number, drawn by weight from three times as many. Singles stand in front. |
| `welcomefit` | 119217-119219 | 2 or 3 neighbours within 150 m who are at home, shuffled. | The same number: friendly ones first, then the others, last grumpy ones, loners and those who dislike somebody in the family. |
| `occultreason` | 119220-119222 | Any resident who can become a vampire, werewolf, witch, fairy or mermaid. | First Supernatural Fans and whoever has a partner or friend of that kind, then the others, Supernatural Skeptics last. Same number. |

## How

- `bossrank`: `Career.ChooseBoss` first takes the former boss, if he still works there. The chosen colleague stands in that field while the
  installed body runs. A real former boss who still works there is kept, whatever his level. A boss who is there stays.
  EA promotes every boss to level 5 at least, so the odd case (boss below the Sim) needs a Sim of level 5 or more.
- `datingfit`: the installed `PopulateMatches` runs with three times the number, then the list is cut to EA's number. The score is EA's own
  where the two have one. Strangers have none yet: for them the middle of EA's random start, plus shared and opposed traits and the star
  sign with EA's values. No relationship is made: making one enters it with both Sims, and EA's calculation shows notices.
  A resident who is out of the world breaks EA's method off (EA fault, `datinglist` in docs/12001). It is asked again up to four times.
- `welcomefit`: `Prepare.Init` draws and sends off in one go. The number is drawn before it with EA's limits, both limits are set to it
  for that one call, and all neighbours not chosen count as busy meanwhile.
- `occultreason`: `StoryAction.SelectRandomSimDescription` is asked for the best group first, then for the next, then as EA asks. Only for the
  five "Increase ... Population" actions. EA leaves the played family out itself.

## Our numbers

- Three times as many Sims to choose from (`kTroDraw`).
- A taken Sim, and one who does not fit by gender preference, is four times less likely each (`kTroLess`).

## Not built: a skill with each promotion of a neighbour

EA does this already. `Career.SetLevel` calls `GiveCareerLevelSkills` for every Sim who is not played, and that raises each skill the new level
measures to the middle value of the level's own data (example: Charisma 1 at level 2, 2 at level 3). The promotion by story progression
goes through it. More would be above what the job asks.

## With simler90's core mod

It replaces `Career.ChooseBoss` and `Occupation.AddCoworker`: only the question whom it may hire from outside when the workplaces give nobody
(no pensioners with money, robots only with the right chip). That stays. It does none of the four things, so nothing stands down.
The other hooked methods are EA's with it too.

## Downsides

- The boss is less of a surprise. The dating list shows fewer affairs.
- A friendly neighbour comes to nearly every new house near him.
- Occults gather in circles of friends, because friends of one are turned first.
- `datingfit` lets EA decide for more Sims at once whether their profile lies. EA keeps that per Sim anyway, one entry each.

## Repros

Queue `townroles-1223`, off arm then on arm in one load. Off: `verdict: BROKEN`, on: `verdict: FIXED`, errors 0.

| Repro | What it does | Control | What it does not show |
|---|---|---|---|
| `bossrank-force` | One neighbour gets a new boss 40 times. | A former boss of low level comes back; the highest of all still gets a boss. | A played Sim's new job, the case with co-workers only. |
| `datingfit-force` | Ten fresh lists for a grown-up of the family. | Length 20 to 25, no new relationship, EA's limits unchanged. | The dialog, the effect of the score by itself. |
| `welcomefit-force` | 40 wagons with the whole town as neighbours, called back at once. | 2 or 3 visitors each, EA's limits unchanged. | The visit, dislike of the family, a street with nobody friendly. |
| `occultreason-force` | 60 choices for a new vampire, with one resident made a fan for the time. Nobody is turned. | Somebody is found every time, nobody from the played family. | The other four kinds, friends of one alone. |
