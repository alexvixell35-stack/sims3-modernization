# 998. `npcstallend`: "cancel did not take" was mostly a slow exit

2026-12-05. Source: the five soaks of the night 2026-12-05 (`npcstallend:` lines), decompiled `AthleticGameObject.WorkOut`,
`Interaction.DoLoop`, `InteractionQueue.CancelNthInteraction`, `JamController` (via PR #894). Managed only. Built,
**not yet run in game**. Counter 7373.

## 1. Numbers [measured]

| Interaction | ended | "cancel did not take" |
|---|---|---|
| WorkOut, strength | 95 | 18 |
| Guitar / Drums / Piano Jam | 20 (Guitar) + others | 13 (9 / 3 / 1) |
| Stereo dance together, social | | 2 |
| all | 316 cases, 283 ended | 33 |

Per world: Bridgeport 12, Twinbrook 7, Moonlight Falls 7, Sunset Valley 5, Isla Paradiso 2. Cardio workouts were
ended too but none appears among the 33.

Each "did not take" line follows an "ended" line of the same Sim one pass (10 sim-minutes) later: "ended" is written
when the cancel is sent, "did not take" when the next pass still sees the same head interaction.

## 2. Causes

- **Jam (13):** real. `JamController.RemoveJammer` waits for a state only the controller's update writes and checks no
  exit reason. PR #894 `jamexitstuck` covers it; nothing is added here.
- **Strength workout (18): [inferred from code + logs]** not a lost cancel.
  - `WorkOut.Run` sits in `DoLoop(ExitReason.Default, ...)`, and `CancelInteraction` adds `CanceledByScript`, which is in
    `Default`. Nothing in the athletic code clears exit reasons.
  - After the loop the Sim plays its exit (`RequestWorkOutExit`, which waits for the state machine). A strength
    repetition is long and has to finish before the exit clip; cardio clips are short. That fits strength cases only, with no cardio case among the 33.
  - The Sims went on afterwards (walked stairs, rode elevators, were ended again hours later), without a sim-day wait.
  - The verdict was simply taken too early: one pass after the cancel.
- **One real loss found on the way:** a cancel sent while the Sim stands in an elevator line is cleared by EA's
  `WaitInLine` (docs/996 §3, `elevcancelkeep`).

## 3. Change (our own measurement; no switch)

- "Cancel did not take" is said only when the same head is still there 30 sim-minutes after the cancel
  (`NpcStallEndCore.kTriedGraceMinutes`). Never a second cancel, as before.
- A head that leaves more than 10 sim-minutes after the cancel is counted as a slow exit [7373] and logged with the
  minutes: `npcstallend: <name> <definition> target <type> left N sim-min after the cancel (slow exit)`.
- The "did not take" line now carries the target type, the interaction's cancelled flag and the Sim's exit reasons, so
  the next soak tells a blocked wait (reason still set) from a lost cancel (flag set, reason gone).
- Gameplay is unchanged: the cancel itself and its timing are the same.

## 4. Checks

- Offline: `node tools/selftest/npcstallend/run.ts` (7 new checks).
- Expected in the next soak: strength "did not take" near 0, the same cases as slow exits of 10-25 sim-minutes. If
  strength cases remain after 30 sim-minutes, their new log fields give the next lead.
