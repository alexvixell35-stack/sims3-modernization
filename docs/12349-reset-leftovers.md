# 12349: what a reset leaves behind, and a gym bonus counted twice

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/ResetLeft.cs`, checks `ResetLeftChecks.cs`
(`ResetLeftCheck run`, `result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceResetLeftHandlers.cs`. No tuning file changes.
Counters are would (switch off) / fixed (switch on) / errors. All hooks are always installed (`Fixes.Apply`) and read the switch per call.

## `spongebathreset` (default ON: EA bug fix; 117951-117953)

- **Player sees:** after a Sim was reset in the middle of a sponge bath, everybody who comes within 3 m of that sink in the same room gets "Disgusted" and likes the noted user of the sink less. It never stops, also when nobody washes there.
- **Cause:** the bath starts this effect on the sink and ends it only at its normal end. The clean-up after a reset leaves it out, and neither the sink's own reset nor a time limit ends it. The next bath forgets the old effect, so EA's code cannot end it any more.
- **Fix:** when a bath that had begun is cleaned up and its Sim is still noted as the sink's user, the effect ends and the note is cleared.
- **Untouched:** a running bath, and a bath that ended normally. A second bath cancelled in the queue had not begun and changes nothing.

## `gymathletic` (default OFF: it only takes a hidden bonus away; 117954-117956)

- **Player sees:** a Sim who learns Athletic on a gym lot trains at +100% there instead of +50%, and keeps +50% everywhere for life. Nothing in the game shows it.
- **Cause:** the gym moodlet Fit Atmosphere adds its bonus when it comes, also without the skill. Learning the skill adds it again if the moodlet is there. The moodlet takes it off once.
- **Fix:** the second share is taken off right after the skill is learned, and only if EA's method has added exactly that much.
- **Untouched:** the shares of the traits, and sums already too high in a save. They cannot be told from other leftovers.

## `fireworksreset` (default ON: EA bug fix; 117957-117959)

- **Player sees:** a Sim is reset on the way to "Launch several", and the other fireworks from his inventory are gone.
- **Cause:** EA takes them out before the walk. Only a failed or cancelled walk gives them back.
- **Fix:** after the reset EA's own step for a failed walk runs, if nothing was launched yet. If another Sim is on the way to launch the same firework, nothing is done.
- **Not covered:** a firecracker that is just being put down. EA's walk to that spot has the same gap for the firecracker itself.

## Downsides

- `gymathletic`: such Sims learn Athletic more slowly than today, which is why it is off.
- `spongebathreset`, `fireworksreset`: none found.
- Sinks already stuck in a save stay so; selling the sink helps. EA's classes are marked for saving, but it is not proven in game what a load makes of the effect, so nothing is healed after a load.
- For Sims nobody plays, the game destroys the returned fireworks, as after EA's own cancel.

## Overlap

- #1275 ends the effect when a sink is destroyed, in `GameObject.Dispose`. This one hooks the clean-up of the bath; no shared method.
- #1876 does the same as `spongebathreset` for effects around Sims (vomiting, howling). It does not list the sink. It and a fix in main also hook `InteractionQueue.OnReset`, as `fireworksreset` does; the hooks chain.
- The branch `fix/traitskilldouble` counts trait shares once. It hooks other methods and does not cover the moodlet.

## Repros

`spongebathreset-force`, `gymathletic-force`, `fireworksreset-force`; the queue `resets-1223` runs all three in one session. Off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. A line with "setup:" is no verdict.

`spongebathreset-force` is SIMULATED: no Sim walks to a sink or washes. The fields of sink and order are set as `SpongeBath.Run` sets them, EA starts the disgust, and
EA's `Cleanup` is called, as a reset does. That a Sim who then comes near gets Disgusted is read in code (the broadcaster is still live), not measured.

- `spongebathreset`: a resident takes EA's sponge bath at a new sink and is reset in the middle; another resident is put beside the sink for 15 Sim minutes (our number). Controls: a whole bath, and a second bath ordered and cancelled while the first runs.
- `gymathletic`: the test gives and takes the moodlet and teaches the skill through EA's managers; nobody walks to a gym. Control: the skill learned without the moodlet, which then comes and goes.
- `fireworksreset` needs Seasons and a grown-up of the played household. He walks about 12 m (our number) to a firework with four more in his inventory and is reset on the way. Control: the same walk cancelled.

Not covered: a real gym visit, launching from the inventory, a reset during the lighting, firecrackers, two Sims at one firework, saves with a stuck sink.
