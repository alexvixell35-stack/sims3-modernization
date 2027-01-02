# 2330. Rain for PlantSims, enrolling after a trip, and professors (NRaas Hybrid and Traveler)

Code: `mods/ts3fixes/src/ModRain.cs`. Two switches, on by default, and an addition to `professorterm`. Nothing here does anything without the
mods.

## `plantrain`: rain does not water a PlantSim (Hybrid)

Hybrid takes over the water of mermaids and PlantSims in the rain. Every 2 game minutes its task adds water and then holds the need still until the next
turn. It sets the game's own rain water for PlantSims to 0.

- The line that adds the water stands in the branch for moderate rain. Light and heavy rain only show the arrows.
- For a PlantSim the need is still held when the next turn comes, and a held need takes nothing. So moderate rain gives 20 points once.
- A bath, shower or swim begun in the rain skips the task's turn before the need is let go. The need stays held, and the whole shower fills nothing. This
  also hits mermaids.

The fix lets a need go that the task itself held, before each turn, and adds the mod's own amounts (10 and 35) in light and heavy
rain. A need stops at its maximum. Who gets water is the mod's own answer: it shows the arrow only for a PlantSim under the open sky without an umbrella.

## `enrolaftertrip`: no university after a vacation (Traveler)

After a trip a Sim carries the moodlet of a past vacation. Traveler uses it to keep a Sim from the next vacation too soon. It asks the same question for the
university, where the game has no such rule, and greys the enrolment out. Another family member could still start it and take the same Sim along.
The fix asks the mod again without that one rule. Everything else that stops an enrolment still does, a transformed Sim included.

## `professorterm` with Traveler: the majors lose their professors

At the end of a term the game dismisses its professors together with the students, and nothing hires new ones. `professorterm` (docs/572) repairs that on the
game's method. Traveler ends a term with its own copy of the method, so the repair never ran for its players. The same rule now sits on the copy too.

## Test

`modrain-force`, Steam 1.67, Bridgeport, simler90's core and NRaas mods loaded, one start of the game. The weather is ordered; the PlantSim is put under the
open sky, and the mod's own task waters them.

| | off | on |
|---|---|---|
| a PlantSim 25 minutes in light rain, need at -60 (full is 100) | -62 | 58 |
| the same in moderate rain | -40 | 99 |
| the same in heavy rain | -62 | 100 |
| ordered to shower while standing in the rain, need at -60 | -60 | 100 |
| enrol with the moodlet of a past vacation | refused | allowed |
| another vacation with that moodlet (control) | refused | refused |
| the end of a term, a professor | loses the post | keeps it |
| the end of a term, a student (control) | leaves | leaves |

The end of a term is the call Traveler makes, with two townies in the home town.

Not run: a mermaid, a swim, a transformed Sim, the enrolment itself, EA 1.69.
