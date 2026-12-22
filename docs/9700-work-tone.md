# 9700. The way of working the player chose (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WorkTone.cs`, checks in `WorkToneChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

What is in the save: EA's field `Career.LastTone` holds one extra EA tone object whose name carries the choice. It is in no list, so a game without the mod shows "business as usual" for it, as it does today after every load. A trip adds one string to the exported career; EA skips keys it does not know.

NPCs: nobody picks a tone for them, so only the two trait tones run, as before.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `worktonekeep` | on | 84000 / 84001 / 84002 | the work or school tone the player chose stays until the player changes it |
| `classtonekeep` | on | 84003 / 84004 / 84005 | the tone the player chose for university classes is kept over a load |

84006-84019 are spare.

## worktonekeep

- Cause: the career remembers the tone as an object. A load makes new objects, a trip drops the field, an after-school activity and every tone that ends by itself clear it, and Workaholics and Schmoozers get their own tone each day over the choice.
- When: Load the game: every worker and pupil is back on "business as usual" until the player opens the queue and picks the tone again. The same after each trip, after each activity day at school, after Meet Coworkers is done and after one day with too little fun.
- Fix: the choice of the player (a click in the queue panel) is kept by the name of the tone, in the same field of the career, and goes along on trips. Each work and school day starts with it. A tone that is over when its job is done (Meet Coworkers, Take a Risk, Build a Case, late homework) gives way to the one before it, at once and for the next days. Work Hard, Suck Up and the gym stop when EA stops them and are tried again the next day. "Business as usual" is a choice, too, and stays. A trait picks the tone only while the player has never chosen one. Tones of detention are not remembered.

## classtonekeep

- Cause: the student remembers the tone as an object; a load makes a copy of it, and the copy is not in the list of tones.
- When: Same shape as `worktonekeep`: after each load the student sits in class in the normal way until the player picks the tone again.
- Fix: the tone with the same key is taken from the list. EA's own tests still decide whether it is allowed.

## Overlap

- `overtimetone` (#1441) keeps the performance bonus of the running tone after the end of the shift. It swaps another method and works with this one.
- University class hooks of #1215 follow-ups sit on other methods of the class.
- simler90's core mod replaces none of the methods swapped here (it replaces `Career.OnLoadFixup`, which this branch does not touch).

## Looked at and left alone

- Tones in jail and at the police station for private investigators: EA has no memory there at all, and a stay is one visit.
- Tones of the gym, bowling and riding posts: chosen per use by EA's design.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
