# 12698. A phone call goes on after a load (2027-01-01)

Status: found by reading, built from code, NOT RUN in game. Source `mods/ts3fixes/src/PhoneLogic.cs` (check: `PhoneLogicChecks.cs`). No tuning file changes, nothing new in a save.
A repair of our own fix `phoneloadreset` (docs/573 section 1). Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `phoneloadreset` (repair) | on | 2636-2637: phones cleared / errors; new 122940-122941: phones left to their action at load / of those cleared at a later look (122942-122949 spare) |

## What happened

`phoneloadreset` frees a phone that still holds a call after a load. It took for granted that no action survives a save. But the running action and the queue are both saved, and the action goes on after the load (docs/242).

- **A call that was picked up.** `Phone.Answer.Run` gives the call its result (`OnChat`, `DoAnswerAction`) only while the phone still holds that call. Our fix had taken it off the phone, so the Sim went on, and the call then came to nothing: no invitation, no job offer, no answer. `ReplaceHandset` finds no call either, so it does not count as missed.
- **A call your Sim makes.** It never sets `mIncomingCall`, so its result was not lost. On a landline or an old cell phone the handset was put back during the call, and the phone looked free.

## The repair

At world load a phone that needs clearing is left alone when a Sim in the world uses it: the action that runs now, or the first one in line, has the phone as its target. Orders further back do not count. They have not started, so the call is not theirs.
One call is set on every phone that rang for it. So every phone that holds the call of a phone in use is left alone too.
The phones left alone are looked at again every 10 game minutes, with the same rule, until each one is free. The action normally ends the call itself, and then there is nothing to do. If it does not, the later look clears the phone as before. The alarm is not saved; the next load starts again.
A phone that no action uses is cleared at once, as before. Ringing calls are still left to the game.

## Not covered

- A smartphone during a call your Sim makes: the game's own `PhoneSmart.OnLoad` marks it free after a load. Left as it is.
- A Sim's first order in line can name a stuck phone. Then that one order fails, and the phone is freed at a later look.

Smartphone apps have the same fault in `smartapphand` (docs/3600); its repair is in that pull request.

## Test

`phonegoeson-force`, one command. Two free phones get a picked-up call, and the game's Answer action runs on the first only. Then our world-load pass is called. The first phone must keep its call, and the call must give its result; the second must be free. When the action is gone, the later look must free the first. Nothing is saved or loaded in it, so a real save in the middle of a call is still to be tried.
