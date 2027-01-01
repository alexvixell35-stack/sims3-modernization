# 8402. Time portal, time statues and meteor storm (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TimeTravelFixes.cs`, checks in `TimeTravelFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `portalimmuneeach` | on | 71060 / 71061 / 71062 | the reward Portal Immunity protects its owner also when another Sim leads the trip |
| `embracingdone` | on | 71063 / 71064 / 71065 | a Sim who has outgrown "Embracing the Future" does not get it again at each arrival |
| `statueproxyload` | on | 71066 / 71067 / 71068 | the bronze figure of a time statue can be clicked after a load |
| `statueholdergone` | on | 71069 / 71070 / 71071 | a time statue whose record holder no longer exists gets a new holder instead of an error |
| `stormjigleak` | on | 71072 / 71073 / 71074 | a lightning bolt of a meteor storm leaves no invisible object behind |

71075-71089 are spare.

## portalimmuneeach

- Cause: TimePortal.Arrive asks only the leader of the trip for the reward trait and then gives the same sickness to every companion.
- When: A Sim who paid for Portal Immunity still arrives sick when somebody else clicks the portal. Time Paradox Sickness can end in death.
- Fix: the sickness of an arrival is refused for a Sim who has the reward trait. The roll itself is not changed: when the immune Sim leads the trip, still nobody gets sick, as before. The later stages of Time Paradox Sickness, for a Sim who caught it before he bought the reward, are left alone.

## embracingdone

- Cause: the skill takes the moodlet away at the level kEmbracingBuffRemoval, but the arrival gives it up to and including that level.
- When: With EA's tuning this is level 10: the master of the skill is "new to the future" again on each trip.
- Fix: at that level and above the moodlet starts as in EA and ends in the same moment, the way the skill ends it. The skill bonus is as before.
- Repair: the moodlet used to be refused before it started. Its start is the only place where EA notes the future as visited and sends the events for the memories of the trip and for the lifetime wish "Made the Most of My Time", so a Sim with the full skill missed them. Now all of them come. The people of the future do not react to this Sim as to a visitor from the past, since that ends with the moodlet. (1 Jan 2027, proven in game, run solo-1730r)

## statueproxyload

- Cause: the menu of the figure (View, Read Inscription, Refer to Almanac) is added only when the statue is built on arrival, and menu entries are not saved.
- When: Save in Oasis Landing and load: the figure has no menu any more, only the pedestal under it.
- Fix: one sim-minute after a load, each figure without those entries gets EA's own ones. On an arrival EA has put them on by then, so nothing is added twice.

## statueholdergone

- Cause: a new record holder is made only when the id is empty; an id that finds nobody is used as it is, and the name, description, perk and inscription read a null.
- When: The holder was deleted, or his small record was cleaned away. The tooltip of the statue and the almanac page then throw an error each time.
- Fix: the lost id counts as an empty place, and EA makes a new holder for it. If the time traveller, on whom the Time Keeper statue falls back, is gone too, that statue gets a holder in the same way as the other four.

## stormjigleak

- Cause: MeteorShowerLightningCallback makes a SocialJigOnePerson for its search and never destroys it; the impact and the plain meteor destroy theirs.
- When: A bolt falls every 0.75 to 2.5 minutes of a storm, so a storm leaves about six objects. They are saved. Storms come in the dystopia and from the astronomer's "Check Alignment".
- Fix: the object is destroyed as soon as the bolt has its place. Objects that older storms left in a save are handled by a separate branch (`stormjigsweep`).

## Overlap

- `BuffManager.AddElement(BuffNames, Origin)` is also hooked by fix/motivetrigflip; both call the original. This hook compares the origin first, so other moodlets cost one comparison.
- `cloudedtimestatue` works on the same statues for lots that are not loaded; `statueproxyload` uses its two read-only helpers.
- simler90's core mod changes none of these methods (docs/data/mod-method-diff.csv).

## Looked at and left alone

- Two banned quests at once in `TimePortal.CheckOpportunities` (an error on the second `Add`): cannot happen. All ten are special opportunities, and a Sim holds one of those at a time.
- `TimeKeeperRecordData.OnFutureChangedListener` tests its Sim for null after use: the event is always sent with a Sim. Latent only.
- The used nanite terrarium of "Clean with Nanites" and the other used-up items: already fixed in fix/useditems (`useditemleak`, `fairydustdestroy`); the hidden training broom in fix/alienufoonce.
- `FutureSkill.MergeTravelData` losing the count of synthesized meals: already in #1420 (`tripmergefields`).

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
