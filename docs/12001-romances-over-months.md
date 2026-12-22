# 12001. Romances over the months: betrayals, reputation, partners who leave, admirers (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/RomanceYears.cs`, checks in `RomanceYearsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Shipped values [verified, XML of the game packages]: `kBetrayedBuffTimeOutPerLtr` 120, 72, 48 hours; `kLtrLikingDeltaToFixBetrayedRelationship` 25 ("Only if they improve the relationship, does the betrayal not convert into break up"); `kLtrLikingThresholdToReduceBetrayedTimeout` 85; `kBetrayedBuffTimeOutReduction` 6, 1, 12; `kMinimumHoursToStartRomanceVisibilityDecay` 24; `kDecayInRomanceVisibilityPointsPerHour` 0.25.

The midnight fade of the reputation runs in EA's pass and in our copy (`easpreaddecay`). The copy calls `DecayVisibility` through a delegate now, because that method carries a hook.

`romancestarttrip` is read from the code only: whether the wiped reputation is really seen on a trip has to be looked at in the game.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `betrayalsaved` | on | 107030 / 107031 / 107032 | a couple that has made up after an affair stays together |
| `betrayalover` | on | 107033 / 107034 / 107035 | a couple that has split up already is not split up a second time |
| `betrayalclock` | on | 107036 / 107037 / 107038 | a second betrayal does not eat the time to make up for the first |
| `romancefirstnight` | on | 107039 / 107040 / 107041 | a new romance keeps its reputation over the first midnight |
| `romancestarttrip` | on | 107042 / 107043 / 107044 | on a trip a romance is as old as it is at home |
| `reputationtext` | on | 107045 / 107046 / 107047 | three reputations are announced with their own text |
| `datinglist` | on | 107048 / 107049 / 107050 | the dating list opens when a resident is out of the world, and leaves relatives out |
| `gonepartner` | on | 107051 / 107052 / 107053 | a steady partner who leaves town or dies abroad leaves the other one free |
| `gonepartnerload` | on | 107054 / 107055 / 107056 | the same for partners who are gone already, once per load |
| `admirerswitch` | on | 107057 / 107058 / 107059 | admirers come back after a stay with another household |
| `admirerreturn` | on | 107060 / 107061 / 107062 | the same for admirers who are gone already, once per load |
| `teenbffpet` | on | 107063 / 107064 / 107065 | the birthday of a teen ends the friendship with the best friend, not with the dog |
| `attractivemet` | on | 107066 / 107067 / 107068 | a pair counts as acquainted after its first talk, not when an Attractive Sim is in it |

107069-107079 are spare.

## betrayalsaved

- Cause: when "Betrayed" runs out the couple stays together only if the liking has risen by 25 since the betrayal. But from 85 on every good talk cuts the time by 6 hours and an apology by 12, so making up brings the test nearer and does not help to pass it.
- When: The best couples: with 61 to 75 left after the betrayal. A partner has 72 hours. At 0.83 points a talk the time is up at 92 to 95, mostly short of the 95 needed, and they split although they love each other again.
- Fix: when the time runs out, the couple is also saved when the liking has reached EA's own "good again" value, 85, the one from which EA itself counts good talks as making up. EA's notice for a saved couple comes. EA's rise of 25 still counts too. No new number.

## betrayalover

- Cause: nobody asks at the end whether the two are still a couple. The bit "Romantic" stays after a divorce or a break-up, so EA orders "Lets Just Be Friends", with high priority and not to be cancelled.
- When: The player finds the affair and divorces the same day. Up to 5 days later a notice says that the relationship has failed, and his own Sim drops what he does and walks to the ex. The same always after "Ask to Break Up With", which gives "Betrayed" to the partner who is left.
- Fix: when the two are no romance any more, the betrayer just leaves the list: no notice, no order. The moodlet runs on for the others, or ends.

## betrayalclock

- Cause: the moodlet counts down for the betrayer whose time is up first and takes the difference to its last reading off all of them. When the countdown jumps to another betrayer, that last reading stays the old one, so the jump itself is counted as time gone by.
- When: A Sim betrayed by two at once. With 48 hours for the second the first loses 24 of his 72. After the first time has run out the difference goes the other way and the next one gets too much.
- Fix: when the countdown moves to another betrayer, its last reading moves with it.

## romancefirstnight

- Cause: the first fade of the reputation counts the hours since the beginning of the world, because the time of the last fade starts at 0.
- When: Every new romance. A couple that kissed in front of the whole town is unknown the next morning. "Faithful" and "Eternally Faithful" need the points at 8:00. On a trip the romance is made anew, so the first night there wipes it too.
- Fix: a romance that has never faded starts to count at its first midnight. After that everything is as before: EA's 24 hours without a change, then 0.25 points an hour.

## romancestarttrip

- Cause: when the relationship is copied to the other world, the points come along but not the start of the romance.
- When: A kiss in public on the honeymoon works the reputation out anew with 0 days, and "Eternally Faithful" is gone until the return. Read in the code only, not seen.
- Fix: the age of the romance is copied to the other world too. The age, not the date, because the clock there is another one. At home the romance has its own start and keeps it.

