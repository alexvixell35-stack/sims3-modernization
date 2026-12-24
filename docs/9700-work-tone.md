# 9700. The way of working the player chose (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WorkTone.cs`, checks in `WorkToneChecks.cs`. The swaps of `worktonekeep` are
installed only when it is on at load; those of the class (`classtonekeep`, `cheatnextclass`) always, and the switch is read at each call. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

What is in the save: EA's field `Career.LastTone` holds one extra EA tone object whose name carries the choice. It is in no list, so a game without the mod shows "business as usual" for it, as it does today after every load. The class of the object is EA's own (`TakeItEasyTone`), so nothing in the save needs the mod; EA offers the object to the work day, finds it in no list and sets no tone, and the next tone picked in the queue replaces it. With the switch off it is the same, and switched on again the choice is back. A trip adds one string to the exported career; EA skips keys it does not know.

NPCs: nobody picks a tone for them, so only the two trait tones run, as before.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `worktonekeep` | on | 84000 / 84001 / 84002 | the work or school tone the player chose stays until the player changes it |
| `classtonekeep` | on | 84003 / 84004 / 84005 | the tone the player chose for university classes is kept over a load |
| `cheatnextclass` | on | 84006 / 84007 / 84008 | cheating in an exam ends with that exam: the next class starts in the normal way |

84009-84019 are spare.

## worktonekeep

- Cause: the career remembers the tone as an object. A load makes new objects, a trip drops the field, an after-school activity and every tone that ends by itself clear it, and Workaholics and Schmoozers get their own tone each day over the choice.
- When: Load the game: every worker and pupil is back on "business as usual" until the player opens the queue and picks the tone again. The same after each trip, after each activity day at school, after Meet Coworkers is done and after one day with too little fun.
- Fix: the choice of the player (a click in the queue panel) is kept by the name of the tone, in the same field of the career, and goes along on trips. Each work and school day starts with it. A tone that is over when its job is done (Meet Coworkers, Take a Risk, Build a Case, late homework) gives way to the one before it, at once and for the next days. Work Hard, Suck Up and the gym stop when EA stops them and are tried again the next day. "Business as usual" is a choice, too, and stays. A trait picks the tone only while the player has never chosen one. Tones of detention are not remembered.

## classtonekeep

- Cause: the student remembers the tone as an object; a load makes a copy of it, and the copy is not in the list of tones.
- When: Same shape as `worktonekeep`: after each load the student sits in class in the normal way until the player picks the tone again.
- Fix: the tone with the same key is taken from the list. EA's own tests still decide whether it is allowed.

## cheatnextclass

- Cause: a class starts with the tone used last. EA allows "Cheat" only in exams, but does not ask that test when it takes over the last tone, and the class then rolls for being caught whether it is an exam or not. The text of this tone for ordinary classes is a note to the translators: nobody was meant to see it.
- When: the player lets a student cheat in the exam on Friday of the first week of a two-week term. On Monday the student cheats on in an ordinary class: the grade rises three times as fast (shipped factor), and he can be caught where there is no test. Then he is thrown out and the class does not count. How often he is caught in a class was not measured.
- Fix: when the order of an exam ends and the exam is over (its end hour is there, or he was caught), the remembered cheat is dropped, so the next class or exam starts in the normal way. An ordinary class that still finds a remembered cheat (a save from before, or an exam he left early) drops it at its start. The rule of one Sim minute around the end hour is our own margin.
- Stays as it is: a cheat chosen for a running exam. An exam order that is stopped before the end hour and given again goes on cheating, also after a load, with `classtonekeep`. Every other tone is remembered as before.
- What gets smaller: a player who wants to cheat in two exams picks it in each.
- Two exams on one day: the second one starts honestly, too. That follows from "ends with that exam" and is our reading; EA carries the cheat over.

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

`worktonekeep-save` (queue `worktonekeep-save-1224`, on arm only): a worker and a pupil get a tone, a second worker none; saved and loaded twice. Both tones
must be back after each load, after the second one also a start of the day with the switch off (business as usual, no error). Class tones are not in it: they stay in EA's own field, without an extra object.
