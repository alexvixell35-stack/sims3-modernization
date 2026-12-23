# 12314: naps on a lounge chair and in a rocking chair

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/NapSleep.cs`, repro steps
`mods/ts3agent/src/plugin/Handlers/ForceNapSleepHandlers.cs`. No tuning value changes. Counters are would / fixed / errors.
The hooks are always installed and read the switch per call. `rocknapdone` is OFF by default, so its hooks are only in a package built with it on.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `loungenapsleep` | on | 116733 would / 116734 marked / 116735 errors / 116736 taken back at the end of the nap / 116737 taken back in the queue's clean-up / 116738 kept out of a save | a Sim who naps on a lounge chair or in a rocking chair counts as asleep, as on the sofa |
| `rocknapdone` | OFF | 116739 would / 116740 fixed / 116741 errors | a rocking chair nap that is broken off gives no "Rocked to Sleep" moodlet and does not fulfil the nap wish |

116742-116752 are spare.

## loungenapsleep

- What the player sees today: a Sim napping on a lounge chair or in a rocking chair is treated by the game as awake. People chat him up, his bladder and fun fall at the waking rate, and the night speed does not start while he naps.
- Fix: he counts as asleep for the nap, as on the sofa, the beach towel and the pool lounger. Every end of the nap (done, cancelled, reset, Sim taken out of the world) takes the mark back; this is done with the switch off too, so turning it off in the middle of a nap leaves nobody marked.
- Downsides, all as on the sofa: he drops out of a group outing, loses the Enlightened moodlet, a burglar may come, the lights in the room go off, and he is not called to meals. Meal calls, dates and stay-over invitations leave him out like any sleeper. Other fixes of ours that act on sleepers (night speed, wake-up at the alarm clock, wake for work) treat him like the sofa napper, by code reading only.
- The mark is never written into a save. After a load the loop of the nap sets it again.

## rocknapdone (off)

- What the player sees today: when a rocking chair nap is broken off, the Sim still gets the Rocked to Sleep moodlet and the nap wish is fulfilled. The other nap places do not do that.
- Fix: no moodlet and no wish for a broken-off nap. A whole nap is unchanged.
- It is off because it takes away a moodlet the player gets today. The rocking chair needs Generations.

## Saves

Only when a save made during a nap is loaded: the burglar check and the fell-asleep event happen once more, and the hours asleep count from the load.

## Limits

- Not tested in game. Read only in code, not seen.
- Our own numbers: none in the fix. The repro waits are only upper limits; a whole nap is the game's own 120 Sim minutes, about 2 real minutes at speed 1 (an estimate).
- In the off arm the forced reset aborts the body, so `would` counts 4 of the 6 naps; in the on arm `fixed` is 6.
- The test assumes that the nap order makes the Sim sit down by himself; if not, the line says "the nap never began", which is no pass.
- Hook on `InteractionInstance.Cleanup` is shared with `cleanupvfx` and `alarmteardown2` (`B12CvHook.CleanupHook`); a test merge with open branches that patch it is in the PR text.

## Test

Repros `loungenapsleep-force` and `rocknapdone-force`: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0, "asleep without an order" 0. Queues `force-loungenapsleep-1223` and `force-rocknapdone-1223` (the second needs the package built with `kRocknapdone` on, pinned in the queue). Needs Generations. Save test: repro `loungenapsleep-load`, queue `loungenapsleep-load-1223`, switch-on arm only (with the switch off a nap is not marked, so EA has nothing to lose): a Sim naps on a lounge chair, the game is saved in mid nap and loaded; after the load he naps on and counts as asleep, or is awake and not marked (`verdict: FIXED`). The scratch save `Repro-h1223-chairnap` is deleted at the end and in the cleanup.
