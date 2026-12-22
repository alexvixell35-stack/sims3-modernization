# 2195. Plumbot face and unique-object claim listeners after a save is loaded (plumbotclaimload, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `plumbotclaimload` (tuning `kPlumbotClaimLoad`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/PlumbotClaimLoad.cs`, shared helper `LoadRelisten.cs`, check
`Fixes.PlumbotClaimLoadCheck run|pass|result` (`PlumbotClaimLoadChecks.cs`).

**With this switch on, two things keep working after a save and load:**

- A Plumbot's face effect follows its mood again, and goes back to the mood face after a conversation.
- A claimed unique object (World Adventures rewards such as Pangu's Axe) passes to another household member when its
  claimant dies.

In the unpatched game both stop after the first load.

## What EA does

Common ground: [verified, decompiled `EventTracker`] `EventTracker.PreWorldStartup` builds an empty tracker at every
world load; a saved `EventListener` is alive after a load only if load-time code registers it again.

### 1. Plumbot face

- [verified, decompiled `OccultRobot`] `SetupSimHandlers` subscribes `MoodManager.RobotMoodChanged` and registers the
  `kLeftConversation` listener in one block, guarded by `mLeaveConversationListener == null`.
- [verified] `mLeaveConversationListener` is a saved field. `MoodManager.RobotMoodChanged` is `[Persistable(false)]`.
- [verified] `Sim` startup calls `OccultManager.SetupSimHandlers`, which calls this method. After a load the field is set,
  so the block is skipped: no mood subscription, no conversation listener.

### 2. Unique object claim

- [verified, decompiled `UniqueObject`] `Claim(sim)` sets `mEventListener = AddListener(kSimDied, EventTracker_SimDied,
  sim)`. The callback hands the claim to another Sim of the household when the claimant dies.
- [verified] `mEventListener` is a saved field. `UniqueObject.OnStartup` adds the item component and three static event
  subscriptions; it does not register the listener. No other load-time code does.

## Fix

1. **Plumbot**: a swap of `OccultRobot.SetupSimHandlers`. Before EA's body, a saved listener that has not completed and
   is not in this session's tracker is dropped from the field. EA's own block then runs and makes both subscriptions
   again. If EA's other conditions fail (no face effect name, no mood manager) nothing is subscribed, as in vanilla.
2. **Unique object**: a `World.OnWorldLoadFinishedEventHandler` pass over every claimed `UniqueObject`. A saved listener
   that is not in the tracker is registered again with EA's own `EventTracker.AddListener(EventListener)`.
   - Why not in the object's startup: the tracker files a listener under its Sim's object id (`EventListener.Key`). That
     needs the claimant Sim in the world. Filed under 0 it would fire on any Sim's death and remove itself.
   - A listener whose claimant is not in the world (key 0) is left alone.
   - [inferred] `Queries.GetObjects<UniqueObject>()` also returns objects in inventories; the forced repro uses an
     out-of-world object and will show it.

Details:

- Shared helper `LoadRelisten.cs` (`LrStale`, `LrReadd`): `permazombiemoon`'s `PzRearm` rule plus "a listener was saved
  and has not completed". Same file as in `buffloadlisten` (docs/2171) and `sneakoutload` (docs/2180).
- With the runtime switch off both parts only count (`would`).
- The swap and the handler go in only when the switch is on at load.
- Scope: all Sims, household included. EA's own logic; no teleport, fake or save change.
- Save data: nothing new is saved.
- Cost: one test per Plumbot startup; one pass over the world's unique objects per load (a handful).
- Unbounded worlds: the pass is over one object type, once per load.

## Counters

| Slot | Meaning |
|------|---------|
| 29400 | Plumbot handlers set up again after a load |
| 29401 | unique-object claim listeners registered again |
| 29402 | would: a dead listener seen with the switch off (left dead, as vanilla) |
| 29403 | errors (also: a field not found at install) |

## Overlap

`plumbotfacelistener` (FutureLogic.cs) hooks `OccultRobot.OnConversationLeft` for a different bug; it does not touch load. Both
can be on. No NRaas or simler90 code was used.

## Not fixed here

Autograph and vaccination sessions keep a `kLeftConversation` listener that is also not registered again. The code does
not prove a stall: the callback only queues go-home for a Sim that was already served, and the session does not wait on
it. Left as a lead.

## Proof status

Forced repro `plumbotclaimload-force`, queue `tools/harness/queues/force-plumbotclaimload-1222.json`. The agent step
`plumbotclaimload_force` creates a Pangu's Axe out of the world, claims it for an NPC with EA's `Claim`, takes the
listener out of the tracker while the field keeps it (the state a loaded save holds) and runs the fix's world-load pass.
Off must show the listener dead and `would` 29402 up; on must show it registered and `fixed` 29401 up; errors 29403 at 0.
The trigger is the fix's own pass because EA has no load-time call for this listener; the step reads the tracker with
EA's `ContainsListener`. A real save and reload is not part of the repro: it adds two full loads per arm and needs the
axe in the test save. The Plumbot half is not forced: the test save has no Plumbot.
Built from code, not yet run in game.
