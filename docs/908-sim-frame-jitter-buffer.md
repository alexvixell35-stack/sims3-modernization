# 908. Sim-frame jitter buffer: how much of the visible freezes it would hide

Written 2026-12-04. **Offline what-if from existing run data. Nothing built, no game run.** §7 (2026-12-22) is the built version with an in-game A/B. Tool: `tools/harness/jitter-sim.ts`.

Tags: [measured] = from the run files below; [model] = from the replay in `jitter-sim.ts`; [verified] = read in the disassembly (docs/41, not repeated here); [inferred] = reasoning, not checked live.

## 1. Answer

- Today the sim publishes into a ring that keeps the newest 2 frames, and `FrameDb_AdvanceRenderClock 0x693660` clamps render time to them without extrapolating (docs/41 P1, S3). Every publish gap longer than about one publish interval shows as Sims standing still, then a jump.
- Over 74 natural runs (60.4 h, 2026-11-30 to 12-04, SV / BP / TB-Pro / IP), today's rule gives [model] **61 holds of >= 6 frames (about 100 ms) and 36 s of still picture per 10 min**. IP is by far the worst: 148 holds >= 6 frames and 65 s still per 10 min.
- An **adaptive buffer of K = 6 frames** (rate 0.95-1.05, about 54 ms more latency) cuts the holds >= 6 frames by 63% (61 -> 23 per 10 min), the holds >= 3 frames by 75% and the still time by 75% (36 -> 9 s per 10 min). K = 4 (+22 ms) cuts the holds >= 6 frames by 38% and the still time by half.
- Freezes >= 300 ms (holds >= 18 frames) barely change (3.3 -> 1.9 per 10 min at K = 6). No buffer under 300 ms of latency hides them. Those still need the sim-side fixes (docs/161, docs/247).
- Recommendation (§5): adaptive K = 4 first, in live mode only (it keeps the audio lead under about 45 ms). Go to K = 6 only together with an equal delay on the audio command handoff.

## 2. Data

