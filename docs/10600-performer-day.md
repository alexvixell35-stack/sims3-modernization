# 10600. The day of a performer (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PerformerDay.cs`, checks in `PerformerDayChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `gigendclean` | on | 93000 / 93001 / 93002 | a gig whose show was cut off after its end time is closed, also one that is already in the save |
| `giglatestart` | on | 93003 / 93004 / 93005 | a performer who comes late to the gig still starts the show |
| `singagramdays` | on | 93006 / 93007 / 93008 | sing-a-grams stop only on the day of a gig, not for every gig in the schedule |
| `engagingmeter` | on | 93009 / 93010 / 93011 | the Engaging reward changes gains and losses of the crowd meter, not the whole meter |
| `crowdwishown` | on | 93012 / 93013 / 93014 | a performer of the household who acts on his own does what the crowd asks for |
| `singercarryon` | on | 93015 / 93016 / 93017 | a singer who acts on his own sings on, as acrobats and magicians do |
| `savedstagego` | on | 93018 / 93019 / 93020 | "use my saved stage" starts the show without a stop in Buy mode |

93021-93029 are spare.

## gigendclean

- Cause: when the end time of a gig comes during the show, EA asks the performer to finish and drops the timer of the gig; from then on only the bow at the end of the show closes it.
- When: The singer is stuck on stage, the player waits until the end time has passed and resets the Sim. The gig stays for ever: map tag and schedule entry remain, that weekday and that venue count as booked, and a singer gets no sing-a-grams. Players report gigs that do not go away.
- Fix: after the end time the gig is looked at every five minutes. Is the show still on, nothing happens; is the performer off the stage, EA's own `Cleanup` closes the gig, without pay and without a missed gig. After a load the same is done for gigs that are over, so gigs already stuck in a save go away.

## giglatestart

- Cause: EA starts the show by one alarm, one minute after the start time (kForceStartGigMinutes), and only when the Sim is on the lot in that minute; nothing tries again.
- When: The Sim is sent one hour before the gig, behind whatever is in the queue, and arrives two minutes late. He stands in front of the crowd until the gig counts as missed, unless the player finds "Set up stage". Two misses end a steady gig. NPC shows are lost in the same way.
- Fix: if the performer is not at the venue at EA's moment, the start is asked for again every five minutes until the gig ends. Once he is there, EA's own call starts the show, with the usual question about the stage. An order of the player that is running or waiting comes first. A set-up the player has cancelled is not asked for again. Another show on that stage is waited for.

- Test: the first run (r34-big01, 2026-12-24) gave no verdict: EA refused the booking, either because the place had a gig of the town that day or because the stage put there a moment before was not found yet (likely, the reason was not logged). Now a place without gigs is taken, and if EA still refuses, its last two steps are done by hand. SIMULATED: EA's one look and the later look of the fix are called, not waited for. EA has no later look, so with the switch off the hook only counts and starts nothing. Not run in this form.

## singagramdays

- Cause: the offer of a sing-a-gram is dropped when the singer has any gig in the schedule, without a look at the date; EA's own daily search for gigs asks for a gig today (HasGigOnDay).
- When: A gig that the player finds is always tomorrow or later. From level 2 on, a singer who books ahead gets no sing-a-grams for days.
- Fix: only a gig on the same day stops the offer. Everything else in the method (one offer per customer, the number for the level, one job per lot) is as in EA.

## engagingmeter

- Cause: the part of kNaturalPerformancePercentModifier (.15) is taken of the whole meter instead of the change; EA's text for it: "When the meter goes down it goes down a x% less. When the meter goes up it goes up a x% more than normal".
- When: With the reward and a half full meter every act adds 7.5 points on top, and a small mistake makes the meter go UP.
- Fix: the 15 % go to the gain or the loss. This makes the reward weaker than it is today: it does what EA's text says. `kEngagingBonus` (.05) is read nowhere in EA's code and stays unused.

## crowdwishown

