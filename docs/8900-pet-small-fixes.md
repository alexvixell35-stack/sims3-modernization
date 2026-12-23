# 8900. Small Pets fixes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PetSmallFixes.cs`, checks in `PetSmallFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**The hook of the scoring function (12-23, `petbedghost`).** Installed from `Fixes.Apply`, always, with the switch read per call. Before that it was installed at app startup and refused in game ("already compiled"), because EA builds its delegates for the scoring functions at app startup [the refusal is verified, the reason inferred]. So this part did nothing. `Check run` now says UNEXPECTED when this hook is missing. Not run in game since.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `petbedghost` | on | 76000 / 76001 / 76002 | thinking about a snuggle no longer books the pet bed for the pet that only thought about it |
| `lookatsback` | on | 76003 / 76004 / 76005 | a Sim or pet looks around again after an action that switched the looking off |
| `arkbuilder` | on | 76006 / 76007 / 76008 | every Sim of the household hears of a new animal, so the Ark Builder lifetime wish can be met by any of them |
| `minorpetwait` | on | 76009 / 76010 / 76011 | taking a small pet out of its tank can be cancelled |
| `stallgateportal` | on | 76012 / 76013 / 76014 | a failed way out of a box stall leaves no way through the closed stall |
| `stallleader` | on | 76015 / 76016 / 76017 | a horse led into a stall no longer pushes its own leader away from the gate |
| `raceplaceshown` | on | 76018 / 76019 / 76020 | the place shown during a horse race counts only the legs that were run |
| `junglegymfull` | on | 76021 / 76022 / 76023 | a full cat jungle gym is greyed out, as its tooltip says |
| `jumpfootprint` | on | 76024 / 76025 / 76026 | a horse jump stays walkable after a kick, or an order to kick that was cancelled |
| `exhibitionlate` | on | 76027 / 76028 / 76029 | a Sim who comes too late to a dog trick exhibition does not watch for ever |

76030-76059 are spare.

## petbedghost

- Cause: the function that scores "Snuggle" asks the bed for the other pet with the call that also enters the asking pet into the bed.
- When: A mother cat sleeps, her tired kitten thinks about joining her and does something else. When the mother leaves, the bed belongs to the kitten: no other pet can sleep, nap or lie in it, by order or on its own, until that kitten uses it. If the kitten has moved out, the bed is dead.
- Fix: The score is worked out by EA's rule, but the other pet is asked for with the call that enters nobody. One game minute after a load, names of pets that neither lie in that bed nor use it are taken off it: EA enters a pet only after it has its lying posture, so such a name is certainly left over.

## lookatsback

- Cause: some 90 actions switch look-ats off and on again with a plain flag. Four never switch it on (leading a horse, freezing solid, sniffing a salt lick, joining a wedding cake), and about 80 do it only on their last line, so any earlier way out leaves it off.
- When: Lead a horse: from then on the Sim keeps a stiff head and turns to nobody, until one of the actions that switch it on, or a reset.
- Fix: One rule for all of them instead of a fix per action: when an action has ended with its whole cleanup, nothing else of that Sim is running, and look-ats are still off, they are switched on. EA switches them off only inside actions, and for a SimBot with a short circuit, who is left alone. A Sim saved with a stiff head gets better at the end of the next action.

## arkbuilder

- Cause: the wish looks at the animals of the whole household, but only when its Sim gets the event. Catching a small pet or an insect loops over the household and sends the event to the catcher each time; befriending a bird, buying a horse and a birth send none. Adoption and a pet's prey send it to everybody.
- When: The household owns two of everything, the wish belongs to another Sim than the last catcher: it stays open until the next adoption.
- Fix: After EA's method has worked, the event goes to every other human of the household from child on, the same receivers as after an adoption. The wish itself still counts the animals.

## minorpetwait

