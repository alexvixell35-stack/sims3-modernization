# 12315: Proclaim Love answered late, the order offered for Sims far away, lecture watchers who left

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/ProclaimFix.cs`, checks `ProclaimFixChecks.cs`
(`<switch> check`, `<switch> result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceProclaimHandlers.cs`. No tuning value changes.
Counters are would / fixed / errors. All hooks are always installed (`Fixes.Apply`) and read the switch per call; they run before the body that is installed and call it.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `proclaimwait` | on | 116756 would / 116757 fixed / 116758 errors / 116765 no answer came | "Proclaim Love" goes on until the other Sim has walked over and answered |
| `proclaimaway` | on | 116759 would / 116760 fixed / 116761 errors | "Proclaim Love" lists only Sims who are on the lot of the megaphone |
| `lecturelisten` | on | 116762 would / 116763 fixed / 116764 errors | a Sim who stopped watching a lecture or the training posts is taken off the watcher list |

Slots 116753-116782 are reserved for this doc (`kCounterSlots` 116783). Used: 116756-116765. 116753-116755 (a fourth switch for the
sale of picked items) are not used: open PR #1863 (`sellscienceguard`) already covers it. The rest is spare.
"would" counts only with the switch off, "fixed" only with it on.

## proclaimwait

- Cause: EA's "Proclaim Love" lets the Sim proclaim for a fixed time (15 sim-minutes in the loop), then reads the answer of the other Sim. If the other Sim has not walked over and answered by then, the answer is taken as a refusal.
- What the player sees: the Sim is heartbroken as after a refusal, although the other Sim would have accepted a little later. When it happens: the reading comes after the megaphone's start animation and the whole proclaiming time. In r34 (proclaiming time cut to 2 sim-minutes) an answer in minute 14 after a walk of 38 m was still in time, so an ordinary walk across a lot is not enough. It takes a Sim whose running order is slow to end (out of bed, out of the shower), or a very long way.
- Fix: between the fixed proclaiming time and EA's reading of the answer our hook waits until the answer is there, then gives EA's method the right "rejected" (a refusal stays a refusal). It ends when: the answer is there; the listen order is no longer in the other Sim's queue (cancelled, reset, replaced); the other Sim is destroyed; the proclaimer has an exit reason (the player's cancel is tested every tick); or the limit is up. Once a sim-minute the order's own check (`UpdateLoop`) is called, as EA's loop does, so its own reasons to end (stress, fun) still count. A reset of the proclaimer ends the wait with the order.
- Limit: EA's own `kMaxSyncTime`, read from the game at run time (30 sim-minutes in the shipped tuning according to the lead, which we did not read ourselves; 40 as the default in the code), after EA's own 15. EA uses that number only on the listener's side. **Using it for the proclaimer is our decision**, not EA's.
- Counters: 116756 would (switch off: the wait would have been needed), 116757 fixed (switch on: the answer was there after the wait), 116765 no answer came (switch on; also when the answer and the end of the listener's order fall in the same moment).
- Default: on.
- Downsides: the order can take up to 30 sim-minutes longer. If no answer comes at all, or the player cancels, EA's old ending stays: the Sim is heartbroken as after a refusal.
- Other mods: only `HandleJealousSimReactions(bool)` is replaced by simler90's core (same signature); its caller `RunFromInventory` is not in that list, so our hook runs first and calls the body that is installed.

## proclaimaway

- Cause: the list of Sims for "Proclaim Love" has no test for the lot.
- What the player sees: the list also shows Sims who are not on the lot of the megaphone.
- Fix: the list keeps only Sims on the lot of the megaphone (the actor's lot when the megaphone is in the inventory). One pass over the Sim's relationships, the lot compared first, stops at the first hit. Inside a building the lot is the same, so such a Sim is listed. On a street both count as on the world lot, as in EA's own test. The menu test says false when nobody is there.
- Counters: 116759 would (switch off: a Sim elsewhere was in the list), 116760 fixed (switch on: a Sim elsewhere was left out). Only the list counts; the menu test counts nothing.
- Default: on.
- Downsides: with nobody suitable on the lot the order is missing from the menu and nothing says why (the megaphone has no tooltip text of its own; the stuffed animal's talk-through behaves the same). The test also runs when a queued order starts: if everybody suitable has left by then, the order is dropped without a message. If the chosen Sim leaves after the click, EA's old silent ending remains, as does the one when the other Sim's order can not be cancelled.

## lecturelisten

- Cause: a Sim who watches a lecture is put on the podium's watcher list and taken off it only at the normal end of watching. A reset (or any jump out) leaves him on the list, and the lecture's loop later cancels whatever he does then. The training posts have the same rule and the same cause: the jump gives the listed Sims EA's exit reason `StageComplete`, which is part of `ExitReason.Default`.
- What the player sees: a Sim who was reset out of a lecture is cancelled in his next, unrelated order, with no reason. Only when the microphone's feedback comes while that lecture still runs, or in a later lecture at the same podium.
- Fix: before the list is used (the lecture's loop, the training posts' prod of the watchers) everybody who is not running the watch order at this very object is dropped, double entries too. The running order counts as well as the head of the queue (a watch inside another order is kept). An old stale entry stays until then; old saves heal at the next lecture.
- Counters: 116762 would (switch off: a Sim who left was still listed), 116763 fixed (switch on: he was taken off).
- Default: on.
- Downsides: none known. Not fixed: a reset also skips EA's `UnregisterGroupTalk`; its effect was not read.

## Test

Repros `proclaimwait-force`, `proclaimaway-force`, `lecturelisten-force`; queues `force-proclaimwait-1223`, `force-proclaimaway-1223`, `force-lecturelisten-1223`; agent steps `proclaimwait_force`, `proclaimaway_force`, `lecturelisten_force`. Each runs off and on; result line ends in `verdict: BROKEN|FIXED|CONTROL|CANCELLED|NOBUG`, errors 0.

- proclaimwait: `late` (SIMULATED: an order of the test keeps the other Sim busy until minute 30: off BROKEN, romantic no; on FIXED, romantic yes), `near` (CONTROL, romantic yes, counters 0), `cancel` (on; the click on the queue on screen 25 sim-minutes in: order over within 15 sim-minutes, romantic no, megaphone back, listener free, "no answer" 1; CANCELLED).
- proclaimaway: `away` and `nobody` (off BROKEN, a Sim elsewhere is listed; on FIXED, left out; with nobody the order is not offered), `here` (CONTROL, both listed).
- lecturelisten: `left` (a watcher is reset and given another order; SIMULATED, an order of the test that lasts 45 sim-minutes and ends early for the same exit reasons as EA's loops; off BROKEN, it is cancelled by the lecture, on FIXED, it lasts its whole time; the watcher who stayed is cancelled by EA in both arms, which shows he was not dropped), `stay` (CONTROL).
- A line with "setup:" is no verdict. NOBUG with an "error ..." text means the set-up failed.

## Limits

- Run once (r34), without a verdict: the walk was over before EA read the answer, and the watcher who left was cancelled by the lecture but had reached his goal by then. Both cases use an order of the test now and have not run again.
- Not covered by a repro: the training posts (same rule, needs a horse); a refusal with the switch on (the other Sim has a partner); a listener who dies, leaves or is reset during the wait; a megaphone lying in the world.
- The late case uses a shortened proclaiming time (2 sim-minutes), not EA's shipped one.
- Our own numbers (EA gives none): the use of `kMaxSyncTime` as the proclaimer's limit; in the tests the other Sim busy until minute 30, EA's proclaiming time cut to 2 sim-minutes in the cases late and cancel (undone afterwards), the click in minute 25, relationship 90, the lecture's feedback chances set to 0 and then 1 at the measured moment, an order of 45 sim-minutes for the watcher who left.
- Conditions: University installed (megaphone, podium). proclaimwait and lecturelisten need an empty lot where nobody lives (proclaimwait: two free points 30-46 m apart); proclaimaway needs a furnished house where nobody lives.
- Other mods: nobody else hooks these methods in the branches of the open PRs we hold. Near by: `Podium.ReactLoopingToPodiumInteractions`, `Megaphone.RantAbout`, `TrainingPosts.TrainForRacingBase` are other methods, no chain.
- Siblings not built (read only by grep, not by code): the watcher lists of ping pong table, graffiti surface, whiteboard, holo computer, smart phone, surf area; `InventoryParent.Owner` without a null test in the high chair and the phones; the hospital's baby order has no lot test either (not read).

Load r37-big01 (2026-12-24): proclaimwait `late` off BROKEN and on FIXED, `near` CONTROL. `cancel` was not judged CANCELLED: the click came in minute 25, but EA reads the answer once more
after the closing animation (order over in minute 35), and the test had let the other Sim go in minute 30, so his yes came in time. That is EA's own rule and right for the player; the fault was in
the test. In case `cancel` the other Sim now stays busy until the proclaimer's order is over.
