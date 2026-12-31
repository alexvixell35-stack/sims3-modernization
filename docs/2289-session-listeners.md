# docs/2289: an autograph session and a genie stop listening after a load (`sessionlisten`)

ts3fixes `SessionListeners.cs`, switch `sessionlisten` / `kSessionListen`, on by default.

## What happens

Every load starts with an empty `EventTracker`. A saved `EventListener` has to be registered again. Three owners register theirs only when they
begin. [verified, decompiled]

| Owner | Listener | After a load |
|---|---|---|
| `AutographSessionSituation` | `mLeaveConversationListener` | no more fans go into the building (300 simoleons each) |
| `VaccinationSessionSituation` | `mLeaveConversationListener` | nobody is sent home after a talk |
| `GenieLamp` | `mGenieSocializingEvent` | talks no longer count: the genie goes back 30 sim minutes after the last talk before the save |

simler90's core changes `AutographSessionSituation.OnConversationLeft` (only fans who have their autograph count) but does not register the
listener after a load. The fix is needed with that core too.

## The fix

When a world is loaded, each saved listener is registered again once (`LrReadd`, `LoadRelisten.cs`).

## Test

Repro `sessionlisten-force` (`Baseline-BP-Spring`, Steam 1.67): one save with a genie out and an autograph session. After each load the test sends
EA's own events: one talk with the genie, and 12 ended talks with fans who have their autograph. EA's 30 % chance per fan is set to 100 %.

| Switch | The lamp noticed the talk | Fans who went in | Verdict |
|---|---|---|---|
| off | no | 0 of 12 | `verdict: BROKEN` |
| on | yes | 12 of 12 | `verdict: FIXED` |

The vaccination session was not run. It uses the same code.