Runs: every `natural-far1129-*` profile run on SV, BP (`bp`, `bpapt`, `bpapt2`), TB-Pro (`tbpro`) and IP (`ip`, `ip1114`) dated 2026-11-30 to 12-04 that the docs/161 checks pass: SV 15, BP 20, TB-Pro 14, IP 25 (10 on 11-30, 18 on 12-01, 16 on 12-02, 20 on 12-03, 10 on 12-04). 11 more were cut short or crashed (`runContext` invalid) and are left out. There are no natural runs on 11-29 (that day's runs are the targeted far-object / far-sim jobs). `tb` / `tb1115` (not TB-Pro) are left out with `--worlds`.

What the files give [measured]:

- **Publish times, not only iteration times.** `<tag>-<secs>-freezes.jsonl` (docs/162) times `FrameDb_PublishFrame 0x593600` and logs every gap >= 50 ms with its exact start and end publish (`t0`, `t1`, QPC ms), plus `prevGapMs`. `-seconds.csv` gives the publish count of every second (`publishes`, `maxPubGapMs`).
- The gaps under 50 ms are not logged one by one. [model] They are rebuilt from the per-second count: the publishes of each second (minus the logged gap ends in it) are spread evenly over the time the logged gaps leave free, never 50 ms or more apart. Real sub-50 ms jitter is lost, so the holds of 1-2 frames are a lower bound. The holds of >= 3 frames come from logged gaps and are exact up to frame phase.
- Exclusions are those of docs/161 §6 through `freeze-report.ts analyze` (first minute, profiler edge, harness windows, render-paced gaps). Excluded gaps are refilled at the local rate. Excluded seconds leave the minutes.
- **None of these runs is focused.** `fg` is 0 in every `-frames.csv`, and `ForegroundRender` is not in the queue ini. The frames carry the 10 ms inactive `Sleep` (`idleMs`), so render runs at 44-55 FPS (mean 50.6) and not at 60. Render-paced gaps (no sim iteration >= 50 ms inside; 2,900 per hour per run) are therefore left out as the unfocused artifact of docs/162 §7. They would add holds that a focused player does not see [inferred].
- Mean publish rate is 55 per second (BP 44-54, IP 50-56 and `ip1114` 61-62, TB-Pro 54-58, SV 59-63).

Replay [model]: render frames at a fixed 60 fps. Sim time is the publish wall time, so the offset is constant, game speed is 1 and pauses are not split out (under 5% of seconds in the two runs checked). A catch-up publish after a long iteration jumps forward by the whole gap (docs/162 §2: up to 10 steps run before the one publish). The catch-up cap is not modelled.

Rules replayed (`jitter-sim.ts`):

| Rule | Render time per frame | Ring |
|---|---|---|
| today | `t += dt`, clamped to [second newest, newest] (docs/41 `0x693660`) | newest 2 |
| fixed D | `max(t, now - D)`, never past the newest frame | big enough for D |
| adaptive K | `t += dt x rate`, rate `1 + clamp((lead - (K - 1.5) x T) / 500 ms, -0.05, +0.05)`, `lead` = newest frame time - t, `T` = EWMA of the publish interval; held at the newest frame, pulled up to the oldest kept frame on ring overflow | newest K |

A **hold** is a run of render frames whose drawn time equals the previous one. It counts at >= 1 / 3 / 6 / 18 frames (about 17 / 50 / 100 / 300 ms). Still time = the hold's frames + 1 (one picture held that long). Jump = the largest one-frame advance beyond `dt`. Latency = mean of `now - drawn time`, so it includes today's own lag.

## 3. Today's model against docs/162 [model vs measured]

`node tools/harness/jitter-sim.ts` prints, per run, docs/162's real gaps beside today's model:

- Real gaps >= 100 ms: 130 per 10 min. Model holds >= 6 frames: 61 per 10 min. Real gaps >= 300 ms: 5.0; holds >= 18 frames: 3.3. On screen a gap shows as gap minus the lead the clock had over the newest frame (about one publish interval plus up to one render frame), so a 100 ms gap is mostly a 4-5 frame hold. That fits docs/162 §2.
- Still time per 10 min: model 36.3 s. docs/162 bounds as a 60 fps screen shows them: sum of (gap - prevGap - 1 frame) = 26.4 s, sum of gaps = 53.8 s. **All 74 runs are inside their own bounds.** Two corrections made this hold. (1) A stop shorter than one frame repeats no picture (`seen()`). (2) The clamp runs once per render frame, so the clock can trail the second newest frame by one frame more than docs/162 §2's "between gap - prevGap and gap" allows.

## 4. Results [model]

All 74 runs pooled (3,624 kept minutes), per 10 min:

| Rule | Holds >= 1 / 3 / 6 / 18 frames | Still s | Max jump ms | Jumps >= 100 ms | Latency ms | Added ms |
|---|---|---|---|---|---|---|
| today (K = 2, clamp) | 542 / 203 / 61.0 / 3.3 | 36.3 | 5289 | 54.7 | 25 | 0 |
| fixed 25 ms | 567 / 194 / 62.6 / 3.2 | 36.4 | 5267 | 62.2 | 29 | 5 |
| fixed 50 ms | 247 / 105 / 41.5 / 2.5 | 18.5 | 5242 | 41.2 | 53 | 29 |
| fixed 100 ms | 73 / 41.5 / 17.7 / 1.7 | 7.2 | 5192 | 17.5 | 102 | 78 |
| fixed 150 ms | 32 / 17.7 / 7.8 / 1.3 | 3.7 | 5142 | 7.7 | 152 | 127 |
| fixed 250 ms | 6.5 / 4.5 / 2.5 / 0.9 | 1.5 | 5042 | 2.4 | 251 | 227 |
| adaptive K = 2 | 562 / 235 / 66.1 / 3.5 | 39.1 | 5289 | 53.8 | 21 | -3 |
| adaptive K = 3 | 437 / 157 / 50.7 / 3.0 | 29.1 | 5287 | 39.8 | 31 | 6 |
| adaptive K = 4 | 262 / 101 / 37.9 / 2.5 | 18.6 | 5286 | 29.2 | 46 | 22 |
| adaptive K = 6 | 101 / 50.3 / 22.7 / 1.9 | 9.0 | 5282 | 16.5 | 79 | 54 |
| adaptive K = 8 | 50 / 29.3 / 12.9 / 1.5 | 5.3 | 5279 | 9.0 | 113 | 88 |

By world, holds >= 6 frames and still seconds per 10 min (today -> adaptive K = 4 -> K = 6):

| World (min) | Holds >= 6 frames | Still s | Added ms at K = 4 / 6 |
|---|---|---|---|
| IP (1217) | 147.6 -> 95.8 -> 58.7 | 64.6 -> 38.5 -> 21.2 | 22 / 52 |
| BP (984) | 20.9 -> 7.3 -> 2.8 | 30.4 -> 10.0 -> 2.7 | 25 / 62 |
| SV (717) | 21.1 -> 15.3 -> 10.4 | 15.3 -> 9.5 -> 4.5 | 17 / 48 |
| TB-Pro (706) | 8.4 -> 3.8 -> 1.0 | 17.2 -> 5.7 -> 1.5 | 20 / 53 |

Reading:

- At equal added latency, adaptive beats fixed. K = 6 (+54 ms) gives 22.7 holds >= 6 frames; a fixed delay at +54 ms lies between fixed 50 (41.5) and fixed 100 (17.7), about 29 by linear interpolation. Adaptive also has fewer jumps >= 100 ms (16.5 against about 28), because after a freeze it slides through the catch-up frame at up to 1.05x instead of snapping back to `now - D`.
- K = 2 adaptive is today's rule with a smaller lead. It is slightly worse than today and 3 ms faster, so it is no gain on its own.
- The max jump stays about 5.3 s (one IP freeze) under every rule. A buffer below the freeze length only moves that jump; it cannot remove it.
- IP is where the time goes. On the `ip` save, gaps >= 100 ms run at 220-415 per 10 min (`ip1114`: about 65), so even K = 8 leaves 32 holds >= 6 frames there. BP and TB-Pro freezes rarely reach 300 ms, and K = 6 removes 87-88% of their holds >= 6 frames.

## 5. Recommendation

- **Adaptive buffer, K = 4, live mode only**, as a default-off switch first. Expected gain on these worlds: holds >= 3 frames -50%, holds >= 6 frames -38%, still time -49% (36 -> 19 s per 10 min), jumps >= 100 ms -47%. Cost: +22 ms latency (46 ms mean). Audio then leads the picture by about the total 46 ms, at the usual detection edge (ITU-R BT.1359: about 45 ms of audio lead; external figure, not checked here).
- **K = 6 as the second step** (-63% holds >= 6 frames, -75% still time, +54 ms), only with the audio command handoff delayed by the same render lag (risks below). K = 8 or fixed delays >= 100 ms buy little more for 80-230 ms of lag.
- Measure before and after with focused runs (`[Harness] ForegroundRender=1`). The data here is unfocused and renders at about 50 FPS. `jitter-sim.ts` replays the logged publishes; the live check is the hold count from the render clock itself (docs/41 P1 measure: consume calls where the clamp hit).

### P6 dt-spike smoothing

The replay uses a fixed 60 fps clock, so P6 (docs/41: one long main-thread frame gives a long `dt` to the render clock next frame) is not in the table. These runs have 65 main-thread frames > 100 ms per 10 min [measured, `-frames.csv`, unfocused]. Today the clamp already stops such a `dt` at the newest frame. With a buffer, the long `dt` would use up the lead in one frame and turn the next sim gap into a hold. Smoothing caps the clock's per-frame advance at about 2 frames and lets the rate control win the rest back (5% = 50 ms per second). That keeps the buffer's lead through main-thread hitches; it does not hide the main-thread hitch itself (the camera stops too). Expected value: it keeps the K = 4/6 gains under real frame pacing rather than adding new ones [inferred].

### Risks

- **Audio lead.** Sounds are queued from the sim thread straight to the audio thread (docs/35, own triple buffer). They do not pass through the frame ring, so they already run about 25 ms ahead of the picture and would gain the full added latency. Above about 45 ms this needs the sim-to-audio handoff held back by the current render lag [inferred].
- **Build / buy / CAS feel.** Anything that the sim moves in answer to the mouse (placing, rotating, Sim edits) would show 20-55 ms later. The camera is drawn on the main thread and keeps its own feel. Fall back to today's rule (K = 2) when the game is paused or outside live mode, and let the rate control refill the lead (about 1-2 s) on return [inferred].
- **Gliding.** Across a catch-up pair, `0x6931A0` lerps transforms linearly over the whole gap: Sims cut corners on curved paths, and the pose comes from render messages drained up to the frame time. Short gaps hide this; long ones may show it [inferred].
- **Message list.** `FrameDb_DrainEvents 0x5937B0` stops at marker messages at the frame time and swaps the lists only when the front is empty. With a render time several frames back, the front list stays part-drained across frames. Check that nothing assumes one swap per frame [inferred].
- Model limits: unfocused data, sub-50 ms jitter rebuilt evenly, game speed 1, no catch-up cap, fixed 60 fps.

## 6. Native design sketch (not built)

- **Ring functions** (docs/41 §2.2): `SimRender_TripleBufferSync 0x593590` (write slot; drop the oldest or skip when full), `FrameDb_PublishFrame 0x593600` (write index + 1 mod 3, count cap 2), `FrameDb_GetReadPair 0x593440` (two oldest queued), `FrameDb_ConsumeAndInterpolate 0x693780` (consume loop, drain, per-object lerp), `FrameDb_AdvanceRenderClock 0x693660` (clamp, lerp factor).
- **EA's lock:** the critical section at FrameDatabase `+0x48`. The sim enters it twice per tick; the main thread only `TryEnter`s and skips the consume on failure. All ring changes stay under this lock: no new lock, no new wait.
- **Cap K:** the ring is 3 headers of 16 bytes at `+0x14`, with read `+0x68`, write `+0x6C`, count `+0x70`; "mod 3" and "cap 2" are constants in the functions above. K > 2 needs K + 1 slots: our own header array, the mod and cap patched in those functions, and the slot payloads checked for fixed per-index storage. K comes from the ini, clamped to 2-8. Fixed-step mode (`+0xFC`, cap 3, capture path) is left as it is, with the buffer off.
- **Render clock rate control:** in `0x693660`, `dt' = min(dt, 2 frames) x rate`, with `rate = 1 + clamp((lead - (K - 1.5) x T_ewma) / 500 ms, ±0.05)`. Render time is clamped to [oldest kept, newest] (never extrapolate). Rate 1 and K = 2 (today) apply when paused or outside live mode. The switch is default off.

Ledger: none (no new inference beyond this doc).

## 7. Built: `[SimBuffer]` (2026-12-22, `simbuffer.cpp`, on by default)

What it does:

- The ring holds `Frames` (14) slots. The game's three slots stay in place, the others are made with EA's own `0x593400`. Up to 13 frames are kept.
- The render clock runs behind the newest frame by about 1.15 x the longer recent publish gaps, at most `MaxDelayMs` (80). It runs up to 8 % slower or faster to hold that distance, up to 30 % faster after a long stop.
- The clock runs at the sim's own pace (sim seconds per wall second over about 1.5 s). §4 did not model this. At ultra speed the sim does not keep up with the clock (pace about 0.55 on Icopolis), so EA's clock sits at the newest frame all the time and each publish shows as a step.
- The pair drawn is always two neighbours, because a frame's records hold offsets into the frame before it [verified, disassembly]. Objects are looked up by id (`0x6FE3B0`), and the message list runs in order up to the older frame's marker (`0x5937B0`), so an older pair is safe.
- Paused, in fixed-step mode (video capture) and with the switch off, the newest pair is drawn as by EA.

Result [verified]: Icopolis (custom world, populated), one load, in-load ABBA, slices of 2 min, `ForegroundRender=1`. Both arms are counted by the same code (log line `sim buffer: mode N`, every 10 s):

| per minute, ultra speed (6 slices on, 5 off) | off | on | p |
|---|---|---|---|
| picture stands still, ms | 17018 | 1901 | 0.002 |
| holds >= 50 ms | 68.2 | 9.3 | 0.002 |
| holds >= 100 ms | 7.8 | 2.9 | 0.015 |
| uneven advance, ms | 26773 | 3624 | 0.002 |

- Rendered frames per second: 57-59 in both arms. Sim-thread iterations >= 100 ms: 11.1 on, 9.8 off per min (p = 0.81).
- Normal speed (4 slices on, 5 off): no clear difference. Holds >= 50 ms were already rare there, 0.7 per min off and 0.3 on.
- Six 10 s lines were left out: they held one stop of over 2.5 s with fewer than four holds. The rule was the same for both arms.

Costs and limits:

- Sims are drawn up to 80 ms late, so a click on a moving Sim answers that much later. The camera is not delayed.
- Sound is not delayed (§5): it leads the picture by up to the same time. Not judged by ear.
- When the game is paused the picture steps forward to the newest frame, up to 80 ms of movement. Not judged by eye.
