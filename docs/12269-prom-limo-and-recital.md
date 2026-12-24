# 12269. The prom limousine after a move, and a recital without a family (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PromRecital.cs`. No tuning value changes, no numbers of
our own. All lines about EA's code are [verified, decompiled] unless they say otherwise.

| Switch | Default | Counters (would / fixed / errors) |
|---|---|---|
| `promlimoaddress` | ON (EA bug fix) | 115703 / 115704 / 115705 |
| `recitalalone` | ON (EA bug fix) | 115706 / 115707 / 115708 |
| `recitalfamily` | OFF (open question, see below) | 115709 / 115710 / 115711; an error in the shared hook counts in 115708 |

## promlimoaddress

`PromSituation.AddAlarmsAndCarpool` orders the limousine on the day of the announcement and stores the home of the played
family of that day as the start of the ride. The riders are looked up when it sets out (`GetSimsRequiringCarpool`): the teens
on the home lot of the family that is played then. When the family has moved in between, or the player went on with another
household, the car drives to the old address. Nobody there is on the list; the teens of the played family get "get in" for a
car at another house, and without the change into the prom outfit, because EA does that only for a pickup at home.

Fix: just before the pickup (`CarpoolData.DoPickup`) the start of the prom's ride is set to the home of the family that is
played now. Only the prom's own order is touched: it is the one that asks `PromSituation` for its riders. Without a home, or
at the right address, nothing changes.

### Who gets a limousine, and who doesn't (EA's rule, unchanged)

- There is one limousine, for the household that is played on the day of the prom. Every teen on its home lot at the pickup
  is on the list, also a visiting one, for example the date EA sends over beforehand (`OnPushDatesToActiveHousehold`). A teen
  of the family who is somewhere else is not on the list.
- A household the player has left gets no limousine, also when it was the one that got the announcement. Its teens are
  townspeople now: `PushAllNpcTeensToLocation` sends every teen in town who is not played to the prom on their own way. Left
  out are boarding-school pupils and the dates of played teens.
- The switch does not change either point. It only corrects the address for the household that gets the car anyway.

### In the save

The start of the ride is a field EA saves with the scheduled ride. The fix writes another lot's id into it, nothing new.
Without the mod the save loads the same, with the corrected address. EA orders a new ride for each prom. Save test:
`promlimoaddress-save`. It has to pass before the merge.

After a load EA has lost the running prom itself (another fault, not touched here). The ride is saved and still comes.

Siblings: the bus for a visit after school and both field trip buses are ordered at the moment they are used, so they
cannot have an old address. Job and school carpools after a move were not checked.

`promcarpool` (docs/571) removes the ride after the prom: another step, no conflict.

## recitalalone

"Attend recital" is the only order built on `VisitRabbitHoleSynchronizedWithBase`. Its `Run` ends at once when the list of
those who come along is empty. `AttendRecital.AddFollowers` fills the list with the other Sims of the household who are in the
world; pets don't count. For a teen who lives alone, or whose family is away, the order vanishes without a word, every time, and
the recital runs out.

Fix: when the list is empty, the Sim's own name is put on it. EA's `Run` takes the Sim's own name off the list again before
the Sim sets out, so the rest runs as EA wrote it, with nobody to wait for. The list holds ids, as EA's does; nothing new is saved.

## recitalfamily (OFF)

`AddFollowers` has no test for age, so babies and toddlers are on the list too, get the order to go to the school, and the recital
can wait for them (shipped: up to 60 minutes). With the switch on they are left off the list. If nobody else is left, the Sim
goes alone.

It is OFF because nobody is chosen to stay with them: all adults go to the recital and the toddlers stay behind alone. Whether a
sitter comes or an adult stays home is a decision for the maintainer. Whether a toddler really gets to the school was not
looked up.

Pets are not called: `Household.Sims` holds people only (`SimList`, by age mask), pets are in `Household.Pets`. The lead that said
so was wrong.

## Forced repros

| Repro (queue `force-<switch>-1223`) | What it does | Off | On |
|---|---|---|---|
| `promlimoaddress-force` | makes a teen, lets EA announce a prom, sets the start of its ride to another house (in place of a move) and runs EA's pickup | drives to the old address True | False |
| `recitalalone-force` | makes a teen in a household of her own at the school, gives her the recital and EA's order to attend it | the order is dropped True | False |
| `recitalfamily-force` | makes a teen, an adult and a toddler and reads who is called along; nobody sets out | the toddler is called True | False |

`promlimoaddress-save` (queue `promlimoaddress-save-1223`): the pickup with the fix on, a save while the limousine is on its way, a
load. Good: one prom ride from the home of the family before and after, no script error.

A line that begins with "setup:" is no verdict.

## Overlap

simler90's core replaces only `PromSituation.HasNoDateOrDateIsNotPartner` in these classes; players with it have the same three
faults. No other switch hooks these two methods.

Game run of 2026-12-24: no verdict, faults of the tests. `recitalalone-force`: the test teen was gone when the answer was read; now EA's order is
made and its list of guests is read in the same step (SIMULATED, nobody walks). `promlimoaddress-force`: the save had a prom announced already;
it is set aside for the test and put back.