## reputationtext

- Cause: "Exploring Their Options", "Player" and "Don Juan" are announced with the texts of "Naughty", "Manipulator" and "Casanova".
- When: The notice when a Sim gets one of the three. Their own notices are in the game data and never used.
- Fix: each of the three gets its own notice.

## datinglist

- Cause: the list takes all residents and asks the body of each whether he is an NPC, without a test. Besides, only the own household is left out.
- When: One resident who is not in the world at that moment stops the list with an error. A grown sister in another house can be a match, though the game allows no romance with her.
- Fix: a resident without a body counts as an NPC: EA draws once whether his profile lies and keeps the answer. After EA has filled the list, those with whom the game allows no romance (`CanHaveRomanceWith`: relatives, step-relatives, other ages) are taken out.

## gonepartner

- Cause: when a household leaves town its Sims are written into the travel records first, as partners, and the partnership ends after that. When a partner in another world dies of old age, only the death is noted.
- When: The household of the boyfriend moves away, with a notice by phone. "Propose going steady" asks the record and refuses, with anybody, for ever; and he is in no panel any more, so nobody can break up with him.
- Fix: before a household leaves town, a couple of which one stays is ended with EA's own break-up steps: the bits, the moodlets of the couple, the partner entry in the records. Both are "Ex" then. No liking is lost and nobody gets a moodlet for it. For a partner who dies abroad the entries and the bits in the travel records go.

## gonepartnerload

- Cause: the same records, written before this fix.
- When: A save in which a Sim cannot go steady with anybody any more.
- Fix: once, two minutes after a load: a Sim of this world without a partner, whose record names one who is dead (no playable ghost), or who is out of this world and has been struck off the list of people one can contact, as only leaving town does. The record is cleared. A partner who lives in another world and can be called is never touched.

## admirerswitch

- Cause: each day the alarms of an admirer (call, gift, love letter) ask whether one of the two is a Sim of the player. When none is, the admirer is ended for good, and he is only made at the first meeting.
- When: The player plays household B for one night. Back in household A no admirer ever calls, writes or sends a gift again, though the attraction is still there.
- Fix: when nothing but the player's choice of household is against it, the day is skipped and the alarm set again. For all of EA's other reasons (dead, gone, both in the household) the admirer ends as before.

## admirerreturn

- Cause: the admirers an earlier night with another household has ended stay lost.
- When: Every save in which more than one household has been played.
- Fix: once, two minutes after a load, the Sims of the played household get an admirer back for every attracted pair that EA would still allow one for. Two who shared a household for a while and live apart again get theirs back too.

## teenbffpet

- Cause: the birthday takes "best friend forever" away from the first one it finds and stops. Pets have the same bit, and the order is that of the first meeting.
- When: A teen with a family dog turns young adult: the dog is no best friend any more and the friend from school stays one. A pet whose bond the player made never chooses a best friend by itself again.
- Fix: at the birthday the human best friend is the one who goes. The pet stays, and its mark with it. Without a human best friend nothing happens. EA keeps the two apart everywhere else (`FindAndRemoveBFF(isPetBFF)`).

## attractivemet

- Cause: the start liking for Attractive (20) and for a Casanova or Slimeball (25) goes through the method that also marks the two as having met.
- When: Whenever any code asks for the pair. The stranger is in the panel at once, the "met" event is sent and the Charisma skill counts him as known.
- Fix: the start liking is given without the mark. "Met", the event and the count come with the first real talk. An unused entry fades and is dropped as every stranger is.

## Overlap

- **simler90's core mod** ends the partnership itself when a household leaves town or a partner dies abroad. `gonepartner` is not patched beside it (one line in the applied log); its repro reads NOBUG in both arms there. All other methods are EA's in that mod, or are wrapped without a copy (`IsValidRelationship` is not hooked here), so the other repros read BROKEN off and FIXED on with it and without it.
- `deadpartnerid` (#1300) clears records whose two Sims are both in this world. `gonepartner` is the case it leaves out; the two never touch the same record.
- `attractionalarm` and `ghostromance` (#1692) hook `IsValidRelationship`. `admirerswitch` hooks the three alarms around it and asks only when nobody is played, so the order does not matter. `attractioncallgate` hooks the call alarm too; both wrap.
- `datecallhours` (#1456) hooks `SetDateAlarm`, not used while the admirer pauses.
- #1785 hooks `BreakUpWithBetrayer`; `betrayalsaved` and `betrayalover` sit in its caller.
- `romancestate` (#1174) and `affairaccuse` (#1175) repair other marks of the same class.

## Looked at and left alone

- The same record problem for service Sims, roommates and Sims from the future who are removed while they are partners: rare, each has its own caller. Follow-up.
- `ShowTNSAndBreakUp` reads the body of the betrayer without a test: only when he leaves the world in the same moment. Follow-up.
- A lover who was never asked to go steady can marry somebody else: EA's rule, left alone.
- The notice about a faithful partner abroad has no name: EA has no name at hand there.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
