# 12233: dictionary entries of ours that may be missing

2026-12-23. Decompiled game code and our own source. Built, **not run in game**.

Marks: **[verified]** = read in the code; **[inferred]** = follows from it, not checked in game.

.NET answers null when `IDictionary` is asked for a missing key. The game's Mono does not: its indexer calls
`Dictionary<TKey, TValue>`'s own, which throws `KeyNotFoundException` **[verified]**. A text search over ts3fixes and the agent
(same variable, no `Contains` in the 12 lines before) found seven such reads: six in ts3fixes, one in the agent. A read through
another kind of variable is not seen by that search.

| Place | Can the entry be missing? | What happened | Now |
|---|---|---|---|
| `CloudedIdentityUrn.cs` `CiIdleLeft` | yes | ghost up to a day late, silent | repaired |
| `CasExitSweep.cs` `CesSweep` | yes [inferred] | a false error count (2303), nothing else | repaired |
| agent `LeakCensusHandlers.cs` `LcCollDetail` | the entry is there, the lookup misses it | census detail stopped at that entry | repaired |
| `CompositorLeak.cs` `CmlGhostSweep` | no | - | unchanged |
| `OccultFix.cs` `OccAlarmOwnedBy` | no | - | unchanged |
| `SimResetAlarms.cs` `ResetHook` | no | - | unchanged |
| `WishContent.cs` `WcListenerKey` (test code) | no, with EA's wish data | - | unchanged |

No switch, no counter, no slot. No released hook body is touched: the two ts3fixes repairs are in helper methods.

## Repaired

**Urn ghost (`CiIdleLeft`).** Only with `kCloudedStableIds`, which is off by default. When an urn is paged out, the hours left on
its alarm are kept if it is EA's 24-hour idle alarm.
- How the handle goes dead: `AlarmManager.Simulate` drops a repeating timer whose callback throws, and `Urnstone.mGhostAlarm`
  keeps the handle **[verified]**. The daily spawn alarm is such a timer, so an error in EA's `GhostSpawn` before the ghost exists
  is enough. How often that happens is not known.
- What happened: the read threw, our catch answered "24 hours idle" without a count or a line, and at page-in the urn got an idle
  alarm for 24 hours less the time it was out. Its daily spawn alarm came only after that.
- Now: no entry means no idle time (-1), as for an empty list. The spawn alarm is made at page-in. EA itself would never bring that
  ghost back in the same session, because nothing makes the dead alarm again. The 24 hours stay for a read that really fails.
- The test is `Contains`, not `TryGetValue`: EA's timer class is private, so the table has no type we can name.

**CAS exit (`CesSweep`).** The list of windows is made first, then each is disposed. Destroying a window detaches its children, and
EA's `OnCustomDetach` takes those with `DisposeOnDetach` out of the same table **[verified]**; that the engine sends that event inside
the destroy call is **[inferred]**. A child later in the list was then missing, the catch around each window counted an error, and
the loop went on. The child was already cleaned up, so only the count was wrong. Now `TryGetValue`, and such a child is passed over.

**Leak census (agent, `LcCollDetail`).** It walks a table's keys and reads each value by its key. EA's tag and tooltip tables are
keyed by window, and a window's hash is its handle, which is 0 once it is disposed **[verified]**. The entry is still there, the
lookup misses it. That state is reachable: `OnCustomDetach` removes the window's event handlers before it disposes it, among them the
one that clears its tag **[verified code, result inferred]**. The error was caught and named in the answer (`error`), but every entry
after it was left out, so exactly the leaked ones made the census too small. `TryGetValue` would lose the value, so key and value now
come from the entry itself. New field `disposed_keys`; a disposed window is not asked for its parent.

## Left alone

- **`CmlGhostSweep`**: a removal could only take a child of the removed window along. A live entry gets into the list only when it has
  no parent, and for an entry that is no longer live no window is destroyed.
- **`OccAlarmOwnedBy`**: both callers first ask the same manager for the time left and go on only above 0. EA answers 0 for a
  missing handle.
- **`ResetHook`**: `keep` is filled only from `SraTimers`, which finds nothing unless the Sim is in that index, and nothing between
  the two reads changes it.
- **`WcListenerKey`**: the check has just registered both listeners under the events it asks for (docs/923 for "Is Full Moon"). A mod
  that gives the wish another event would make the check end with an error; the fix itself does not use this method.

## Test

`urnhandle-force` (queue `force-urnhandle-1223`) puts three throwaway alarms on a town urn, removes one and reads all three with
`CiIdleLeft`: the dead one must read -1, the idle control about 5, the daily control -1. It also says what the plain read gives in
the running game. The urn's own alarm is not touched. There is no switch, so there is no off arm in one build. It tests the read and
the page-in rule, not a whole page-out.

There is no forced repro for the other two: a window tree in the right order of the table, or a disposed window that kept its tag,
cannot be made reliably from a script.
