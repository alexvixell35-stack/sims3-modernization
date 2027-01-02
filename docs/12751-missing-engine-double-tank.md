# 12751. A missing fire engine, a doubled aquarium and a wish that comes too early (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-21a). Source `mods/ts3fixes/src/TankEngineWish.cs`, check `TankEngineWishChecks.cs`. No tuning file changes, nothing new in a save. Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `enginegone` | on | 124880-124882: jobs left with a missing engine noted (off) / engine forgotten first (on) / errors |
| `tankonce` | on | 124890-124893: tanks unpacked with a double set (off) / with one set (on) / errors / tanks of a save put right (on) |
| `barebackwish` | on | 124900-124902: wishes shown too early (off) / held back (on) / errors |

## What happens

**The fire engine is gone.** A firefighter who answers an emergency in the family's own fire engine keeps its number in `mEmergencyVehicleGuid`. Only an engine of the town clears it on its return. When the family's engine is sold, or packed in a move and so gets a new number, the old one points to nothing. `ActiveFireFighter.LeaveJobNow` first takes the job away, then asks the engine whether it belongs to the town, without asking whether there is one. That throws. A new job is never given, because `CareerManager.AcquireOccupation` has not come to it yet. Quitting stops halfway too. The death of a Sim calls the same step (`Urnstone.FinalizeSimDeath`), and what follows there can be left out; who catches the error was not traced. simler90's core has the missing question, so players with it do not have this bug.

**The aquarium counts twice.** `FishTank.OnCreation` sets three repeating timers (dirt, fish that die of hunger, fish that die of dirt), `OnStartup` starts the sound and the bubbles. Packing makes a new tank and then runs `ImportContent`, which starts all of it again and forgets the first set. The timers are saved with the game and go along to the new lot. The tank gets dirty twice as fast, and two fish die where one should. That is the lasting fault.

The first sound and the first bubbles are doubled only for a while: nothing refers to them any more, so the game stops them when it next cleans up its memory (`Sound` and `VisualEffect` do that in their finalizers), and no save holds them.

Siblings: a script went through all 430 classes with an `ImportContent` for steps that set timers, sounds or effects and also run when the thing is made. Of these only the digital aquarium (Late Night) starts something twice: its bubbles. It has no such timers, so its second effect lasts only until the game cleans up its memory, probably before the tank is placed. The same switch takes it away at once, which is tidying and not a fix a player will see. The others ask first, stop first or remove the old one (the trash pile and the toy box have fixes of their own). The music box makes its figurine twice. That is the subject of another open fix, `musicboxkept`, and not touched here.

**The wish to ride bareback.** `HaveABarebackRideableHorseCheckFunction` asks, for a wish that names a horse, whether it is a unicorn or the Sim may ride bareback (Riding 5). For a wish that names none it asks only for a grown horse in the family. The shipped wish tree has it without a name. So a Sim with Riding 1 to 4 is offered it, and the game saddles the horse every time.

The memory "rode a horse bareback" asks the same function after such a ride, always without a name. A beginner on a borrowed unicorn gets it although the only horse at home is a plain one, and that is right.

## The fix

- `enginegone`: before the job is left, the number of an engine that no longer exists is cleared. An engine that is there is handled as before. `ownenginedone` (another open fix) clears the number when the Sim next needs a car. Both work in either order.
- `tankonce`: before the unpacking starts its set, the first set is taken away: the timers, and at once also the sound and bubbles that would end by themselves later. When a town loads, each aquarium keeps one timer of each kind, the one it knows. Timers are told apart by the method they call.
- `barebackwish`: the wish without a name asks the same as the one with a name. If the answer is no, it stays hidden, as the game does it. A promised wish is never touched, and the memory of a ride gets the game's own answer.

Not covered: a Sim who has already lost a job this way. Fish that have died. A wish of this kind that is on offer but not promised goes away when the game next looks at the wishes on display (every two hours); counters 124900 and 124901 count these looks too.

## Test

`enginegone-force`, `tankonce-force` and `barebackwish-force`, Sunset Valley. All three make their own Sims and things and take them away.

- `enginegone`: three test women are hired as firefighters. Two keep the number of an engine that has been destroyed: one takes a job at the hospital, one quits. The third has an engine that exists. The number is written by the test. With simler90's core in the game the arm with the switch off says NOBUG.
- `tankonce`: a new aquarium and a new digital one are copied with the game's own two steps of packing. Timers are counted, and the first sound and bubbles are looked up. Then a copy gets its second set as in an older save, and the step the game runs after a load is called. The check looks for the first sound and bubbles right after the unpacking, so it does not show how long they would have lasted. A real move and a real load are not part of it.
- `barebackwish`: the game's own question for the wish is asked for a rider with Riding 1 and a plain horse: naming the horse, naming none, already promised, with a unicorn (the horse counts as one for that question), and with Riding 5. Then the game is asked whether it would keep the memory of a bareback ride of the same beginner. It must say yes in both arms. Nothing is written into the memories.

## Result (2027-01-02, run multi-21a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `enginegone` | The fault does not show here: simler90's core covers it (NOBUG). The number of the missing engine is kept | Two firefighters whose engine is gone: one gets the new job, one can quit. With an engine that still exists the job change works too |
| `tankonce` | An unpacked aquarium has 6 timers instead of 3, and its first sound and bubbles are still there. A doubled tank keeps 6 after a load | 3 timers, the first sound and bubbles are gone. The doubled tank has 3 after the load step |
| `barebackwish` | Riding 1 and a plain horse: the wish is shown | Hidden. Shown with a unicorn in the family and when the Sim may ride bareback. A promised one stays, and so does the memory |

Forced: test firefighters, two aquariums made for the check, and the game's own question for the wish. The load step is called by itself. Not shown: the crash of `enginegone` without simler90's core (read in the code), a real move with a packed aquarium, a firefighter's death.
