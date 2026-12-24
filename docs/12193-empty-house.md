# 12193. Guests in an empty house, a mail carrier with nothing to bring (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/EmptyHouse.cs`, checks in `EmptyHouseChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**The two checks of a visit.** `VisitSituation.CheckIfItsTimeToLeave` leaves a guest with `AllowedToStayOver` alone until the permission ends (`kStayOverClearTime`, 6:00). `CheckForArrivingAndLeaving` starts `GuestLeftAlone` as soon as no host is left and asks only `GuestIsAllowedToStayAlone`: services, work on the lot, daycare and the like.

**Why `GuestIsAllowedToStayAlone` is not the place.** `CheckIfItsTimeToLeave` returns at once when it is true. The permission would then never end and the guest would never go home.

**Mail.** `MailCarrier.NeedsAssignment` asks `Mailbox.HasInvisibleMail`, the number of things in the hidden list. `LoveLetter.CanTransferToVisibleList` is asked in `Mailbox.TransferToVisibleMail`, after he has walked up. Replies wait 1 to 2 days (`kMinMaxTimeForResponse`, shipped tuning file). Of all the things that can be in the mail only love letters ever wait.

**New love letters.** On each visit to the played household `Mailbox.PutMailPreTasks` rolls the chance of a new love letter, before anything is put in. Such a letter goes straight into the visible mail. An empty visit rolls it too, so leaving out the visit alone would make love letters rarer.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `stayoveralone` | on | 113130 / 113131 / 113132 | a guest who may stay the night is not sent home when all hosts go out |
| `mailwaitletter` | on | 113133 / 113134 / 113135 | the mail carrier does not come when the only mail is a love letter that may not be delivered yet |

113136-113149 are spare.

## stayoveralone

- Cause: every 10 minutes a visit checks whether a host is at home. When nobody is, the guest is sent home. The check does not ask whether he was allowed to stay the night, while the check for "too late to visit" does.
- When: You ask a friend to stay over at nine in the evening. Then the only host goes to a night shift or out to a bar: the friend is told to leave and goes home.
- Fix: while the guest has the permission and it is between the hour from which one may ask to stay over (`kAskToStayOverTimeStart`) and the end of the permission, the check takes the hosts who left off its list, as EA does, and does not send the guest home. When a host comes back, EA's method runs as before. From 6:00 on EA's method runs again: with nobody at home the guest is sent home then. Guests without permission, foreign visitors and guests who are leaving already are not changed.

## mailwaitletter

- Cause: the reply to a love letter is put into the mailbox's hidden list at once and may be delivered only after one or two days. The mail carrier comes when that list is not empty; whether anything in it may be delivered is asked only when he puts the mail in.
- When: Your Sim writes a love letter and there is no other mail: the mail carrier walks to the mailbox, puts nothing in and leaves, until the reply is due.
- Fix: on a day on which he would come with nothing to deliver, he stays away. The day is counted as visited in EA's own list, as it was with the empty visit, and the chance of a new love letter is rolled once with EA's own method. The chance per day and the day of the reply stay as they were. A new letter from that roll lies in the mailbox without a visit; EA puts love letters there without the mail carrier in other places too (`AttractionNPCBehaviorController`). One bill or parcel in the hidden list is enough for him to come as before.

## Overlap

- `visittoolate` (released, off by default) works on `TimeForGuestToLeave`, after EA has told a guest to leave. No method in common.
- simler90's core mod has its own `VisitSituation.GuestLeftAlone.AddInteractionToGoOutside` and `GuestStartingInappropriateAction`. The first runs only after the step that `stayoveralone` holds back. Both hooked methods are EA's with that mod too.

## Looked at and left alone

- A repossession as a disgrace: the event is sent once per object taken, and after a failed roll the next object rolls the 0.75 again (one object 75 %, two 94 %, three 98 %). One visit never gives two disgraces, because a repeat is dropped while the first is waiting. Nothing in EA's data says that the repeated roll is a mistake, so it is left as it is.
- The permission also comes from an invitation, a slumber party or a wild party. Those guests may now stay until 6:00 too when all hosts go out during the night. That follows EA's permission and was not made an exception.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`stayoveralone-force` is SIMULATED: for one command the house belongs to a test family without Sims, and EA's `CheckForArrivingAndLeaving`
is called directly, with the permission and then without it. Nobody walks or is moved. The guest is made in the same command and
counts as being on the lot, wherever he stands (`mLotCurrent` is set for the command and put back). Run r41-big01 (2026-12-24) stopped before the
check: the guest, made four seconds earlier, was no longer on that lot.
