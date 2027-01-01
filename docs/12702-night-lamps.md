# 12702. The dark hours of winter, the lamps of a bowling lane, and machines that look broken (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2419a). Source `mods/ts3fixes/src/NightLamps.cs` (checks: `NightLampsChecks.cs`). No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `darkisnight` | on | 123060-123062: game minutes that were dark but not night (off) / counted as night (on) / errors |
| `bowlinglamps` | on | 123070-123073: lamps that lost their colour (off) / kept it (on) / errors / lamps kept purple for a second lane |
| `brokenfx` | on | 123080-123082: wrong effect left (off) / put right (on) / errors |

## darkisnight

Seasons moves the drawn sunrise and sunset: in winter by 2 and -2.5 hours, in fall and spring by 1 and -1.25, in summer not at all. By the reading of the code only the sky knows: the offsets go to the drawing side, `World.GetSunriseTime` and `GetSunsetTime` keep giving the fixed hours of the world, and `SimClock.IsNightTime` asks those. On a winter day the sun goes down at 15:30, and until 18:00 a vampire outdoors still heats up, smokes and can collapse.

That the two world hours stay fixed is not proven yet: they come from native code, and docs/4603 and docs/6401 were written in the belief that Seasons moves them. If it did, this fix would count the offset twice. So the test reads them first, before and after the season has sent winter hours to the engine, and stops with UNEXPECTED when they moved.

`IsNightTime` now also says yes while the sky is dark by the season's own numbers, which already hold the slow change between two seasons. It only ever adds night, so nobody gets more sun than before. It is worked out once per game minute. In a world without seasons nothing changes.

### Who asks, and what changes

| Reader of `IsNightTime` | Now, in the dark winter hours |
|---|---|
| Vampire outdoors (`SimUpdate`): heating up, sparkling | Neither begins, and what has begun ends |
| Suntan and sunburn of everybody in swimwear or naked (`SimUpdate` hands the same answer to `SimTemperature`) | Neither begins |
| Vampire's own choice of things outdoors (`Autonomy`), visits to community lots (`Lot`) | As at night |
| Umbrella | Not opened against a sun that is down |
| Plant Sim's Photosynthesize | Not offered |
| Werewolf's Howl at the Moon, Watch the Stars, the fairy's talk about the moonless night, Check for Monsters | Offered |
| Streaking, guard dogs and cats, mushrooms that grow at night | As at night |
| Full moon kisses, babies, ghosts and wishes | Count from dusk to dawn of the drawn sky |
| Vampire's Think About Me | Offered. Each Sim can be asked once, ever, so no alarm is involved |
| The vigor of a vampire after sleep (`Sim`) | No change: it also asks for the powers of the night, which come and go by alarm |
| **Left at the fixed hours:** setting up a vampire, a fairy or a werewolf, taking the vampire's bonus out of a saved Sim, the vampire's Read Mind, the painting that changes at night, `fullmoonresume` | No change. Each begins something, or takes one look, that a once-a-day alarm or event at the fixed hour ends. In a dark morning that alarm has already rung, and the state would last until the next day. For Read Mind it is the list of the minds read tonight: a mind read in the dark morning would be refused the whole next night |

Drinking and hunting never ask whether it is night.

Readers of `GetSunriseTime` and `GetSunsetTime` are not touched: the alarms of vampires, werewolves, the moon, zombies, car lights, hot tubs, half pipes, tree houses, rabbit holes, resort towers and shells, solar panels, the daylight lamp, hidden rooms, skinny dipping, and the job board on a trip. So full-moon zombies and the change to a werewolf still begin at the fixed sunset, and a vampire's night powers too. Curfew and the lamps that switch themselves have their own hours and never asked.

Our own fixes that ask:

