# 12574. Searches for a kind of object the town does not have (2026-12-28)

Status: proven in game (`absentquery-force`, new Sunset Valley game, 2026-12-28): 800 searches for kinds the town does not have, 2,092.6 us each with the switch off in one run and 567.5 us in another, 0.7-0.8 us with it on (800 of 800 answered, 13 compared, 0 different, errors 0); a new object of such a kind is found at once in both arms. Source `mods/ts3fixes/src/AbsentQuery.cs`, check in `AbsentQueryChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `absentquery` | on | 120618 would / 120619 fixed / 120620 errors / 120621 compared / 120622 differed / 120623 kinds absent / 120624 world searches to learn |

## Cause

`ScriptCore.Queries.GetObjects` and `CountObjects` walk every object of the world, or of the lot, whatever kind is asked for: about 3 ms for the whole world [measured, docs/960]. The world lot is a lot too, and has the most objects. Many callers ask for a kind that this town does not have, over and over. Example: the memories "Visit the Sphinx" and "Visit a Pyramid" search the current lot for one each time a Sim changes lots.

Script sampler, two new towns, evening, normal speed, 5,721 samples: object searches of all kinds are in 214 samples (3.7 % of all time), 15 of them the sphinx and pyramid memories [measured].

## Fix

A kind is remembered as absent when a real search of the whole world found none and no object of it has passed `GameObject.Init` since the game was started. Every `GameObject` passes `Init` at creation and at load, also one in an inventory. The note is taken before the object's own `OnCreation`, so a search from there is right too. A new class drops every remembered kind it belongs to (base classes and interfaces).

A kind that existed once is never remembered. After four empty lot searches for a kind the whole world is asked once.

Nothing is answered during a world load or off the Sim thread. Every 64th answer is compared with the engine's; one difference ends the shortcut for the session (120622 must stay 0).

Repair: the hooks go in before those of every other fix that waits for the tuning. Some other fixes search for Sims while they go in; the game compiles a search at its first use, and a compiled method takes no hook, so together with them this fix did nothing, and only an error in the list of hooks told it. If a search still comes first, a line "absentquery: OFF for this session" is in the log once, at the first world load, also when the tuning is only read then (the fix is off for that session in this case). (1 Jan 2027, proven in game, run solo-2209r)

Not covered: searches within a radius, and global objects (`GetGlobalObjects`).

## Test

`absentquery-force` (new Sunset Valley game): 800 searches for a sphinx and a large pyramid, with the time per search. Control: a kind that is remembered as absent is made; the next search must find it.
