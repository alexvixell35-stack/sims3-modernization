# 12274. Opening hours and the velvet ropes (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BarHours.cs`, checks in `BarHoursChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes and no number of our own. All code claims are [verified, decompiled],
all values are from the shipped XML, unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `werewolfhours` | on | 115853 / 115854 / 115855 | the werewolf bar closes at the hour its own sign gives |
| `bribekickedout` | on | 115856 / 115857 / 115858 | a Sim who was thrown out gets in after a paid bribe or a yes to "Ask to get in" |
| `jamstereohours` | on | 115859 / 115860 / 115861 | playing an instrument at night does not start the speakers outside their hours |

115862-115882 are spare. `partystaff` was looked at and not built, see the end.

## werewolfhours

The game has two tables of opening hours. For the werewolf bar (Supernatural) they differ: bar table 10 to 3, venue table 7 to 1.

| Who asks | Table |
|---|---|
| open or closed (`Lot.GetHoursOfOperation`, `Lot.IsOpenVenue`): visits, autonomy, doors, routes, lamps, jukebox | bar table first, venue table only for places without bar hours |
| sign and map (`VenueMapTag`, `ShellMapTag`, `Lot.GetHoursOfOperation()`) | bar table first |
| bartender (`BarAdvanced.GetRoleTimes`) and bouncer (`VelvetRopes.GetRoleTimes`), both through `Bartending.GetRoleTimes` | bar table |
| community speakers, happy hour, food trucks, closing helper of the bars (`BartendingVenueHelper`) | bar table |
| **closing helper of the venues (`VenueFlowUtility`)** | **venue table** |

- Decision: the bar table. It is the one EA's own open/closed answer uses, and the map, the bartender and the bouncer follow it too. One reader stands alone.
- What the player sees: at 1:00 lights, music and bar noise go off, everybody inside loses his actions and is sent out, the player's Sims and the bartender too, while the sign says open until 3. The lot still counts as open, so others keep coming in and are sent out again, every 7 minutes. At 7:00 the lights go on although the bar opens at 10.
- Fix: the venue helper takes its two hours from the bar table when the place has hours there, in the order `Lot.GetHoursOfOperation` uses. Its own steps (last hour, closing, sending out) stay. The rule is general, but of all shipped places only the werewolf bar has two different entries: for the other nine that are in both tables the hours are equal and nothing changes.
- The helpers read the hours once, when the world starts. If the settings are read later than that (first world load), a helper with other hours is started again: its alarms are removed and EA's `Initialize` runs, which opens or closes the place for the time of day as at each load.
- Without the bar table (neither Late Night nor Into the Future installed) all readers use 7 to 1 and nothing changes.
- With equal hours both helpers act at 3:00, as they do at the other nine places. The venue helper does not spare the bartender then, 15 minutes before his shift ends. That is EA's behaviour there and stays.
- Not looked at: how many townies the bar draws after 1:00.
- Not save-relevant: the alarms are never saved.

## bribekickedout

- Cause: `SocialCallback.BouncerBribeSuccess` takes the money, puts the Sim on tonight's list of these ropes and sends him in. At the ropes `DoesSimHaveLimitedAccess` refuses a Sim with the moodlet Kicked Out (240 minutes) before it reads that list. He is stopped and sent back to the same bouncer.
- EA's text for the paid bribe: "Simoleons speak louder than words. In you go."
- Fix: when EA says no, the Sim has Kicked Out, is on tonight's list and offered at least the price of these ropes, the answer is yes. Both facts are EA's own records on the ropes; they are saved with them and cleared at closing time. Friends in his group may follow him, by EA's own rule for groups.
- "Ask to get in": a yes (`BouncerAskToGetInSuccess`) puts him on the same list, tells him to go in and sends him to the ropes, and he is refused in the same way. That yes now counts too. EA keeps no record of it apart from the entry, and a Sim who sneaks in gets the same entry for a moment, so the hook looks at the order: while he asks, EA's callback asks the ropes once more and gets the no, then it adds an entry. Only an entry added that way counts, at these ropes and for this throwing out.
- The yes is kept in memory only. After a load he has to ask again; the paid bribe is EA's own record and is saved.
- Hacking the guest list on a computer and a band's gig put a Sim on the list too. With Kicked Out they do not help, as today.
- Unchanged: the moodlet stays and still counts at every other club. A bribe that fails costs what EA has it cost today. The chance of a yes and sneaking in stay as they are.
- Decision of the player: the bribe and the yes count.
- A case to know: who pays, is then thrown out for an earlier sneaking in, and comes back the same night does not pay again.
- **Open, not changed: ropes set to "owner and workers".** They take a bribe when the owner has set a price, and refuse anyway. The owner's setting must stay, so the bribe would have to be free or not on offer. Not built:
  - `CanSimEnter` says no before it asks the method swapped here, so it needs new swaps: the test of the bribe in the menu (`BribeBouncer.Definition.Test`), or the payment.
  - EA's nearest case gives no clear answer. Where the owner takes no bribes at all, the bribe is still in the menu, the bouncer says he does not take any, and the money is gone (`BouncerBribeFailure` charges first). Only hacking the guest list is not offered unless the ropes are on "limited" (`GetIntoVeneuTest`).
  - "Ask to get in" at such ropes can end with a yes and a refusal as well. No money is lost there.