| Fix | Now, in the dark winter hours |
|---|---|
| The autonomy and mushroom ones | Follow the sky, as the game's code they stand in for |
| `NightTown.cs` (vampires who stay out late) | A vampire may be out |
| `StrollAlone.cs` (strolls with a small child) | No stroll is begun |
| `VampSun.cs` (a vampire's umbrella in fog) | Not opened |
| `PoolWarm.cs` (umbrellas under a sky without sun or rain) | Count it as night |
| `MoonPets.cs` (the dog's fright at the full moon) | Counts from dusk to dawn of the drawn sky |
| `VampSkill.cs` (the skill bonus of the night: export, return from a trip, end of Too Much Sun) | **Left at the fixed hours**, by its own test on its own branch. Otherwise the bonus would be given in the dark afternoon and again by the alarm at the fixed sunset, and be taken back once |
| `moonbuffsunrise` | Uses the fixed sunrise, which still fits the setup of a fairy |

Most of these are in pull requests that are still open.

## bowlinglamps

`BowlingLane.SetCosmic` paints every lamp of the room purple, and white when cosmic bowling ends. The colour the lamp had is overwritten. It paints white also when the lane was not cosmic: at every load, reset or sale of a lane. At an arcade all lanes go cosmic at 21:00 and back at 3:00 by alarm, also those without the upgrade, so there the colours are lost every night.

Now only what is drawn turns purple. The lamp's own colour stays in the game's own field, so nothing has to be remembered: a save made during cosmic bowling holds the right colour, also without this mod. When it ends, the lamp is painted in its own colour again. A lane that was not cosmic leaves the lamps alone, and while another lane in the room is cosmic they stay purple. A colour the player picks meanwhile shows at once and stays.

A save made before this fix while a lane was cosmic has purple as the lamps' own colour. They turn white when it ends, as before. One more case cannot be told from that one: a lamp the player painted purple himself, in any save made while a lane was cosmic. After the load it turns white once. Without a load in between it stays purple. Which lanes went on since the load is forgotten when the town is left, so another save of the same town is never mixed up with it.

## brokenfx

Both machines have the plain `RepairableComponent`, which does not know their broken effect. Only their own repair action stops it, so a repair by an alien, a Plumbot or a spell leaves it on. A spell that breaks them does not start it. A load makes new effects and does not start them; the one from the save runs on with nothing pointing to it.

Now the effect starts when the component breaks and stops when it is repaired, however that happens. When the game makes the effects anew, after a load or a reset, the old one is taken away and the new one started if the machine is broken. One case is left: the game's own repair action stops the effect also when the repair was broken off. The machine is then still broken and looks whole until the next load (the karaoke machine also after a reset). That is not mended here but by `repairsmoke` (docs/12292), in a pull request of its own. The two do not meet: a finished repair has already cleared "broken" when the effect is stopped here.

## Test

`darkisnight-force`, `bowlinglamps-force`, `brokenfx-force`. The first gives every season winter's numbers, lets the season's own update send them, and checks that the world's hours did not move. Then it asks at four hours and puts the clock and the numbers back. No real save and load is made.

## Result (2027-01-01, run solo-2419a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Off | On |
|---|---|---|
| `darkisnight` | In a dark winter afternoon and morning it is not night, and a vampire is in the sun | It is night and the vampire isn't in the sun. Noon stays day, late evening stays night |
| `bowlinglamps` | Lamps in blue, a custom colour and the default all end up white; a save made meanwhile holds purple | All three get their own colour back, and the save holds it |
| `brokenfx` | Broken by a spell: no effect. After an alien's repair: the effect stays. Loaded while broken: none | The effect is there while the machine is broken, also after loading, and gone after the repair. Karaoke machine and dance sphere alike |

The run also showed what was only read from code before: in winter the world still gives the same hours (6 to 18) while the sky is light from 8 to 15:30. The fixed hours for the daily alarms and Read Mind stay as they were.

Forced: winter hours were set by the test and the game's own steps were called. No whole winter day, no evening of cosmic bowling and no real save and load were played. Not seen in a natural run.
