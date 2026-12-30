# 1056: far-take of teen and elder NPCs (FS-16, 2026-12-21)

Branch `feature/far-take-teen-elder-1221`. Built (both editions), NOT RUN. Decision by Rodney 2026-12-21: far-take also
takes teen and elder NPCs; children stay refused, `Medical` / `LawEnforcement` careers stay refused.

## 1. Switch

`fartakete` (tuning `kFarTakeTeenElder`, default **ON**: clouding feature, docs/AGENTS clouding switch rule). Listed in
`tools/setup/far-on.json` switchesOn, the ts3agent patch name list and the far state read-back group `take`. Off: the age
rule is the old one (young adult / adult only); a held teen or elder then fails the frame's age test and is rebuilt (T4
`MustWake`, existing path).

## 2. Rule

One predicate gates every take, hold at load, hold at save and the T4 frame: `Ft4HumanAgeOk` (now in
`mods/ts3fixes/src/FarTakeAge.cs`), pure core `FarSimT4Core.AgeTake(age, human, teenElder, hookA, ghost)`:

| Age | Switch off | Switch on |
|---|---|---|
| child or younger | refused | refused |
| teen | refused | taken |
| young adult / adult | taken | taken |
| elder | refused | taken only when FS-8 Hook A is patched (`sFhIn && sFhsRead`), else refused and counted (9615, once per description) |
| ghost teen / elder | refused | refused (`FwOccultOk` does not test `IsGhost` [verified, FarSimWho.cs]) |

Household, selected and unknown scope are refused before this test at every caller (`IsPlayerSim` / `FxDescScope`); this
lane adds no teleport, fake or save path. `Ft4CareerOk` unchanged.

## 3. What breaks for teens and elders, and the handling

| Case | Finding | Handling |
|---|---|---|
| Elder death by old age | `AgingManager.AgeTransitionWithoutCake`: elder, not ghost, `CreatedSim == null` -> nobody is killed, only the ageing alarms are cancelled [verified, IL ea169] | The death alarm is owned by the `SimDescription` [verified, IL]; FS-8 Hook A wakes the held record before EA fires it. Elders are refused when Hook A is not patched (9615). Must be 0: 9616 |
| Teen / elder age-up | same alarm, non-elder goes to `AgeUp.Execute` with no Sim [verified, IL branch] | Hook A wake; a teen that becomes YA stays eligible |
| School | `School extends Career`; school alarms are owned by the description or occupation | Hook A wakes the teen before go-to-school [inferred: same path as adult careers, I-873-1] |
| School bus / carpool | pushed to a live Sim after the go-to-school alarm | covered by the wake [inferred, I-873-1] |
| Curfew | `Police` curfew check reads live `Sim` objects | a held teen is like a never-built townie teen: no curfew [inferred, I-873-2] |
| Prom | `PromSituation` instantiates every teen with no Sim | P4 drops our record and destroys our placeholder; the frame loop runs over `sFt4.Ids()` and `Built` -> `Forget` also clears a clouding take (`sUhNoPh`) [verified, read] |
| Parent links, pension | description-level | nothing to do [inferred] |
| Pregnancy | `FsExcl` P7 already | unchanged |

## 4. Counters (9611-9616, `fixes-9611`)

9611 teen takes, 9612 elder takes (`FteTake` at the 4 `sFt4Desc` insert sites: demote, clouding take x2, hold at save),
9613 / 9614 teen / elder returns (`Ft4Ops.Forget` with a Sim), 9615 elders refused because Hook A is not patched, 9616
must be 0: a held teen or elder still with no Sim after its due-alarm wake (`Ft4DueWake`).

Census (`cloudedborn farcensus`, `UhCensus`): the line now ends ` eligible-teen=N eligible-elder=N fte takes=T/E returns=T/E nohook=N must0=N` (eligible NPCs with a
body by age, then counters 9611-9616), so the Sunset Valley far-away job (offered 18, age refusals 12) shows the gain.

## 5. Per-tick work for far teens and elders (note for the lazy far-Sim design, Rodney 2026-12-21)

Nothing new runs per tick for a held record, but more records are held, so existing per-frame work grows with them:
- The T4 frame loop (`FarSimT4.cs` ~249) walks every held id each frame: `Ft4AgeOk` (a `ShortcutOn("fartakete")` lookup +
  `AgeTake`), `IsPlayerDesc`, the distance test to viewer points. Teens and elders add rows to that walk.
- `Ft4DueWake` (Hook A) is already event-driven: one wake per due alarm owned by the description. School days give a
  teen one wake per school day; an elder one at the death alarm. That matches the lazy model (one wake entry per timed event).
- Save and travel flush rebuild every held record (existing).

## 6. Tests

- Offline: `tools/selftest/farsimt4/FarSimT4Test.cs` 8 new checks on `AgeTake` (age x switch x hook x ghost), 4 mutant
  comments; `tools/selftest/faron` accepts `fartakete` in switchesOn.
- Repro: `far-take-teen-elder` (repros.json), queue `tools/harness/queues/far-take-teen-elder-1221.json` (EA, correctness:
  BP 10 min, read-back of `fartakete`, `scriptErrorsMax: 0`, household save untouched; census line and counters 9611/9612 > 0
  when the world has eligible teens/elders, 9616 = 0).

## 7. Pre-mortem

1. An elder held across its death alarm and Hook A misses it -> immortal elder. Belt: refused without Hook A (9615); must-0 9616.
2. A teen held at school start: no school day if Hook A misses the occupation-owned alarm -> grades drop. Watch 9616 and grades in the repro.
3. Prom builds held teens itself: P4 path, our placeholder destroyed; double Sim impossible because `CreatedSim` is tested first in the frame.
4. Switch flipped off in play: every held teen/elder fails `Ft4AgeOk` and is rebuilt at once by the frame (2 a frame cap applies to approach only; age wakes are immediate) -> a short burst of builds.
5. More held records -> longer per-frame walk (§5); bounded by the far cap.

## 8. Static review (2026-12-21)

Diff vs 0ccaaf3c5 read against §2-§4: every `Ft4HumanAgeOk` caller goes through the new predicate (one definition);
`FteTake` at all 4 `sFt4Desc[id] =` sites (grep); `FteReturn` only with a Sim; `FteDueLeft` uses the held state from before the
wake; 9615 counts each description once (dictionary); no new save, teleport or fake path; switch default ON in code,
TUNING_XML and far-on.json (build-fixes tuning check). Finding: none open.