- Cause: when the crowd has asked, EA lets an NPC do exactly that, but a Sim of the household picks at random.
- When: During a show the crowd asks for something about every half an hour. The performer who acts on his own ignores it, so the player clicks each wish by hand or loses it.
- Fix: an act the performer picks himself is the one the crowd has asked for, through the method EA uses for NPCs (`RequestAutonomousShowInteraction`). If he cannot do it, he picks as before. Acts the player orders are untouched. With Free Will off nothing changes.

## singercarryon

- Cause: after an act the performer chose himself the show loop picks the next one at once, but not for singers: they go through the wait before the first act again (15 minutes).
- When: A singer left alone on stage stands idle for a quarter of an hour after every song.
- Fix: when an act of his own is over and nothing else waits, the show's own next pick is made at once. EA leaves singers out by name; no reason for it can be seen in the code. The pause of three minutes after a song (EA) stays.
- Cause 2: EA's pick of the next act (`PerformTheShow.QueueAutonomousStageInteraction`) takes `EngageTheAudience` at 5 % (`kChanceToEngageTheAudience`, shipped tuning; the code default is 25), and EA's own test of that act refuses every singer. Nothing is queued then. The pick has cleared its alarm, and the show loop sets a new one only when the idling begins, which it has already.
- When 2: One pick in twenty finds no act: the singer stands idle and chooses nothing more on his own until something else breaks the idling (an order, a request, a Sim on the stage) or the show ends.
- Fix 2: when the pick for a singer ended without an act, a song is chosen at once, the only other act EA's pick has. Orders, requests of the crowd, acrobats and magicians are untouched.
- Test: SIMULATED, one command: EA's pick is asked 20 times for an NPC singer in a show, with his queue laid aside, ten times with EA's chance for the refused act at 0 and ten times at 100. Off: ten picks give no act; on: none. Cause 1 is read in EA's code, not forced in game: the loop runs the act itself and then walks the singer back to his place.

## savedstagego

- Cause: outside a SimFest the saved stage is put up and then Buy mode opens all the same, and after it EA asks whether to save the stage.
- When: Two extra clicks at every gig for a player who has saved a stage.
- Fix: when every piece of the saved stage is there, the show begins, as EA does in a SimFest. If a piece is missing, Buy mode opens as before. The third button, "set up by hand", is for changing the stage and stays as it is.

## Overlap

- #1747 (`gigoldalarm`) also swaps `ForceStartGig` and drops the alarm of a cancelled gig, which rings before the gig of the day; the looks of `giglatestart` come after its start. The swaps stack.
- #1749: `showidle` plans a new look when a performer finds no act on the same method (the swaps stack; after a refused pick it waits 15 minutes, here the singer sings at once), `crowdsong` lets the wish count as fulfilled for singers. `crowdwishown` is of full use for singers only together with `crowdsong`. #1754 (`showorders`) keeps the player's orders behind the show; `singercarryon` does not see them as "something waits".
- `showstagerelease` and `giganorphan` (in main) free the stage and gigs that were never booked; neither closes a gig that is over.
- Performing for tips goes on after a need: added to `skillreturn` (#1795).
- simler90's core mod: docs/data/mod-method-diff.csv lists none of the methods swapped here.

## Looked at and left alone

- Gigs vanish without a word when a performer shows a pregnancy: EA has no text that fits a notice (the only one is "This interaction cannot be performed by a pregnant Sim."), and a text of our own would be English in every language. The removal itself is EA's rule. The same line hits students, which is a fault: see docs/10601.
- `AcademicCourse.OnJobTimeout` skips its clean-up in the same way, but the class cleans up itself, also after a reset. `Job.OnJobTimeout` sets a new timer.
- `PushToGigLocation` is also sent once, but it waits in the queue.
- Another term without going home: a new feature, not built.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `singercarryon` has no op setup.

A repro that needs a show stage and finds none gets it from its agent step: made by its key
(the buy catalogue does not list it), on the home lot, else on the first lot with room; undo removes it.