## jamstereohours

- Cause: `StereoCommunity.RequestToggleEnable` pauses the speakers of a lot while somebody plays an instrument (`BandInstrument.DoPlayLoop`) or a hired dancer performs to a normal stereo (`DancerServiceSituation`), and starts them afterwards. The start asks for lot, setting and other players, but not for the hour. The other automatic starts do (`AutoTurnOnOrOffDependingOnStateAndTime`, the alarm).
- What the player hears: after a guitar in the park at 1:00 the speakers play on until the next closing hour, about 23 hours later. Hours: 9 to 24, in bars those of the bar.
- Fix: after such a pause the speakers start only inside their hours (EA's `IsOnHours`). The next opening hour starts them as usual.
- The player's order counts: speakers he turned on at night, before the instrument, start again afterwards. Which ones were on is kept in memory only. After a load in the middle of a song they stay off, as EA turns them off at each load outside their hours anyway.
- Not save-relevant.

## partystaff: not built

A started bachelor party keeps a bar open until 6 (`TryGetHoursOfOperationExtended`), but bartender and bouncer end their shift 15 minutes after the normal closing hour and the community speakers go off at that hour. The facts are certain, EA's intent is open. It is not a few lines:

- The end of a shift is an alarm that is set once and saved with the role (`Role.SetupAlarms`). Holding it back needs a second end: at 6, and earlier when the party ends earlier.
- That second end has to survive a save. If it is lost, the bartender stays on duty until the next night.
- `Role.EndRole` also runs when a Sim loses the job (`RemoveSimFromRole`) and must not be held back then; `Bouncer` overrides it.
- The speakers have their own alarm and need the same rule.

If it is wanted, it is a change of its own, default off, with a save test.

## Overlap

- simler90's core mod replaces none of the methods swapped here (`docs/data/mod-method-diff.csv`). It has its own `VelvetRopes.EmergencyExit.Run` and `BouncerBribeFailure`, which are not touched.
- #1754 `venueorders` stands around `VenueFlowUtility.Close`, `barcloseorphan` (on master) on the bars' helper: other methods.
- #1707 `ropesstaff` swaps `VelvetRopes.CanSimEnter`, which asks the method swapped here; `bribepaid` is the event of an unpaid bribe. #1824 `ropesgroup` and #1754 `ropesresume` work after the answer. #1826 `clubchoice` asks `DoesSimHaveLimitedAccess` and gets the new answer.
- #1719 `jamstereofree` clears a count of players that nobody stands behind (`AutoTurnOnOffEnabled`). Another method, both fit together.
- #1887 (bartender's way to the bar), #1880 (unseen drinks), #1957 (jukebox) and `fix/speakers1223` (wall speakers) swap none of these methods.

## Repros

`werewolfhours-force`, `bribekickedout-force`, `jamstereohours-force`, queues `force-<switch>-1223`. Off arm and on arm by the runtime switch.

- `werewolfhours-force` sets the alarms of the bar's helper again with EA's `Initialize` and reads the closing hour from the alarm. Off: 1, the sign says 3. On: 3. It does not wait for the night. Needs Supernatural and Late Night.
- `bribekickedout-force` (SIMULATED, all in one command) makes new ropes and an NPC from a community lot count as on that lot, makes him the bouncer for the moment of the test, gives a Sim of the household Kicked Out and lets him pay the lowest bribe. Then the list is cleared, he is thrown out again, and EA's callback for a yes to "Ask to get in" runs, with that social put in as the running one. Off: refused both times, the money is taken. On: may enter both times. Controls: without a bribe he is refused, without the moodlet the bribe works, an entry on the list without asking does not let him in. It asks EA's rule; nobody walks through the ropes.
- `jamstereohours-force` moves the hours of a lot's speakers so that now is outside them, then pauses and releases them as an instrument does. Off: they start. On: they stay off. Controls: inside their hours they start again, and so do speakers that were on at night by an order.

## Another save in the same session

The list of speakers the player had switched on is emptied when the world is left, so an order given in one game no longer starts speakers outside their hours in another. Read in the code, not tried in the game.
