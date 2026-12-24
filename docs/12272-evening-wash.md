# 12272: career clothes after an evening wash, and a bath that holds up everything behind it

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/Evenings.cs`, checks `EveningsChecks.cs`, repros
`ForceEveningsHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `selfemployedwash` | on | 115793 / 115794 / 115795 | a self-employed Sim is not put into career clothes after an evening wash |
| `bathwaiting` | on | 115796 / 115797 / 115798 | a bath the Sim chose himself ends once he is clean and work or an order waits |

115799-115822 are spare.

## selfemployedwash

- Cause: after a wash `Sim.GetOutfitForClothingChange` asks whether work starts in less than `kClothingChangeHoursBeforeWork` hours
  (shipped 3). A self-employed job has no start time: `Occupation.StartTime` is -1, and `SimClock.HoursUntil(-1)` is the time until 23:00.
- When: every shower, bath or sponge bath that ends between 20:00 and 23:00, unless the next action is sleep.
- Player sees: the Sim is in the "Career" category. If he has no such outfit, EA makes one from the everyday clothes of that day and keeps
  it. From then on the same old clothes come back every evening, also after the everyday outfit was changed.
- Fix: for a job without a start time (EA's own test in `Occupation.WakeupTime`) the question about work is answered no. EA's next steps
  follow: party clothes when a party is near, otherwise everyday.
- Not touched: jobs with hours, the butler, the Explorer role, and what a Sim wears for the job itself.
- Save: the fix writes nothing. Without it EA stores one career outfit per such Sim; that no longer happens through a wash. Outfits already
  made stay in the save as they are, because the player may have edited them. They are just not put on by the evening wash.

## bathwaiting

- Cause: `Bathtub.TakeBath.Run` gives an own-choice bath the rank of a player order. `GetBathTime` takes the longer of "until clean" and
  "until Fun is back at 0", and nothing in the bath looks at whether the Sim is clean. The bubble bath lasts for its Tranquil stage.
- Player sees: a bored Sim is clean after some minutes and stays in the tub for an hour or more; the way to work or a click waits.
- Fix: the bath ends as finished when all three are true: the Sim chose it himself, he is clean, and something waits behind it.
- "Clean" is EA's own test for ending a shower: `Motives.IsMax(Hygiene)`, for a grown mermaid her hydration (`Shower.DuringShower`).
- "Something waits": an action in the queue that is not the Sim's own choice and has at least the rank of a player order. That is what work,
  school, a ride and the player's clicks have.
- Never: before he is clean, not even for work. Never a bath the player ordered. Without anything waiting EA's long bath stays.
- Bubble bath: ended this way it gives no Tranquil moodlet, because its Tranquil stage is not through. EA would give it at any good end.
- Save: nothing is written.

## The same pattern elsewhere

Only an action that gets the rank of an order can hold up an order. EA does that in these places:

- Shower, outdoor shower, dance shower: end when clean. All-in-one bathroom: ends when Hygiene is full.
- Hot tub: gives its rank up (`LowerPriority`), so an order ends it. Massage table and foot massage chair: never raise their rank.
- Sleep has the pattern and is `workwake` (#1801). Meals and snacks also raise their rank; their ends were not read.

## Blocked beds: looked at, nothing built

`GetOutOfBed.Run` returns false when both sides are blocked. `InteractionQueue` then tries again a few times, finds the same step in its list
and drops the waiting order, with a route failure animation. EA first pushes away Sims who stand in the way. So the order is lost as with any
other blocked way. Trying again would meet the same blocked sides.

## Overlap

- `bathpjpick` (#1547) and `outfitofflotstale` (#1546) hook `GetOutfitForClothingChange` too. All call the body that was there before; they
  look at different answers (sleepwear, leaving the lot) and stack in any order.
- simler90's core mod replaces `Sim.GetCategoryAndIndexToUse`, not the method hooked here, and nothing in `Bathtub`
  (docs/data/mod-method-diff.csv).

## Repros

`<switch>-force`, queues `force-<switch>-1223`.

- `selfemployedwash-force` asks EA's own question at 21:00 for an NPC who has a copy of a self-employed job for that moment. No clothes are
  changed or made. Needs Ambitions.
- `bathwaiting-force` is SIMULATED: in one command it calls EA's step during a bath (`Bathtub.TakeBath.DuringBath`) for a clean NPC with a bath of his
  own choice and an order behind it in his queue. Off: the step does not end the bath; on: it does. He is not in a tub, and everything is taken back.
  That EA lets such a bath last until Fun is back at 0 is read in EA's code, not measured.
