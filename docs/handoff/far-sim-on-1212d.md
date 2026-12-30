# Plan: far-Sim ON for the clouding release of 2026-12-19 (written 2026-12-12, plan only, nothing built or run)

Read on `merge/integration-1212d` @e8593fa72 (read-only), plus `bugfix/desim-return-1212` @ec7dd712c and docs/922 from
commit 7f9e8715b (`import/dalexlol-batch-1211`; not in 1212d). Markers: [code] = read in source at the place given;
[game] = measured in a game job; [doc] = an earlier claim in a doc, not checked; [inferred]. Rodney 12-12: far-Sim is
part of the release; visitors, crowds and walkers the household or camera would see are picked from far Sims; liveness
is judged only by what the household or camera sees.

**Bottom line:** no far-Sim path has ever passed in a game job. The only far result on file is a FAIL (`bp-tpgate-far`).
Opening `farfirst` makes seven switches live at once, two of them save-path changes. The sign-off the code waits for
(RX-9) exists only as an unsigned draft that says "default off in this RC".

## 0. RX-9, FS-16 and "the S5 runs" (the gate on `kFarFirst`, Instantiator.cs:735)

- **Was the RX-9 verdict written?** Only as a draft: `docs/922-nondeterminism-and-lazy-verdict-draft.md` (2026-12-04,
  PR #978, static only, EA 1.69 not checked), headed "DRAFT, not signed off". It is not in 1212d [code: no docs/922 in
  the tree]. No signed version exists in any doc I found.
