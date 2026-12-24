# 12279: dates and "Meet at" by phone, a guest left standing outside, and a jam that comes back

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/PhoneDates.cs`, checks `PhoneDatesChecks.cs`,
repros `ForcePhoneDatesHandlers.cs`. No tuning value changes, no text of our own. Counters are would / fixed / errors. The energy of -60
in one repro is our own number (just below EA's shipped limit of -50).

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `datenoword` | on | 116003 / 116004 / 116005 | a date agreed by phone that cannot begin says why, with EA's own texts |
| `datetripcancel` | on | 116006 / 116007 / 116008 | a trip to a date or "Meet at" (and the chat there) that the player cancelled is not started again |
| `datemovingon` | on | 116009 / 116010 / 116011 | no "I'm thinking of leaving soon" when both go on together |
| `hostoutsidestuck` | on | 116012 / 116013 / 116014 | a guest whose chat outside is broken off is asked in or leaves |
| `jamcancelstay` | on | 116015 / 116016 / 116017 | a jam the player cancelled is not ordered again |

116018-116021 count how chats outside end: well, no way to the host, by the player, otherwise. 116022-116032 are spare.

`InviteToLotSituation` is behind "Ask out on a date" and "Meet at" on the phone and behind the date an NPC phones for: trip, chat, then two
hours of hanging out, at whose start the date (the group) begins.

## datenoword

- Cause: `HangingOut.Init` calls `StartGroupingSituation` and ignores a no. The phone asks "does work start within 4 hours" at the time of the
  call; trip (up to 2 hours, 4 in a downtown world) and chat (up to 1) come after it. A partner who has to work in 4 to 7 hours says yes, comes,
  and is then refused.
- The date is not forced and no rule changes. What is said:

| What ends it | Text (EA's) | Who says it |
|---|---|---|
| work within 4 hours | "I'd love to hang out, but I can't because I have to go to work soon..." | partner |
| energy at -50 or below | "I'm too tired to hang out right now..." | partner |
| quarrel, enemies | the two texts of "Ask on Date" | partner |
| any other refusal (ghost, role on this lot, his housemate has a group) | "Sorry, but I can't hang out with you right now." No text fits better | partner |
| your Sim in distress during the chat | "I really need to take care of some things so I think I'm going to head out. Sorry!" | your Sim |
| partner gone during the chat, time for the trip over, no way there | "Sorry, I got hung up on something... Maybe we can meet up again soon!" | the one who is missing |

- For a Loner EA's `SoftReject` always speaks of "so many other Sims around", whatever the reason. Here the text goes by the reason.
- Nothing is added where EA speaks itself: another family member already leads a group, the player was asked and said no, the partner is in
  distress, it is late, or an NPC never set out.
- Dates only. "Meet at" makes no promise of a group.

## datetripcancel

- Cause: `BothGoToLot.OnRouteToLotFailed` is called for every end without success and starts the trip again with `AddNext`, in front of all
  waiting orders, three times for played Sims (shipped). It never asks whether the player cancelled it.
- EA's intent: `BandInstrumentSituation.GetMemberToLot.OnRouteToLotFailed`, a copy of the same method, gives a played Sim no retry after
  `ExitReason.UserCanceled`.
- Fix: for a played Sim whose trip was cancelled by the player, EA's count of tries is set to "used up" before EA's body runs. It takes its own
  way out. A trip that failed for another reason keeps EA's retries. A cancel in the moment of arrival counts as arrived, as before.
- "By the player" is known from the click itself. The exit reason is no proof: EA's own `CancelAllInteractions()` and `CancelInteraction(id)` leave
  the same `UserCanceled`. The queue on screen has three ways out, all in `HudModel`: `CancelInteraction` (an order), `CancelSocializing` (the
  partner's picture) and `CancelPosture` (the picture of the seat) [verified, decompiled]. `PlayerClick.cs`, a file shared with other fixes, hooks
  them and notes which orders a click ended; this fix only notes at the click which step an order belongs to. A click on the other half of the
  chat counts too. A trip that a script cancels keeps EA's retries. (The first version had two hooks of its own and missed the seat picture.)
- What does not go through a click (checked in EA's code): the trip's order is not an autonomous one (`InteractionFlags.Situation` only), so
  switching free will off does not end it. Leaving or disbanding a group does not cancel orders either: the two `CancelAllInteractions` in
  `GroupingSituation` run for NPCs only, and only when they leave for mood, work, energy, a quarrel, romance or too many people.
- An order clicked away while it still waits in the queue should end at once in EA's own code, which gives up where a script may not wait. That
  the click arrives in such a place is an assumption, not measured; if it does not, the fix acts there too.
- The chat of a "Meet at" (`MeetUp.OnSocialFailed`) repeats three times in the same way, a minute later. Cancelled by the player it now goes to
  EA's last step at once. A date does that already.
- The other Sim still goes to the meeting place, as after EA's last try.

## datemovingon

- Cause: `Pulse` ends the situation when the selected Sim is no longer on the first lot, and the partner says "I'm thinking of leaving soon".
  Nobody asks whether they go on together.
- Fix: silent when the two are in the same group. The situation still ends, the group is not touched.

## hostoutsidestuck

- Cause: a guest who meets a family member outside gets a chat; when it goes well, the visit moves on to "wants to come in".
  `HostOutside.FailedToInteractWithHost` acts on a failed way only. After any other end the visit stays in a state without a clock, until the
  guest is in distress or it is 3 at night.
- Fix: any other end takes EA's step after a good chat: hosts who are not played ask him in, a played household has EA's waiting time to do so,
  then he leaves. Only NPC guests who are still on the lot, not asked in yet and have nothing waiting on another lot.
- The counts of the ends go by the exit reasons, so "by the player" can also be a script of EA's. The fix does not depend on it.
- Pets as guests have no failure step at all there and are left alone.
- How often it happens is not known. Each broken-off chat writes a line `hostoutsidestuck: chat outside broken off, ...` with both exit reasons
  to ts3native.log, and `HostoutsidestuckCheck result` shows the four counts. Both need the switch on when the game loads.

## jamcancelstay

- Cause: `BandInstrumentSituation.JoinJammingSession.OnFailure` gives a played band member a second try five minutes later without asking who
  ended the first. That try begins with `CancelAllInteractions`, so new orders of the player are lost.
- Fix: as in `datetripcancel`, by the click. EA's way out also puts the instrument back. A jam that EA itself cancels keeps its second try.
- An order the queue does not take at all ends the jam at once in EA's code too (`TryToJoinJam` returns false and the caller exits).
- A jam that has begun is not repeated by EA either way.

## The same pattern elsewhere

A script listed the failure callbacks in both assemblies that push or schedule something again (by their names: Fail, Cancel, Abort and the like, so
one with another name could be missed). Result:

- Asks for the player's cancel already: `BandInstrumentSituation.GetMemberToLot`.
- NPCs only: `HouseParty` and `ForeignVisitorsSituation` (their retry leaves played Sims out), `ServiceSituation.StealFailed`,
  `PoliceSituation` (arrest, fight), `SocialWorkerPetAdoptionSituation`, `ImprovedProtestSituation`, `AcademicLectureSituation` (professor),
  `VisitSituation.InvitedInFailed` (hosts who are not played).
- No retry after a failure: trick or treat (a cancelled trip sends all home, a cancelled doorbell goes on to the next house), field trip,
  wedding, science station.

## Overlap

- `invitemeetall` (#1206) hooks `BothGoToLot.OnRouteToLotSucceeded`; `queueorders` (#1754) hooks `JoinJammingSession.PushJamInteraction` and
  keeps the orders there; `bandsandgames` (#1708) hooks `TryToJoinJam`. Different methods, any order.
- `hugkeepsgroup` (#1784), `dateparty` (#1912) and `familygroup` (#1893) work on groups that exist.
- simler90's core mod replaces `GroupingSituation.StartGroupingSituation` and `DoesGroupingSituationExistForFamily`. Decompiled side by side, both
  read the same as EA's; the first is only called, never swapped. His two rows for `VisitSituation` are other methods.

## Repros

`<switch>-force`, queues `force-<switch>-1223`. They use the selected Sim and an idle NPC; notices are counted by their text in the game's list.

- `datenoword-force` covers the refusal at the beginning of the date (tired partner). The other rows of the table have no forced repro.
- `hostoutsidestuck-force` is SIMULATED: guest and host are set down in the open, EA's visit is put into its state "chat with a host outside"
  without the chat, and EA's `FailedToInteractWithHost` is called without a failed way. Nobody walks or talks. In the first run EA made no visit
  for the guests tried there; why is not known.
- `datetripcancel-force` waits until the trip runs, lets EA cancel it once with `CancelAllInteractions` (it must start again), then clicks it away.
  The chat and a click on a picture have no forced repro.
- `jamcancelstay-force` gives an order that carries the jam's own failure step and clicks it away. A way to another lot stands in for the way to
  the instrument; no instruments are needed. A jam that EA cancels is not tested.
- Both click as the queue on screen does (`HudModel.CancelInteraction`). Each `<Switch>Check run` prints `click hooks=True (1/1/1)` when the shared
  file is in place.

`hostoutsidestuck-force`, game run of 2026-12-24: BROKEN with the switch off; the second half stopped in the test's own setup, because the guest was still
on an order to go home (likely from the end of the first half's visit), and an order for another lot counts as leaving. The test now takes such
orders off his list while EA's step runs and puts them back right after it.

`hostoutsidestuck-force`, later run of 2026-12-24 (r37): with the switch off the counter said the guest was left standing (would 1), but two seconds later, when the test looked, the visit was over and it said NOBUG.
Likely the order to go home, put back on his list after EA's step, ended it. The test now reads the visit's state right after EA's step, in the same command. The switch-off half was BROKEN in r34-big01.
