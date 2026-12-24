# 12287: things that go on after they are over: a claimed bed half, guests sent home, sounds, an alarm, a cancelled registration

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/GradBeds.cs`, checks `GradBedsChecks.cs`, the player's
click `PlayerClick.cs` (same file in several branches), repros `ForceGradBedsHandlers.cs`. No tuning value changes, no numbers of our own in
the fixes. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `murphyhalffree` | on | 116223 / 116224 / 116225 | a bed half claimed by a Sim who turned away is free again |
| `gradguestgone` | on | 116226 / 116227 / 116228 | a graduation guest who left, or whom the player plays, isn't ordered home at the end |
| `gradsoundonce` | on | 116229 / 116230 / 116231 | the annex has its background sounds once, not once more per ceremony |
| `movekeeproommates` | **off** | 116232 / 116233 / 116234 | the roommates go when the move is confirmed, not when its window opens |
| `harpcolouralarm` | on | 116235 / 116236 / 116237 | the laser harp's colour alarm ends with the lasers |
| `selfregcancel` | on | 116238 / 116239 / 116240 | a clicked away "Register as Self-Employed" sends nobody to the city hall |

116241-116252 are spare.

## murphyhalffree

- Cause: `Route` of `EnterRelaxing` and `EnterSleeping` claims the half when the Sim stands at the bed. `Run` can leave right behind it: the
  bed is folded up (Murphy bed) or packed (tent), or the Sim can't put away what he holds. Only the posture gives a half back, and there is none.
- Today: nobody else can use the half. The Sim himself, at his next order, counts as lying there and starts without walking to the bed.
- EA gives such a half back in two cases: the bed is reset, or a Sim finds every half taken, fails to get in, and clears the stale ones on the way.
- Fix: when `Run` came to nothing, the half marked with this Sim is freed, unless one of his postures belongs to this bed. A Sim in the bed
  keeps his half. A Sim still on his way has none yet, and the half of another Sim is never touched.
- Not healed: halves that are already stuck in an old save (the mark is saved). They go when that Sim has used the bed again.
- Left as it is: a Sim who changed into sleepwear and then could not lie down stays on the bed's list of users.

## gradguestgone

- Cause: `Annex.CleanUpGraduationCeremony` orders everybody on the guest list home, hours after the ceremony, wherever he is.
- Fix: before that, guests are taken off the list who are played now, or who are neither on the annex's lot nor have an order there. A guest
  who still walks in has such an order, so EA's order stays. The household counts at that moment: after a switch the new household is left
  alone, and the old one is treated as guests.
- A played guest who stays at the annex isn't sent home any more; the player decides.
- Seen in the code, not changed: searchlights. The end of the ceremony doesn't put out all lights that its start puts on. The lot with the
  annex in the university town has none (found by reading the world file, one block of data per lot is assumed), so only a lot built by a
  player could show it.

## gradsoundonce

- Cause: `Annex.AddAmbientSounds` adds to the list and nobody empties it. The list isn't saved, so it grows only within one session.
- Fix: the list is emptied first, as EA does in the bot arena. Every caller means "these sounds now": the last call wins, also when two
  ceremonies follow each other closely. If the sounds were playing, the new ones start at once.
- After a load the list is empty, there is nothing to clear, and EA's end of the ceremony fills it as before.

## movekeeproommates (off)

- Cause: phone and computer send the roommates away after a "yes" and then open the move window. A cancelled window doesn't bring them back.
- Why off: EA asks first: "In order to move you have to dismiss all of your existing roommates. Are you sure you want to dismiss them now?"
- Fix: the sending away waits for the confirmed move. Until then the window shows the household without them. "Back" in the last question
  keeps the window open and them waiting. Nothing of this is saved; what is remembered is cleared at world load.
- Only these two orders; ending the service and the way home from university stay EA's.
- simler90's core mod replaces `GameplayMovingModel.Apply`; the hook calls the installed body.

## harpcolouralarm

- Cause: `LaserHarp.StopLasers` tests `==` instead of `!=`, so the alarm for random colours is never removed. Nothing is seen: with nobody at
  the harp it does nothing, it only wakes up again and again.
- Fix: the alarm is removed. `StartLasers` makes a new one.
- Side effect: random colours chosen while somebody plays start at the next playing, as at EA's first time.
- With `harplasers` (docs/12283, #1974): it calls `StopLasers` and so meets this hook. Any order.

## selfregcancel

- Cause: phone, computer and newspaper push the visit to the city hall at their end without looking whether they were cancelled.
- Fix: when the player clicked the order away on the queue, the visit is taken out again. An order that the game itself ends keeps its visit,
  as before. In doubt a click counts for everything in its group. Cancels that don't go through the queue on screen ("Stop") are not seen.
- With `selfregnohall` (docs/12216, #1906): the same three methods, any order. In a town without a city hall that switch offers the job also
  after a cancel; there is no visit then and this one does nothing.

## Test

Repros `<switch>-force`, queues `force-<switch>-1223`; off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. The waits (up to 40 s) and the
4000 frames for which the test looks for its moment are guesses.

- `murphyhalffree-force`: SIMULATED: the test claims an NPC's half of a folded Murphy bed and calls EA's EnterRelaxing.Run, nobody walks; read is how many halves another
  Sim can use right after it. In the first run EA left the half claimed (would 1), but 25 s later it was free again; what freed it is not known.
- `gradguestgone-force`: the clean-up of an annex with one guest there (control: goes home) and one elsewhere; read are their queues.
- `gradsoundonce-force`: the annex gets its sounds three times; read is the list.
- `movekeeproommates-force`: SIMULATED, without the phone call itself: the Sim runs EA's method that asks and opens the window, "yes", the window is cancelled; read is the number of roommates. Needs `kMovekeeproommates` on.
  No window stays open when a step fails: `undo` answers EA's question with "no" and cancels the move window until the call is over; if
  nobody calls `undo`, the same happens 180 seconds (our own number, real time) after the call started.
- `harpcolouralarm-force`: lasers on and off with random colours; read is the alarm.
- `selfregcancel-force` is SIMULATED with the phone: EA's call stands in the active Sim's queue as his current order, the click goes through the
  queue's method, then EA's `OnPhoneFinished` runs; read is his queue. Nobody phones. Control: an order ended by `CancelAllInteractions` keeps
  its visit. The newspaper (its order was not taken in the game although EA's test passes; why is not known) and the computer are not tested.
