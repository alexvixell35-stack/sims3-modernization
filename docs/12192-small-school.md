# 12192. Days until finals, empty field trips, and overheard phone calls (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallSchool.cs`, checks in `SmallSchoolChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Finals.** The clock is set to Monday 8:00 on arrival, and that Monday is day 1 of the trip. The first Sunday is therefore always day 7. Only the tooltip of the career panel and the notice about the first course read the number.

**Field trip.** After the start EA's trip looks for an adult, cancels his orders, fills his needs and sends him to the school. On his arrival the list of pupils is filled up with others who are at the school, and the bus is ordered.

**Phone calls.** EA's own comment on the points for a phone call names a Sim who is at home with other household members. For romance that is seen, EA already asks for the same room, a distance (`kRomanceVisibilityRadius`) and no toddlers.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `finalsdaysunday` | on | 112950 / 112951 / 112952 | the days until finals on the first Sunday of a two-week term are 5, not 12 |
| `fieldtripempty` | on | 112953 / 112954 / 112955 | no field trip is started when no child of the household comes along |
| `phonewitness` | on | 112956 / 112957 / 112958 | a call to a lover is overheard only by somebody awake, old enough and near, at home |

112959-112999 are spare.

## finalsdaysunday

- Cause: EA takes the days from today to Friday and adds a week up to day 7 of the term. A term starts on a Monday, so day 7 is a Sunday; Sunday counts as the first day of the calendar week, so the week is added once too often.
- When: The first Sunday of every two-week term. The tooltip goes 11, 10, 9, 8, 7, 6, 12, 4. The exam and the end of the term are not affected.
- Fix: on a Sunday that is day 7 of the trip, the week EA added too much is taken off again. All other days, and terms of one week, keep EA's number.

## fieldtripempty

- Cause: at the start of a trip EA takes every child who is not at school off the list, and makes the trip without asking whether anybody is left.
- When: A field trip was allowed and all children concerned stay away from school that day. A random adult in town loses his orders and is sent to the school, up to four other pupils are taken out of class, and the bus is ordered, for a trip nobody of the household is on.
- Fix: before the trip starts, EA's own question (is at school, or on the way there) is asked for each child on the list. When nobody is left, the children get EA's message that they missed the trip and the plan is cleared, as EA does at the end of its method. With at least one child at school EA's method runs alone.

## phonewitness

- Cause: after a call EA asks only whether anybody of the household is on the same lot. A baby, a sleeping Sim and a Sim three floors up count, and out in the streets, which are one single lot, a Sim at the other end of town counts too.
- When: Calls between lovers in a full house, also at night when all sleep. The romance becomes more visible, and with it the accusations and the reputation.
- Fix: a call counts as overheard when the caller or the one who is called is at home and somebody of the same household is in the same room, within EA's own distance for romance that is seen, awake, and a child or older. EA's method then runs with its own points. When only others are on the lot, no points are added. This makes a secret romance easier to keep in a full house. It also means that a call from the park or the street never counts, even beside the spouse: EA's text says "at home", EA's code did not ask it.

## Overlap

- `fieldtripend` (#1875, branch fix/schooltrips1222) ends trips that stay open after school. It hooks no method that starts a trip, and this branch hooks none that ends one, so both can be on in any order. `fieldtripempty` keeps empty trips from starting; one that is already open in a save is ended by `fieldtripend`. Both branches touch the same shared lists (switches, counters, docs), so the second one to be merged needs the usual merge there.
- `ComboRabbitHole` (main) hooks the creation of a trip, and `fieldtripadult` (main) the search for the adult. When this fix stops a trip, neither is reached.
- simler90's core mod changes none of the three methods.

## Looked at and left alone

- A term that really never ends (the day counter of the trip stands still) is another fault, and is not changed here.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
