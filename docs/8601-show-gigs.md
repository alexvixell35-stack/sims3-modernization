# 8601. Gigs, steady gigs and stage set-ups (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ShowGigs.cs`, checks in `ShowGigsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `steadygigowner` | on | 73030 / 73031 / 73032 | a steady gig belongs to the proprietor of its venue, also after a new one took over |
| `steadygigvenue` | on | 73033 / 73034 / 73035 | a steady gig whose venue is gone is dropped at the load |
| `steadygigday` | on | 73036 / 73037 / 73038 | a steady gig is booked for the day the show began, not the day it ended |
| `steadygigskip` | on | 73039 / 73040 / 73041 | a SimFest or a show about to start skips a steady gig for that day, it does not end it |
| `steadygigtime` | on | 73042 / 73043 / 73044 | the schedule shows the half hour of a steady gig |
| `gigoldalarm` | on | 73045 / 73046 / 73047 | the alarms of a cancelled gig do not start the next gig of that day hours early |
| `stagelayoutown` | on | 73048 / 73049 / 73050 | every performer keeps saved stage set-ups of their own |

73051-73059 are spare.

## steadygigowner

- Cause: the phone lists the proprietor a venue has now, but the steady gig is looked up by the id of the one who had it at the booking.
- When: The proprietor dies, moves or is replaced. The phone offers to cancel the steady gig with the new one, the call goes through, and the gig stays: it can never be cancelled. The menu on the new proprietor does not say that there is a gig already, and the venue may book a SimFest for that day. Players report steady gigs that cannot be cancelled.
- Fix: when no steady gig has the id of the Sim, the one is taken whose venue this Sim runs now. The phone, the social, "already have a gig" and the SimFest question all go through this one method.

## steadygigvenue

- Cause: nothing removes a steady gig whose lot was deleted; the reference is empty after the next load, and the code that would cancel the gig on its day reads the address of that lot first.
- When: Delete a venue in Edit Town, save and load: the career panel, the phone and the end of every show run into the empty reference and stop with a script error, and the gig takes a place in the week for ever.
- Fix: after a load at home, steady gigs whose lot is not in the world are removed. Nothing is shown; there is no venue left to name. Abroad nothing is touched.

## steadygigday

- Cause: the end of a show books the steady gig for the day of the week it is at that moment, with the start hour of the show.
- When: A show that starts at 20:30, runs three hours and ends late is over after midnight: a Friday gig becomes a steady gig on Saturday.
- Fix: the new steady gig gets the day on which the show began.

## steadygigskip

- Cause: when the gig of the day cannot be booked, for whatever reason, the steady gig itself is cancelled.
- When: The venue has a SimFest today, or the show of somebody else is about to start there: the arrangement ends for good, with a notice that the proprietor cancelled it.
- Fix: for the two reasons that hold only for today (a SimFest at the venue, another show about to start there) the day is skipped without a missed gig. All other reasons end the steady gig as before.

## steadygigtime

- Cause: the schedule turns the start hour of a steady gig into a whole number.
- When: Half of all gigs start at half past; the schedule shows such a steady gig half an hour early, the tooltip of the work days shows it right.
- Fix: the times of steady gigs in the schedule are written with their minutes.

## gigoldalarm

- Cause: a gig that is cancelled leaves its two alarms (go to the venue, start the show), and they act on whatever gig is there today.
- When: Cancel a gig at 17:00 and take one at 20:00 the same day: at 16:00 the performer is sent off, and at 17:15 the stage set-up opens three hours early.
- Fix: an alarm that rings much earlier than today's gig wants it is ignored. Every gig has alarms of its own, so the right one still comes.
- Repro (SIMULATED): nobody is hired and nothing is booked (job r39-big01 ended in a null value inside EA's hiring of the test NPC). A singer career of the test's own holds one gig for this evening, and EA's method of the old alarm, `PushToGigLocation`, is called on it hours before the show. EA's method first forgets the alarm of this evening's gig; that is what the verdict reads. That the performer is then sent off is read in EA's code, not forced.

## stagelayoutown

- Cause: a new performer gets a copy of the career with five new lists, but the saved stage set-ups are left out, so all copies point to the same one.
- When: Two magicians in a house overwrite each other's saved set-up. A performer of another household is offered a set-up that is not theirs, gets "items missing", and that removes the items from the set-up of the first one.
- Fix: the copy gets set-ups of its own, in the way EA renews the other five lists. In saves where performers already share one, the played household keeps it and the others start with an empty one.

## Overlap

- docs/data/mod-method-diff.csv lists none of the methods swapped here for simler90's core mod; tiny-ui-fix changes only the panel that shows the schedule.
- `steadygignull` guards the list of proprietors for the phone, `steadygigmiss` the count of missed gigs. They touch other methods.
- Other open branches swap `CompletedShowCallback` too (a cooldown after shows); the hooks stack.

## Looked at and left alone

- A venue that still exists but lost its stage: EA cancels the steady gig on its day, with a notice.
- Trips: a first version had `gigtravelkeep`, which carried the steady gigs along on a trip. It was not needed and is gone (2026-12-22). `GameStates` loads the home save on the way back; the performer there still has the career object he had, with its steady gigs. `SimDescription.MergeTravelInformation` takes over traits, skills, degrees and more from the traveller, but not the job, and the traveller's copy (the one without gigs) is thrown away.
- The old proprietor still finds "his" gig in the menu: harmless.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

A repro that needs a show stage and finds none gets it from its agent step: made by its key
(the buy catalogue does not list it), on the home lot, else on the first lot with room; undo removes it.