- Cause: the Sim waits for the pet's own task to say that it has stopped and asks for nothing else. The same wait for birds, a few lines on, ends when the Sim is cancelled.
- When: A pet whose task has ended with an error never answers: the Sim stands at the tank for ever and cancelling does nothing.
- Fix: The hook asks the pet to stop, as EA does right after, and leaves when the Sim has an exit reason or the pet is gone, as EA's wait for birds does. Then EA's method runs. Nothing is held at that point, so nothing has to be undone.

## stallgateportal

- Cause: the way out opens the gate for the route planner. When the first of its two routes fails the method returns without closing it; when the second one fails it closes it.
- When: The horse cannot reach the gate from inside. From then on other Sims and pets plan their way through the closed stall, until the next horse goes in or out.
- Fix: When the way out fails after the gate was opened, and nobody else waits at the gate, EA's own RemovePortals runs, as in the second failure.

## stallleader

- Cause: the way in keeps the Sim who puts the horse in from being pushed away from the gate. For a horse that is ridden or led EA writes the horse itself there.
- When: The leader stands at the gate and may be told to walk away. The box stall order given on foot names the Sim.
- Fix: The rider or leader is noted before EA's method, and the way in that it queues gets that name. The rule that a horse refuses a dirty stall only asks whether there is a name, so it does not change.

## raceplaceshown

- Cause: the place is worked out from the score per leg, but the counter it divides by starts at 1 and is raised before the leg is added. After the first leg the score is halved.
- When: A good racehorse is shown near the back and jumps up later. The final place uses the real score and was right.
- Fix: While EA works out the place, the counter holds the number of legs that were run. The end of the race does not use this number.

## junglegymfull

- Cause: the test sets the tooltip "not enough room" and then goes on to return true.
- When: The player's cat walks there and gives up; cats choose it on their own too.
- Fix: When EA's test has just set that tooltip, the answer is no.

## jumpfootprint

- Cause: a jump is closed for walkers only while a horse jumps. The end of "Kick Down" closes it and nothing opens it again, also for an order that never began.
- When: Everybody walks around the jump until the next jumping round is over or the jump is moved.
- Fix: After the cleanup EA's own UpdateFootprint runs, unless somebody is jumping. It opens the jump. A jump that hangs together with the one a horse goes over is closed and in use as well: an order to kick it that is cancelled meanwhile leaves it closed, and the end of that jumping opens it.

## exhibitionlate

- Cause: the end of the show is told once, to those who watch at that moment. A Sim who was still on his way signs up after that and never hears of it.
- When: He stands there until something else ends it. The performer waits for his watchers up to two hours, so he stands there too.
- Fix: A watcher whose performer has ended the show, or has taken "Watch" off himself, gets the mark that EA sets for the others. EA's loop then ends by itself.

## Overlap

- `InsectJig+CatchInsect.Run` is changed by simler90's core mod (catch odds for glow bugs, butterflies and beetles). The hook runs after whatever body is there and only sends the event, so both work together. For all other classes here simler90's code was compared with EA's: no difference.
- `igloolookats` and the mermaid `Dehydrate` fix switch look-ats on for one action each; they run first and `lookatsback` then finds them on.
- `horsejumpcb`, `horsejumploop`, `waterjumpgone` and `boxstallwait` swap other methods of the jumps and stalls.

## Looked at and left alone

- "Get Help with Homework" was reported to leave look-ats off: it does not, the shared cleanup of the homework switches them on.
- The day of a small pet does not start again at a load: the game saves its task with its place in the method and its local values.
- "Horseplay" is written into the talk history as "Play": the effect comes from the social that was started, only a name in the history differs.
- Teaching a trick, commanding one and an exhibition give their friendship also when they are cancelled. All three do it the same way, so it looks meant.
- "Give Bath" for a small pet asks for a tub at home and then uses the nearest one on the lot: it can end without a bath away from home. Low.
- Read without a finding: the training posts and their tones, the jump itself (its reaction field ends after two minutes), Groom, Brush, Feed Treat, Train to Hunt, Praise and Scold.
- "Tooltip set, but still allowed" was looked for in all test methods: besides the jungle gym only a debug entry for seasons has it.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
