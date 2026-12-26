# 12537: other people's homes (`askdivorcewitness`, `descendantbell`)

Built 2026-12-26 from decompiled code, NOT RUN in game. Two switches, both default ON (EA bugs), read per call. `DivorceBell.cs`. No tuning value changes, nothing new is saved.

## `askdivorcewitness`: a talked-into divorce is seen as one

**Bug.** "Ask to Break Up With" also ends marriages. `SocialCallback.BreakUpRequestSucceded` then tells `BreakUpDescriptions` that it was no marriage, whatever the two were. So the people nearby react as to an ordinary break-up: the child who stands next to its parents gets no Witnessed Divorce moodlet, friends do not react. The game's other two callers (Divorce, and the break-up after an accusation) say what it was.

**Fix.** The couple is looked at before EA's body, which takes the marriage away first. For a married couple `BreakUpDescriptions` is told so, once. EA's body takes one reaction or the other, so there are never two. If one of the two is not in the world, EA's break-up reaction stays: `ReactToDivorce` reads both.

**With PR 1810.** It hooks `BreakUpRequestSucceded` too, but acts only when the asked Sim has no partner here, where this fix does nothing. The order of the two does not matter [read in code, not run].

## `descendantbell`: visitors ring at a descendant's home again

**Bug.** `AskToStayOverDescendantHome.Run` greets a host who is in the yard and turns the bell off for this visit. It writes that into the definition all visits share, and nothing turns it on again. After one such visit nobody rings at any descendant's home until the game is started again.

**Fix.** The bell is turned on again when the visit ends, also when it ends early.

**Known limit.** If two such visits overlap, the one that ends first turns the bell on for the other too, which may then ring although its host is in the yard.

## Household

No separate household switch: `askdivorcewitness` is a reaction of the people nearby, `descendantbell` is about a visit the player orders. No order of the player is changed.

## Counters

| Slots | Switch |
|---|---|
| 120479 would, 120480 fixed, 120481 errors | `askdivorcewitness` (one per marriage ended by asking, both in the world) |
| 120482 would, 120483 fixed, 120484 errors | `descendantbell` (one per visit that ends with the bell off) |

"would" counts in both arms.

## Test

Repros `askdivorcewitness-force`, `descendantbell-force`; one agent command each (`ForceDivorceBellHandlers.cs`) that sets up, plays the controls and the case, reads and takes everything away again. Check: `DivorceBellCheck` (`run`, or a switch name for its counters).

| Repro | Off | On | Control, same in both arms |
|---|---|---|---|
| `askdivorcewitness-force` | the child nearby has no Witnessed Divorce | it has | a couple without a marriage, and a married partner who is not in the world: no moodlet, nothing counted |
| `descendantbell-force` | bell still off after the visit | on | a visit that left the bell alone: on, nothing counted |

`descendantbell-force` is partly SIMULATED: the command turns the bell off itself, as EA does in the middle of `Run`, because EA's code walks the Sim after that. Then it calls the installed `Run` with a visit without a lot, which stops at once, so only the step at the end of the visit is shown. EA's own write and the ringing are read in code, not shown.