- **What it says** (§4.1): L1 no-go. L2 objects no-go. **L2 Sims (T4: record only, no body) go, opt-in, NPC residents
  only.** L3 no-go. Rules attached to the go (§4.3): (1) EA never runs a career level change, a work-day end or the
  career cleanup at death on a Sim with no body: rebuild first or skip and credit later; (2) an elder near the end of
  life is never far; (3) the eight placeholder rules P1-P8 of docs/349; (4) far Sims are missing from 9 world-wide Sim
  lists, accepted, except `SocialComponent.FindSimsOfRelationshipType` (13 sites, household-facing, "need a read before
  ON"); (5) **"opt-in and default off in this RC whatever the numbers"**.
- **Sites that force a body** (§6): prom, household switch, moving, career level change / work-day end / death cleanup,
  elder near death, a household Sim's interaction, phone call or invite that targets the Sim, the save flush, and the
  relationship search if a far friend can be asked for.
- **Kill-rule rows still open** (§7): replay faults N1-N6 "before any live switch" (state not re-checked here); the mod
  walk census RX-2b missing (docs/386 §12 covers NRaas in part, shims default off); "no ON without a clean save matrix".
- **Who signs:** docs/340:357 says Rodney. The code comment and docs/385:246 say "Dalexlol's RX-9 sign-off". Dalexlol
  wrote the draft and owns `FarSimT4.cs`. Decision 2 in §9.
- **FS-16** (`FarSimT4.cs`, `farsimt4`): built 2026-12-04, queue `fs16-1204` never run [doc: docs/340:437; no result
  file exists]. The clouding takeover (docs/385 §9, 12-11) goes past what the draft judged: it holds far Sims with no
  placeholder and keeps them bodiless through a save (`unloaddesimfarsave`, `cloudedsaveloadnpc`). The draft assumed
  every far Sim is rebuilt before a save.
- **"S5 runs":** the S1-S6 ladder is cited as "docs/410 §6", but docs/410 in the tree is the test-speed doc and has no
  such section; no definition of S5 exists in 1212d [code: grep]. S1 = gate truth, S2 = save keep, S3 = wake radius,
  S4 = hold at home, S6 = `farfirst` [doc: handoffs far-clouding-1208y-1211, far-sim-takeover-1211]. S5 is therefore
  [inferred] the game runs of the far-first arm (`*-fst1211` queues with `farfirst=1` + `[Far] Surface=1`). None ran.
- **What Rodney would sign, in plain words:** "Adult NPCs that nobody sees may exist as a record with no body. At the
  sites we know, the body is rebuilt before EA needs it. At sites we do not know, the far Sim is missing from EA's
  list or EA's code may fail on it." Risks: an unread household-facing site (the 13 relationship sites), other mods
  walking Sims, career code on a bodiless Sim, and saves (below). Tonight's decision to ship is not this sign-off.

## 1. Switch set

| Unit | Switch (file:line in Instantiator.cs unless said) | Today | `-on` | Release | Needs | If only part is on |
|---|---|---|---|---|---|---|
| A core | `farfirst` `kFarFirst` :735; turns on `farsim`, `farsimt3`, `farsimt4`, `farsimoneinst`, `farhold` (Fixes.cs:3434-3436) | off | on | on | RX-9; unit A native | without `[Far] Surface=1` every take is refused and all Sims fall to the stub [code comment :731, not run] |
| A core | `[Far] Surface` ts3native.ini:3163 | 0 | 1 | 1 | read at game start; ini ships in the kit | alone: inert, no driver |
| A core | `farsimshadow` | not checked | off | off | docs/355 §8.7: T4 needs it off [doc] | on: T4 never demotes |
| B hand-off | `unloaddesim` :730, `unloaddesimfar` :731, `unloaddesimfarwake` :733 | on, inert | on | on | unit A | go live the moment A opens |
| B save | `unloaddesimfarsave` :732, `cloudedsaveloadnpc` :736 | on, inert | on | **decision 4** | unit A; save matrix; vanilla-load proof | off: every far Sim is rebuilt before a save (the RX-9 draft's rule), saves cost a page-in |
| B | `unloaddesimfarblock` (S4) :734 | off | off | off | `world-liveness-s4-1211` + G4 (not built) | on: NPC-lot visits cut short [inferred, docs/1002] |
| C careers | `farcareer` :740, `farrhl1` :739 | on, inert | on | on | `farsimt4` | off with T4 on: far Sims keep work alarms, rebuilt at each shift |
| D liveness | `farsimfloor` G1 :847 (count 8, placeholder :848) | off | on | on | unit A; calibration run | off: nobody is woken for the viewers |
| D | `farsimvisitt4` G2 :849 | off | on | on | unit A | off: no NPC visits to the household from far Sims |
| D | `npcpartyhost` G3 :850 | off | on | on | unit A | off: a far host cancels an NPC party invite [code: docs/1002 S6] |
| D | `clubkeep` :851 | off | on | on | only acts with PJSims Social Clubs | none |
| E return | `clouddesimreturn` (bugfix/desim-return-1212) | off | on | on | merge of that branch | off: Sims far refuses stay gone until save or load |
| E | `clouddesimkeep` (same branch) | off | off | fallback | - | on: NPC homes with a waiting resident do not stay clouded |
| keep | `cloudedrecloudhomes` :843, `directsimsave`, `directsimitems`, `[Far] Sidecar`, `HouseholdToo`, `farobj*` | off / 0 | as 1212d | as 1212d | - | not part of this plan |

Units A + B(hand-off) + C + E are one unit: none is useful or safe alone. D rides on A. G4 and the live venue blocks
of G1 (`farsimvenue`, shadow-only) are not built. Note: the code calls `clubkeep` "G5"; docs/1002 §3 calls G5 "held at
load", which has no code.

## 2. Evidence and what stands against each

| Item | Evidence | Against |
|---|---|---|
| Unit A (T3/T4) | selftests only [doc]; `fs16-1204`, `farstack*` queues: no far-live PASS on file. Result files `farstack-pr-1206(b)` exist but were not read | RX-9 unsigned; 13 relationship sites unread; N1-N6 |
| Far take at unload | `bp-tpgate-far` **FAIL** [game: clouded-tpgate-1207, 12-07; rerun1 12-08]: the taken Sim was not far-held | reruns `clouded-far-gate-1208z-rerun1/2` gate pass, not run [doc] |
| Careers | built 12-10, NOT RUN [doc: PLAN] | queues `far-career-step-1210-*`, `far-rh-l1-1210-*` never run |
| Liveness G1/G2/G3 | built, not run [doc: docs/1002 §6.1] | floor count 8 is a placeholder; G1 picks only from far records |
| Save with far Sims | unloaddesim selftest 58/58 mutants, householdexempt 72/72 [doc] | `FarSimT4.cs:131`: a save after a failed far rebuild was written without that NPC's body; fixed on bugfix/desim-return-1212, not compiled or tested |
| Return of refused Sims | written, never compiled or run [doc: desim-return handoff] | - |
| Teleport gate, catch-up, go-live unseen only | clouding base runs of 1212c, all with the far gate closed | must rerun with far on |

## 3. Hard rules, checked in code

- **Household, selected, unknown scope never far.** `FarTake.cs:122-129` (scope test, then `UdPlayer` again);
  `FarSimShadow.cs:478-482` (no scope data, active household, selected, `IsPlayerSim`); an exception in `FsExcl`
  answers unknown scope; `UnloadDesim.cs:39` (null description = player); `FarSimT4.cs:236`; `Liveness.cs:146,195,214`.
  `HouseholdToo` is not read [code comment FarTake.cs:31].
- **Nobody goes away in view.** `FarTake.cs:123`: a seen Sim is refused, and so is one inside wake radius + 50 m gap
  (`UhHoldStays` :79-83, unreadable position = near; gap `FarSimT4.cs:47`). The stub then walks it off or fades it
  (2 s ceiling). **Nobody goes live in view:** rebuild at the home or lot entry at 250 m + gap [code comment :733];
  the unseen test at the rebuild point itself was not traced. Must be proven in game.
- **Special Sims** (`FarSimShadow.cs:483-490`, `FarSimT4.cs:60-61`): pets and other non-humans, service and role Sims,
  Sims in a situation, pregnant, aging up, ghosts and dead, any timed buff, boss / coworker / romantic / best friend of
  a household Sim, Medical and LawEnforcement careers, bots, and every age except young adult and adult: never far.
  **Fairies and other occults: no rule found**; an adult fairy NPC is eligible [code: not found, check].
- **Death, aging, birthdays, moving out while far:** wake-first on the aging alarm, level changes and household
  add / remove [doc: docs/355 §8.7]; a description EA deleted drops our record with no rebuild (`FarSimT4.cs:124-130`).
  Not traced in code here; each needs its repro.
- **No mod data in saves; vanilla loads the save with nobody lost.** With unit B save switches on, the save holds far
  NPCs as descriptions with no body and our load step brings them back [code comment :732]. The desim-return handoff
  states that such bodies "came back only through our load-time return, never in a game without the mod". So with
  `unloaddesimfarsave=1` a vanilla game very likely shows NPC homes with no residents standing in them [inferred, not
  run]. This is the largest open rule. `[Far] Sidecar=0`: no file beside the save.

### 3.1 Who can be far at all, and children in a clouded home

- Share: not measured anywhere. By rule only adult and young-adult human NPCs with a home, no listed exception, unseen
  and past 300 m. The timed-buff rule is strict ("any buff with a timeout", `FarSimShadow.cs:491-493`); most awake Sims
  carry one [inferred], so the share may be small. `FarTake.cs:285` logs refusals by reason: the first smoke reads it.
- Refused residents (children, teens, elders, exceptions) are removed by the stub (`UnloadDesim.cs:160-162`). Nobody
  stays in a clouded home; a child is never alone on a clouded lot. At page-in the adults wake at 250 m and the others
  return only through `clouddesimreturn` (one per second, entry unseen, three tries). Order is not fixed: children can
  stand at home some seconds before or after the adults [inferred]. Without the switch they stay gone until a save or
  load [code: handoff]. So `clouddesimreturn` is a must.
- The G1 pick hook for removed Sims (Liveness.cs, ~1 h): must if the measured far share is under about half of the
  removed NPCs, because G1 then has too few records to fill streets and venues. Build it Monday regardless; it is cheap.

## 4. Fit with clouding

- Unload: far takes first, the stub takes what far refuses, one Sim is never both (`UnloadDesim.cs:137`). The return
  path is `clouddesimreturn`; its review already stops `KoHold` from keeping homes of far-held residents [doc].
- Homes clouded while residents are far: the intended state (`cloudedsaveloadnpc`, held at load). `cloudedrecloudhomes`
  stays off as in 1212d. Re-cloud in play: a held Sim rebuilt at 250 m pages its lot in at the same radius [doc]; the
  cycle with the 1212d trigger is bounded by minimum live time and out cap [doc], not run with far on.
- Rabbit holes: `farcareer` + `farrhl1` remove the need for a body at work; never run. Houseboats: `HlStep` asks
  `KoHold` only with the keep switch; far + sailing not tested. Weather Stone: unchanged, no far coupling found.

## 5. Gaps that need code

| Class | Gap | Agent time | Game min |
|---|---|---|---|
| must | Merge bugfix/desim-return-1212 (return + the `FarSimT4.cs:131` save fix), compile, selftests | 60-90 min | 35 |
| must | `-on` set: `farfirst`, `[Far] Surface=1`, unit D, queue pins and read-back lines | 45 min | 25 |
| must | Read the 13 `FindSimsOfRelationshipType` sites; fix or accept | 60 min static | 0 |
| must | `bp-tpgate-far` FAIL: cause and fix | 60-120 min | 15 |
| must | Vanilla-load proof of a far save; if it fails, release with unit B save switches off | 30 min | 25 |
| must | G1 pick hook for removed Sims | 60 min | 15 |
| must | Street walkers, smallest version: when G1 is below its floor, wake one far record at an unseen sidewalk point 60-120 m from the camera (EA's `Service.GetPositionInRandomLot`, already used at `UnloadDesim.cs:166`) and push EA's go-home or venue visit so it walks through view | 2-3 h | 20 |
| can ship off | S4 / G4, `clubkeep`, NRaas shims, direct save | - | - |
| later | Live venue blocks (`farsimvenue`), relaxed timed-buff rule, teens and elders far, N1-N6 replay | days | - |

## 6. EA 1.69

`native/ts3native/far.cpp` holds no game address (three hash constants only) and `farsidecar.cpp` already has an
`ea169` tag [code]. Far-Sim is managed code. docs/369 has no far row; the RX-9 draft says "EA 1.69 not checked". So no
far address is missing, but nothing was run there and the reflection on `Sim.Placeholder.mSimDescription`
(`FarSimT4.cs:62`) is unchecked on 1.69. Far-Sim can ship on EA only where clouding itself ships, after one EA smoke
(45 min agent + 25 game min). Otherwise far stays off there.

## 7. Test plan, in order (all on the far-on package, Apex + bridge)

| # | Test | Queue or repro | Min | PASS when |
|---|---|---|---|---|
| 1 | Smoke: load, play, save, reload | `integration-1212c-smoke` repinned, far on | 25 | switch read-back all on; far held >= 1; refusals by reason logged; `conflict` = 0; no script error |
| 2 | Take at unload, teleport gate | `clouded-far-gate-fst1211` | 40 | `farheld=True`, lot pages out after confirm |
| 3 | T4 rules | `fs16-1204` (4 repros) | 50 | rebuild before approach, level change, save, household |
| 4 | Save matrix | `clouded-savematrix-fst1211` (8), `clouded-desim-save-fst1211` | 120 | NPC census equal after reload; 5551 = 0 |
| 5 | Vanilla load | far save opened with no mod (manual or `bp-sm-oldsave-fst` reversed) | 25 | every NPC has a body after one game hour |
| 6 | Return | `desim-return-1212` jobs 1, 3, 4 | 90 | removed = back + other + gone; far held >= 1 |
| 7 | Careers, rabbit holes | `far-career-step-1210-*`, `far-rh-l1-1210-*` latest pins | 60 | pay and level equal to the control arm |
| 8 | In-view proof | new: camera on a home at 250 m while its residents wake | 20 | no Sim appears or vanishes on screen |
| 9 | Liveness | `world-liveness-correct-1211`, `world-liveness-abba-1211` | 150 | seen-NPC count within the viewer radius >= 0.9 of the off arm |
| 10 | Mods | `nraas-compat-1211` far arm | 45 | no Overwatch reset of a far Sim |
| 11 | Long session | natural play, BP, 2 h with saves | 120 | no crash, no lost NPC, hitch p99 not worse |

About 12.5 game hours once; plan for double with reruns. Tonight's eight 26-int1212c queues: their names are not in
the tree or in probe-out under that name, so I could not map them one by one. All ran with the far gate closed: they
prove the clouding base only. Every job that unloads a lot, saves, re-clouds or uses the teleport gate must run again
with far on; pure load, season and render jobs need not.

## 8. Work packages (Opus unless said, each under ~100k context; no compile before the 1212c gate closes)

1. **P1 static, now, parallel:** the 13 relationship sites + N1-N6 state + fairy rule (docs/356, docs/922, `FarSim*.cs`).
2. **P2 static, now, parallel:** `bp-tpgate-far` cause (result files 12-07, 12-08; `FarTake.cs`, `UnloadDesim.cs`).
3. **P3 after the gate:** merge bugfix/desim-return-1212 into the 1212d line, compile, selftests (`DesimReturn.cs`,
   `UnloadDesimCore.cs`, `FarSimT4.cs`, `tools/selftest/unloaddesim`).
4. **P4 after P3:** `-on` set and package (`Instantiator.cs`, `build-fixes.ts` TUNING_XML, `ts3native.ini`,
   `docs/handoff/integration-1212d.md`); Sonnet: repin the queues of §7, smoke queue.
5. **P5 after P3, parallel to P4:** G1 pick hook + street walkers (`Liveness.cs`, `LivenessCore.cs`, selftest).
6. **P6:** smoke + tests 2-6 in one chain; scripted triage; an agent only per FAIL.
7. **P7 Wednesday:** tests 7-11; EA 1.69 smoke (Sonnet).

**Fallbacks, decided Thursday noon:** (a) save proofs fail: `unloaddesimfarsave=0`, `cloudedsaveloadnpc=0`, far in
play only, every far Sim rebuilt before a save. (b) Take, in-view or household proof fails: `farfirst=0`,
`[Far] Surface=0` (the 1212c state), `clouddesimreturn=1`, package `-homeskeep` if liveness is poor.

## 9. Estimate and decisions

Chance for 19 December: about 35% with the full set, about 60% with fallback (a), near certain with fallback (b).
Risks, largest first: saves that lose NPC bodies in a vanilla game; five never-run paths opening together; the far
share being too small to feed liveness; an unread household-facing site; other mods; no time for a second fix round.

Decisions only Rodney can make:
1. Sign RX-9 for "L2 Sims go", and override its rule 5 (default off in this RC), knowing §0's open rows.
2. Whether Dalexlol must also sign or review (his file, his draft), and whether the release waits for him.
3. Accept that a far Sim is missing from EA's world-wide lists at unread sites.
4. Saves: bodiless far NPCs in the save (fast saves, needs the vanilla-load proof) or rebuild before every save.
5. Relax the timed-buff rule if the measured far share is small.
6. EA 1.69: far on with one smoke, or off there.
7. Thursday noon rule: which fallback applies without asking again.
