# Dalexlol's in-game evidence for the imported switches (contributor-reported, 2026-12-16)

**Contributor-reported, transcribed from his public PR bodies and comments, not re-run by us.** Every run below is Dalexlol's
(alexvixell35-stack), on his machine, his saves and his local combined builds of the 12-13 / 12-14 branches. No harness of
ours produced any of it; this page is not a queue result file (no `queue.ts` output, no jsonl row). Read 2026-12-16 from
`rodneypantonial/sims3-modernization` PRs #1085-#1128; each row cites the PR body or comment it comes from.

Why it is here: Rodney 2026-12-16, "We don't ask dalexlol to do more or push more for the fixes. We just mark them with counters
ourselves from pr comments we found so we don't turn it off again." Standing rule (Rodney): "Do not turn off features when they
are already on." The switches stay at his PR defaults (branch `redemptor/import-dalexlol-1216`, 7ccf35f0e); this page changes no value.
`docs/data/verified-switches.json` carries one entry per PR and evidence kind (ids `dalexlol-<pr>-offon` / `-on` / `-off`) that points here.

## Evidence kinds

- **off/on outcome**: a check that reads the outcome with the switch off and on (his forced repro `bp-forced-1214`, runs k2-k10 and l4,
  "drives each fix's case with EA's own method, first with the switch off, then on"; or a repro of this repo whose steps flip the
  switch and read the outcome: `notraittips-check`, `socialrules-check`, `deadtuning-check`, the funds probe of `familyfix-check`).
  `forced-1214` itself is **not** in `tools/harness/repros.json`; only the `*-check` repros are.
- **repro, fix acting**: a repro of this repo passed on the fixed build and the fix's own log line was seen (no off arm).
- **soak with counter**: a soak (natural play at ultra speed) with the fix's status counter above 0 and 0 errors: shows the fix acts in play, not the outcome.
- **arm check**: the repro `<fix>-check` loaded the hooks, flipped the switches and read the status line, errors 0; no case forced.
  Soaks with counter 0 are listed here too: the hooks stayed quiet, the case did not come up.
- **forced check N/A**: his forced check could not build the case in one load (reason in the row); arm check only.
- **A/B, kept off**: his own A/B, after which he left the switch off.

**Counters** = the per-fix status counter in code: each fix file's `<Fix>Check("status")` prints `<name>: status hooks=n/m <switch>=<count> ...`
(static counters of the session, e.g. `SocialRelCheck` in mods/ts3fixes/src/SocialRel.cs). These fixes hold no `docs/registry.md` counter
slots, and none were reserved for this page. A base switch and its `hh` twin share one counter (one key per fix in every status line; e.g.
`SocialRelCore.Applies(on, hhOn, player)`), so a soak count does not say which scope acted. "hh twin: flipped by the arm check" means
no run of its own was reported.

Common runs: "his combined build" = his local build of main plus the open 12-13 / 12-14 branches; `bp-basefix-soak5` PASS 29.2 min
with `bp-allfix` arm check PASS 6.9 min (queue ball-1214j, base exp/base-all-1214g, 0 errors, 0 script errors) is the soak his
forced-run comments for k7 and k9 cite (#1122 names its own k10 soak). Dates are when he ran or reported (UTC). Default = the TUNING_XML value on this branch.

## Summary

| PR | doc | switches (ON / off here) | off/on outcome | repro, fix acting | soak with counter | arm check | forced check N/A | A/B, kept off |
|---|---|---|---|---|---|---|---|---|
| #1085 | 2013 | 1 (1 / 0) | 1 | 0 | 0 | 0 | 0 | 0 |
| #1087 | 2023 | 4 (4 / 0) | 1 | 0 | 0 | 3 | 0 | 0 |
| #1088 | 2024 | 8 (8 / 0) | 2 | 0 | 0 | 6 | 0 | 0 |
| #1089 | 2025 | 8 (8 / 0) | 0 | 0 | 0 | 8 | 0 | 0 |
| #1090 | 2022 | 1 (1 / 0) | 0 | 1 | 0 | 0 | 0 | 0 |
| #1101 | 2026 | 14 (12 / 2) | 0 | 0 | 2 | 12 | 0 | 0 |
| #1103 | 2028 | 8 (8 / 0) | 0 | 0 | 1 | 7 | 0 | 0 |
| #1104 | 2029 | 14 (10 / 4) | 0 | 0 | 1 | 13 | 0 | 0 |
| #1105 | 2032 | 8 (8 / 0) | 0 | 0 | 1 | 7 | 0 | 0 |
| #1106 | 2031 | 9 (9 / 0) | 0 | 0 | 0 | 9 | 0 | 0 |
| #1108 | 2033 | 2 (2 / 0) | 0 | 0 | 1 | 1 | 0 | 0 |
| #1109 | 2030 | 10 (10 / 0) | 3 | 0 | 0 | 7 | 0 | 0 |
| #1110 | 2036 | 12 (9 / 3) | 0 | 0 | 2 | 10 | 0 | 0 |
| #1111 | 2037 | 15 (15 / 0) | 0 | 0 | 0 | 15 | 0 | 0 |
| #1112 | 2035 | 12 (12 / 0) | 0 | 0 | 1 | 11 | 0 | 0 |
| #1113 | 2038 | 18 (17 / 1) | 0 | 0 | 0 | 18 | 0 | 0 |
| #1117 | 2042 | 15 (13 / 2) | 4 | 0 | 0 | 8 | 3 | 0 |
| #1118 | 2043 | 3 (3 / 0) | 2 | 0 | 0 | 0 | 1 | 0 |
| #1119 | 2045 | 15 (13 / 2) | 7 | 0 | 0 | 8 | 0 | 0 |
| #1122 | 2034 | 8 (6 / 2) | 3 | 0 | 0 | 3 | 0 | 2 |
| #1123 | 2048 | 6 (6 / 0) | 3 | 0 | 0 | 2 | 1 | 0 |
| #1125 | 2047 | 1 (1 / 0) | 1 | 0 | 0 | 0 | 0 | 0 |
| #1126 | 2050 | 13 (13 / 0) | 8 | 0 | 0 | 5 | 0 | 0 |
| #1127 | 2052 | 8 (8 / 0) | 8 | 0 | 0 | 0 | 0 | 0 |
| #1128 | 2051 | 1 (1 / 0) | 1 | 0 | 0 | 0 | 0 | 0 |
| #1115 | 2040 | 10 (6 / 4) | 3 | 0 | 0 | 7 | 0 | 0 |
| #1116 | 2041 | 10 (9 / 1) | 5 | 0 | 0 | 5 | 0 | 0 |
| all | | 234 | 52 | 1 | 9 | 165 | 5 | 2 |

## #1085 notraittips (docs/2013)

Doc: `docs/2013-no-trait-tips.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `notraittips` | on | off/on outcome | repro `notraittips-check` PASS 2.6 min: on and off in one load (on: no notice; off: EA notice, per the repro's expect) | queue ntt-1213b, Baseline-BP, 12-13 | no status counter (the check reads TraitTipsManager) | [#1085 body](https://github.com/rodneypantonial/sims3-modernization/pull/1085) |

## #1087 social reply rules (docs/2023)

Doc: `docs/2023-social-reply-rules.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `socialruleties` | on | off/on outcome | repro `socialrules-check` PASS 1.6 min (the repro expects off `verdict: BROKEN`, on `verdict: FIXED`); he quotes PASS only, not the verdict lines | queue fall-1213b, Baseline-BP, his combined build, 12-13 | socialrules: reordered, picks-fixed, picks-ea, flips | [#1087 comment 7683206217](https://github.com/rodneypantonial/sims3-modernization/pull/1087#issuecomment-7683206217) |
| `socialruletieshh` | on | arm check | flipped by the same check; no case of its own | same | shares socialruleties' counters | [#1087 comment 7683206217](https://github.com/rodneypantonial/sims3-modernization/pull/1087#issuecomment-7683206217) |
| `socialdesiretarget` | on | arm check | armed only in `socialrules-check` (the repro says so); PASS | same | socialrules: desire-calls, desire-recomputed, desire-actors | [#1087 comment 7683206217](https://github.com/rodneypantonial/sims3-modernization/pull/1087#issuecomment-7683206217) |
| `socialdesiretargethh` | on | arm check | as socialdesiretarget | same | shares socialdesiretarget's counters | [#1087 comment 7683206217](https://github.com/rodneypantonial/sims3-modernization/pull/1087#issuecomment-7683206217) |

## #1088 dead tuning (docs/2024)

Doc: `docs/2024-dead-tuning-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `consignskillcurve` | on | off/on outcome | repro `deadtuning-check` PASS 2 min (forced check of fix 1: on, three registers rising; hh off, falling, per the repro) | queue fall-1213b, Baseline-BP, his combined build, 12-13 | deadtuning: consign-skill-days, consign-ea-days, consign-term | [#1088 comment 7683210718](https://github.com/rodneypantonial/sims3-modernization/pull/1088#issuecomment-7683210718) |
| `consignskillcurvehh` | on | off/on outcome | its off arm is part of the same check (hh off: falling) | same | as consignskillcurve | [#1088 comment 7683210718](https://github.com/rodneypantonial/sims3-modernization/pull/1088#issuecomment-7683210718) |
| `studybuffbonus` | on | arm check | armed in `deadtuning-check` PASS; shipped tuning read (0.5 / 0.25 / -0.25) | same | deadtuning: study-sets, study-bonus | [#1088 comment 7683210718](https://github.com/rodneypantonial/sims3-modernization/pull/1088#issuecomment-7683210718); [#1088 comment 7683458130](https://github.com/rodneypantonial/sims3-modernization/pull/1088#issuecomment-7683458130) |
| `geniusiqboost` | on | arm check | armed in `deadtuning-check` PASS; shipped `kPerformanceGainMultiplier` 1.25 | same | deadtuning: genius-sets, genius | [#1088 comment 7683210718](https://github.com/rodneypantonial/sims3-modernization/pull/1088#issuecomment-7683210718); [#1088 comment 7683458130](https://github.com/rodneypantonial/sims3-modernization/pull/1088#issuecomment-7683458130) |
| `lunacychance` | on | arm check | armed in `deadtuning-check` PASS; shipped `kChanceFreakOutSocial` 0.5 (EA rolls 0.33) | same | deadtuning: lunacy-rolls, lunacy-chance | [#1088 comment 7683210718](https://github.com/rodneypantonial/sims3-modernization/pull/1088#issuecomment-7683210718); [#1088 comment 7683458130](https://github.com/rodneypantonial/sims3-modernization/pull/1088#issuecomment-7683458130) |
| `studybuffbonushh` | on | arm check | as studybuffbonus | same | shares the base counters | [#1088 comment 7683210718](https://github.com/rodneypantonial/sims3-modernization/pull/1088#issuecomment-7683210718) |
| `geniusiqboosthh` | on | arm check | as geniusiqboost | same | shares the base counters | [#1088 comment 7683210718](https://github.com/rodneypantonial/sims3-modernization/pull/1088#issuecomment-7683210718) |
| `lunacychancehh` | on | arm check | as lunacychance | same | shares the base counters | [#1088 comment 7683210718](https://github.com/rodneypantonial/sims3-modernization/pull/1088#issuecomment-7683210718) |

## #1089 forced traits, SimBot and Hydrophobic water gates (docs/2025)

Doc: `docs/2025-simbot-water-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `forcedtraitroom` | on | arm check | repro `simbotwater-check` PASS 1.9 min (an arm check: hooks, switch states, status line; the repro forces no case) | queue fall-1213b, Baseline-BP, his combined build, 12-13 | simbotwater: forced-landed, forced-removed, forced-blocked, forced-failed, cursed-undone | [#1089 comment 7683211485](https://github.com/rodneypantonial/sims3-modernization/pull/1089#issuecomment-7683211485) |
| `forcedtraitroomhh` | on | arm check | repro `simbotwater-check` PASS 1.9 min (an arm check: hooks, switch states, status line; the repro forces no case) | queue fall-1213b, Baseline-BP, his combined build, 12-13 | shares forcedtraitroom's counters | [#1089 comment 7683211485](https://github.com/rodneypantonial/sims3-modernization/pull/1089#issuecomment-7683211485) |
| `simbotwatergate` | on | arm check | repro `simbotwater-check` PASS 1.9 min (an arm check: hooks, switch states, status line; the repro forces no case) | queue fall-1213b, Baseline-BP, his combined build, 12-13 | simbotwater: gate-simbot | [#1089 comment 7683211485](https://github.com/rodneypantonial/sims3-modernization/pull/1089#issuecomment-7683211485) |
| `simbotwatergatehh` | on | arm check | repro `simbotwater-check` PASS 1.9 min (an arm check: hooks, switch states, status line; the repro forces no case) | queue fall-1213b, Baseline-BP, his combined build, 12-13 | shares gate-simbot | [#1089 comment 7683211485](https://github.com/rodneypantonial/sims3-modernization/pull/1089#issuecomment-7683211485) |
| `hydrophobicwaterplay` | on | arm check | repro `simbotwater-check` PASS 1.9 min (an arm check: hooks, switch states, status line; the repro forces no case) | queue fall-1213b, Baseline-BP, his combined build, 12-13 | simbotwater: gate-hydrophobic | [#1089 comment 7683211485](https://github.com/rodneypantonial/sims3-modernization/pull/1089#issuecomment-7683211485) |
| `hydrophobicwaterplayhh` | on | arm check | repro `simbotwater-check` PASS 1.9 min (an arm check: hooks, switch states, status line; the repro forces no case) | queue fall-1213b, Baseline-BP, his combined build, 12-13 | shares gate-hydrophobic | [#1089 comment 7683211485](https://github.com/rodneypantonial/sims3-modernization/pull/1089#issuecomment-7683211485) |
| `mermaidhydrophobic` | on | arm check | repro `simbotwater-check` PASS 1.9 min (an arm check: hooks, switch states, status line; the repro forces no case) | queue fall-1213b, Baseline-BP, his combined build, 12-13 | simbotwater: mermaid-dropped | [#1089 comment 7683211485](https://github.com/rodneypantonial/sims3-modernization/pull/1089#issuecomment-7683211485) |
| `mermaidhydrophobichh` | on | arm check | repro `simbotwater-check` PASS 1.9 min (an arm check: hooks, switch states, status line; the repro forces no case) | queue fall-1213b, Baseline-BP, his combined build, 12-13 | shares mermaid-dropped | [#1089 comment 7683211485](https://github.com/rodneypantonial/sims3-modernization/pull/1089#issuecomment-7683211485) |

## #1090 moveapplyguard (docs/2022)

Doc: `docs/2022-move-apply-guard.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `moveapplyguard` | on | repro, fix acting | repro `move-apartment-bp` x4 PASS (8.1 / 8.2 / 7.9 / 7.9 min) on the fixed commit, the guard's skip line seen in the kept logs; before the fix 1 PASS, 1 FAIL of 2. Earlier: the guard caught a real EA NullReferenceException in Apply (fall-1213a) and the game went on; fall-1213b PASS 3.2 min | queue mvr-1214b, Baseline-BP, this branch alone, 12-14 | MoveApplyGuardCheck: caught, skipped | [#1090 body](https://github.com/rodneypantonial/sims3-modernization/pull/1090); [#1090 comment 7683212174](https://github.com/rodneypantonial/sims3-modernization/pull/1090#issuecomment-7683212174); [#1090 comment 7713268161](https://github.com/rodneypantonial/sims3-modernization/pull/1090#issuecomment-7713268161) |

## #1101 social and relationship fixes (docs/2026)

Doc: `docs/2026-social-relationship-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `ltrgainloss` | on | arm check | arm check `socialrel-check` PASS; soak counter 0 (the case did not come up) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | socialrel: ltrgainloss | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `ltrgainlosshh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares socialrel: ltrgainloss | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `kissmakeupliking` | on | arm check | arm check `socialrel-check` PASS; soak counter 0 (the case did not come up) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | socialrel: kissmakeupliking | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `kissmakeuplikinghh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares socialrel: kissmakeupliking | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `petbffactor` | on | arm check | arm check `socialrel-check` PASS; soak counter 0 (the case did not come up) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | socialrel: petbffactor | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `petbffactorhh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares socialrel: petbffactor | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `stcdecayoffender` | on | soak with counter | arm check `socialrel-check` PASS; soak counter stcdecayoffender=31 | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | socialrel: stcdecayoffender | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `stcdecayoffenderhh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares socialrel: stcdecayoffender | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `contextswitchfun` | on | soak with counter | arm check `socialrel-check` PASS; soak counter contextswitchfun=415 (about 1,400 socials in the same soak) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | socialrel: contextswitchfun | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `contextswitchfunhh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares socialrel: contextswitchfun | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `petbonushuman` | on | arm check | arm check `socialrel-check` PASS; soak counter 0 (the case did not come up) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | socialrel: petbonushuman | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `petbonushumanhh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares socialrel: petbonushuman | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `dislikeschildrenvisit` | off | arm check | his default off (EA intent unclear); arm check PASS, soak counter 0 | same | socialrel: dislikeschildrenvisit | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |
| `dislikeschildrenvisithh` | off | arm check | his default off | same | shares dislikeschildrenvisit | [#1101 body](https://github.com/rodneypantonial/sims3-modernization/pull/1101) |

## #1103 chance-scale fixes (docs/2028)

Doc: `docs/2028-chance-scale-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `consignfeedbackscale` | on | soak with counter | arm check `mathscan-check` PASS; soak counter consignfeedbackscale=36 | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | mathscan: consignfeedbackscale | [#1103 body](https://github.com/rodneypantonial/sims3-modernization/pull/1103) |
| `consignfeedbackscalehh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares mathscan: consignfeedbackscale | [#1103 body](https://github.com/rodneypantonial/sims3-modernization/pull/1103) |
| `hecklefailscale` | on | arm check | arm check `mathscan-check` PASS; soak counter 0 (the case did not come up) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | mathscan: hecklefailscale | [#1103 body](https://github.com/rodneypantonial/sims3-modernization/pull/1103) |
| `hecklefailscalehh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares mathscan: hecklefailscale | [#1103 body](https://github.com/rodneypantonial/sims3-modernization/pull/1103) |
| `ufogemweights` | on | arm check | arm check `mathscan-check` PASS; soak counter 0 (the case did not come up) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | mathscan: ufogemweights | [#1103 body](https://github.com/rodneypantonial/sims3-modernization/pull/1103) |
| `ufogemweightshh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares mathscan: ufogemweights | [#1103 body](https://github.com/rodneypantonial/sims3-modernization/pull/1103) |
| `horsethoughtballoon` | on | arm check | arm check `mathscan-check` PASS; soak counter 0 (the case did not come up) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | mathscan: horsethoughtballoon | [#1103 body](https://github.com/rodneypantonial/sims3-modernization/pull/1103) |
| `horsethoughtballoonhh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares mathscan: horsethoughtballoon | [#1103 body](https://github.com/rodneypantonial/sims3-modernization/pull/1103) |

## #1104 reaction fixes (docs/2029)

Doc: `docs/2029-reaction-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `evilfirelaugh` | on | arm check | arm check `reactions-check` PASS; soak counter 0 (the case did not come up) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | reactions: evilfirelaugh | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `evilfirelaughhh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares reactions: evilfirelaugh | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `dancetargetexit` | on | arm check | arm check `reactions-check` PASS; soak counter 0 (the case did not come up) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | reactions: dancetargetexit | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `dancetargetexithh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares reactions: dancetargetexit | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `interviewanims` | on | soak with counter | arm check `reactions-check` PASS; soak counter interviewanims=2 | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | reactions: interviewanims | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `interviewanimshh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares reactions: interviewanims | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `mournguard` | on | arm check | arm check `reactions-check` PASS; soak counter 0 (the case did not come up) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | reactions: mournguard | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `mournguardhh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares reactions: mournguard | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `heartbrokentravel` | on | arm check | arm check `reactions-check` PASS; soak counter 0 (the case did not come up) | arm check Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line; his combined build of the 12-14 branches, 12-14 | reactions: heartbrokentravel | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `heartbrokentravelhh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares reactions: heartbrokentravel | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `vampiredangeronenter` | off | arm check | his default off (intent unclear); arm check PASS | same | reactions: vampiredangeronenter | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `vampiredangeronenterhh` | off | arm check | his default off | same | shares vampiredangeronenter | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `shycountfilter` | off | arm check | his default off (EA's comment backs the unfiltered count); arm check PASS | same | reactions: shycountfilter | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |
| `shycountfilterhh` | off | arm check | his default off | same | shares shycountfilter | [#1104 body](https://github.com/rodneypantonial/sims3-modernization/pull/1104) |

## #1105 social availability (docs/2032)

Doc: `docs/2032-social-availability-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `saaallgroups` | on | soak with counter | live table read in game by `SocialAvailCheck status` (all packs): EA group / Default socials OK 9/48, Friendly 9/52, Very Friendly 8/41, Flirty 1/13; in a 20-min soak the merge acted 1120 times; arm check PASS | Baseline-BP (table, arm check); 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line, 12-14 | socialavail: saaallgroups (and table=, allonly=) | [#1105 body](https://github.com/rodneypantonial/sims3-modernization/pull/1105) |
| `akttfix` | on | arm check | arm check `socialavail-check` PASS; 20-min ultra soak, Baseline-BP-Spring, every switch at its default PASS, 0 errors (no count given) | Baseline-BP; 12-14 | socialavail: akttfix | [#1105 body](https://github.com/rodneypantonial/sims3-modernization/pull/1105) |
| `juicedromance` | on | arm check | arm check `socialavail-check` PASS; 20-min ultra soak, Baseline-BP-Spring, every switch at its default PASS, 0 errors (no count given) | Baseline-BP; 12-14 | socialavail: juicedromance | [#1105 body](https://github.com/rodneypantonial/sims3-modernization/pull/1105) |
| `frankentopicbot` | on | arm check | arm check `socialavail-check` PASS; 20-min ultra soak, Baseline-BP-Spring, every switch at its default PASS, 0 errors (no count given) | Baseline-BP; 12-14 | socialavail: frankentopicbot | [#1105 body](https://github.com/rodneypantonial/sims3-modernization/pull/1105) |
| `saaallgroupshh` | on | arm check | flipped by the arm check; no run of its own | same | shares socialavail: saaallgroups | [#1105 body](https://github.com/rodneypantonial/sims3-modernization/pull/1105) |
| `akttfixhh` | on | arm check | flipped by the arm check; no run of its own | same | shares socialavail: akttfix | [#1105 body](https://github.com/rodneypantonial/sims3-modernization/pull/1105) |
| `juicedromancehh` | on | arm check | flipped by the arm check; no run of its own | same | shares socialavail: juicedromance | [#1105 body](https://github.com/rodneypantonial/sims3-modernization/pull/1105) |
| `frankentopicbothh` | on | arm check | flipped by the arm check; no run of its own | same | shares socialavail: frankentopicbot | [#1105 body](https://github.com/rodneypantonial/sims3-modernization/pull/1105) |

## #1106 lifetime-wish fixes (docs/2031)

Doc: `docs/2031-lifetime-wish-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `bsltwguard` | on | arm check | arm check `ltwfix-check` PASS (hooks 9/9); soak PASS, 0 errors; no LTW event in the soak, counter 0 | Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line, 12-14 | ltwfix: bsltwguard | [#1106 body](https://github.com/rodneypantonial/sims3-modernization/pull/1106) |
| `ltwretest` | on | arm check | arm check `ltwfix-check` PASS (hooks 9/9); soak PASS, 0 errors; no LTW event in the soak, counter 0 | Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line, 12-14 | ltwfix: ltwretest | [#1106 body](https://github.com/rodneypantonial/sims3-modernization/pull/1106) |
| `ltwrecurse` | on | arm check | arm check `ltwfix-check` PASS (hooks 9/9); soak PASS, 0 errors; no LTW event in the soak, counter 0 | Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line, 12-14 | ltwfix: ltwrecurse | [#1106 body](https://github.com/rodneypantonial/sims3-modernization/pull/1106) |
| `ltwcashcount` | on | arm check | arm check `ltwfix-check` PASS (hooks 9/9); soak PASS, 0 errors; no LTW event in the soak, counter 0 | Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line, 12-14 | ltwfix: ltwcashcount | [#1106 body](https://github.com/rodneypantonial/sims3-modernization/pull/1106) |
| `ltwcountnull` | on | arm check | arm check `ltwfix-check` PASS (hooks 9/9); soak PASS, 0 errors; no LTW event in the soak, counter 0 | Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line, 12-14 | ltwfix: ltwcountnull | [#1106 body](https://github.com/rodneypantonial/sims3-modernization/pull/1106) |
| `ltwcareerhighest` | on | arm check | arm check `ltwfix-check` PASS (hooks 9/9); soak PASS, 0 errors; no LTW event in the soak, counter 0 | Baseline-BP; 20-min ultra soak, Baseline-BP-Spring, every switch at its default: PASS, 0 errors in every status line, 12-14 | ltwfix: ltwcareerhighest | [#1106 body](https://github.com/rodneypantonial/sims3-modernization/pull/1106) |
| `bsltwguardhh` | on | arm check | flipped by the arm check | same | shares ltwfix: bsltwguard | [#1106 body](https://github.com/rodneypantonial/sims3-modernization/pull/1106) |
| `ltwretesthh` | on | arm check | flipped by the arm check | same | shares ltwfix: ltwretest | [#1106 body](https://github.com/rodneypantonial/sims3-modernization/pull/1106) |
| `ltwcareerhighesthh` | on | arm check | flipped by the arm check | same | shares ltwfix: ltwcareerhighest | [#1106 body](https://github.com/rodneypantonial/sims3-modernization/pull/1106) |

## #1108 traitlearnempty (docs/2033)

Doc: `docs/2033-leftover-ea-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `traitlearnempty` | on | soak with counter | soak counter traitlearnempty=43 (trait-learning rolls sent to EA's random-trait arm), 0 errors; arm check `leftovers-check` PASS (hooks 1/1) | 20-min ultra soak on Isla Paradiso; arm check Baseline-BP; 12-14 | leftovers: traitlearnempty | [#1108 body](https://github.com/rodneypantonial/sims3-modernization/pull/1108) |
| `traitlearnemptyhh` | on | arm check | flipped by the arm check; the soak count is the shared counter | same | shares leftovers: traitlearnempty | [#1108 body](https://github.com/rodneypantonial/sims3-modernization/pull/1108) |

## #1109 family and moving-money fixes (docs/2030)

Doc: `docs/2030-family-and-spawn-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `marrymovefunds` | on | off/on outcome | read-only probe in `familyfix-check` (EA's moving models read with the switches off and on): marriage EA NPC family left 3,468, player +6,000, -56,660 destroyed; fix 49,596, +16,532, 0; second run on the final commit printed `ok=True` for both models (first run, before the last commit, `ok=False` for marriage) | arm check twice, Baseline-BP, 12-14 | familyfix: marrymovefunds | [#1109 body](https://github.com/rodneypantonial/sims3-modernization/pull/1109) |
| `marrymovefundshh` | on | off/on outcome | part of the same probe (the repro's marriage ok needs marrymovefunds + hh) | same | shares familyfix: marrymovefunds | [#1109 body](https://github.com/rodneypantonial/sims3-modernization/pull/1109) |
| `movesharegiver` | on | off/on outcome | same probe, Ask to Move In: EA +3,306 created, fix 0; `ok=True` | same | familyfix: movesharegiver | [#1109 body](https://github.com/rodneypantonial/sims3-modernization/pull/1109) |
| `movesharegiverhh` | on | arm check | flipped by the arm check | same | shares familyfix: movesharegiver | [#1109 body](https://github.com/rodneypantonial/sims3-modernization/pull/1109) |
| `inlawmarriedonly` | on | arm check | arm check `familyfix-check` PASS (hooks 8/8); soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors (those soaks ran the branch before its last commit) | Baseline-BP, 12-14 | familyfix: inlawmarriedonly | [#1109 body](https://github.com/rodneypantonial/sims3-modernization/pull/1109) |
| `newbornparentltr` | on | arm check | arm check `familyfix-check` PASS (hooks 8/8); soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors (those soaks ran the branch before its last commit) | Baseline-BP, 12-14 | familyfix: newbornparentltr | [#1109 body](https://github.com/rodneypantonial/sims3-modernization/pull/1109) |
| `paparazzizeroweight` | on | arm check | arm check `familyfix-check` PASS (hooks 8/8); soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors (those soaks ran the branch before its last commit) | Baseline-BP, 12-14 | familyfix: paparazzizeroweight | [#1109 body](https://github.com/rodneypantonial/sims3-modernization/pull/1109) |
| `inlawmarriedonlyhh` | on | arm check | flipped by the arm check | same | shares familyfix: inlawmarriedonly | [#1109 body](https://github.com/rodneypantonial/sims3-modernization/pull/1109) |
| `newbornparentltrhh` | on | arm check | flipped by the arm check | same | shares familyfix: newbornparentltr | [#1109 body](https://github.com/rodneypantonial/sims3-modernization/pull/1109) |
| `paparazzizeroweighthh` | on | arm check | flipped by the arm check | same | shares familyfix: paparazzizeroweight | [#1109 body](https://github.com/rodneypantonial/sims3-modernization/pull/1109) |

## #1110 occult fixes (docs/2036)

Doc: `docs/2036-occult-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `mermaidtimer` | on | soak with counter | arm check `occultfix-check` PASS (hooks 12/12, errors 0); mermaidtimer acted 2 times at load | Baseline-BP, 12-14 | occultfix: mermaidtimer | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |
| `werewolfvoice` | on | soak with counter | soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors; werewolfvoice restored the pitch 3 and 5 times | his combined build, 12-14 | occultfix: werewolfvoice | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |
| `vampcuretrait` | on | arm check | arm check PASS; soaks PASS, 0 errors (no count given) | same | occultfix: vampcuretrait | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |
| `zombieflagswap` | on | arm check | arm check PASS; soaks PASS, 0 errors (no count given) | same | occultfix: zombieflagswap | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |
| `zombiegohomehh` | on | arm check | arm check PASS; soaks PASS, 0 errors (no count given) | same | occultfix: zombiegohomehh | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |
| `mermaidtimerhh` | on | arm check | flipped by the arm check | same | shares occultfix: mermaidtimer | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |
| `werewolfvoicehh` | on | arm check | flipped by the arm check | same | shares occultfix: werewolfvoice | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |
| `vampcuretraithh` | on | arm check | flipped by the arm check | same | shares occultfix: vampcuretrait | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |
| `zombieflagswaphh` | on | arm check | flipped by the arm check | same | shares occultfix: zombieflagswap | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |
| `curebite` | off | arm check | his default off (intent unclear); arm check only | same | occultfix: curebite | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |
| `curebitehh` | off | arm check | his default off | same | shares occultfix: curebite | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |
| `brainfreezechance` | off | arm check | his default off (balance call); arm check only | same | occultfix: brainfreezechance | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) |

## #1111 life-stage fixes (docs/2037)

Doc: `docs/2037-life-stage-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `resurrectmarryable` | on | arm check | arm check `lifestagefix-check` PASS (hooks 8/8, errors 0); soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors; no life-stage event, counters 0 | his combined build, 12-14 | lifestagefix: resurrectmarryable | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `npcageoccult` | on | arm check | arm check `lifestagefix-check` PASS (hooks 8/8, errors 0); soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors; no life-stage event, counters 0 | his combined build, 12-14 | lifestagefix: npcageoccult | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `twingenderdraw` | on | arm check | arm check `lifestagefix-check` PASS (hooks 8/8, errors 0); soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors; no life-stage event, counters 0 | his combined build, 12-14 | lifestagefix: twingenderdraw | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `lifefruitextend` | on | arm check | arm check `lifestagefix-check` PASS (hooks 8/8, errors 0); soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors; no life-stage event, counters 0 | his combined build, 12-14 | lifestagefix: lifefruitextend | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `tripregnancymerge` | on | arm check | arm check `lifestagefix-check` PASS (hooks 8/8, errors 0); soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors; no life-stage event, counters 0 | his combined build, 12-14 | lifestagefix: tripregnancymerge | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `supervampelder` | on | arm check | arm check `lifestagefix-check` PASS (hooks 8/8, errors 0); soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors; no life-stage event, counters 0 | his combined build, 12-14 | lifestagefix: supervampelder | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `petaginground` | on | arm check | arm check `lifestagefix-check` PASS (hooks 8/8, errors 0); soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors; no life-stage event, counters 0 | his combined build, 12-14 | lifestagefix: petaginground | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `lifespantext` | on | arm check | arm check `lifestagefix-check` PASS (hooks 8/8, errors 0); soaks 20-min ultra soaks on Baseline-BP-Spring and Isla Paradiso, both PASS, 0 errors; no life-stage event, counters 0 | his combined build, 12-14 | lifestagefix: lifespantext | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `resurrectmarryablehh` | on | arm check | flipped by the arm check | same | shares lifestagefix: resurrectmarryable | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `npcageocculthh` | on | arm check | flipped by the arm check | same | shares lifestagefix: npcageoccult | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `twingenderdrawhh` | on | arm check | flipped by the arm check | same | shares lifestagefix: twingenderdraw | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `lifefruitextendhh` | on | arm check | flipped by the arm check | same | shares lifestagefix: lifefruitextend | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `tripregnancymergehh` | on | arm check | flipped by the arm check | same | shares lifestagefix: tripregnancymerge | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `supervampelderhh` | on | arm check | flipped by the arm check | same | shares lifestagefix: supervampelder | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |
| `petagingroundhh` | on | arm check | flipped by the arm check | same | shares lifestagefix: petaginground | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) |

## #1112 career fixes (docs/2035)

Doc: `docs/2035-career-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `careerclonefresh` | on | soak with counter | arm check `careerfix-check` hooks 9/9, then 10/10 after the review fix; measured after a save and reload: shared-at-load=15, 12 careers got their own copy (Isla Paradiso 8/5); soak on Baseline-BP-Spring with two mid-soak saves, 0 errors in all 17 status lines (an Isla Paradiso run crashed once in TS3W.exe with Apex on the stack; identical rerun PASS 28.9 min) | Baseline-BP, his combined build, 12-14 | careerfix: shared-at-load, shared-now, unshared, fresh-clones | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |
| `reportsalarmkeep` | on | arm check | arm check `careerfix-check` PASS; same soak, 0 errors (no count given) | same | careerfix: reportsalarmkeep | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |
| `skillstipendload` | on | arm check | arm check `careerfix-check` PASS; same soak, 0 errors (no count given) | same | careerfix: skillstipendload, stipend-dropped | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |
| `xplossbuffs` | on | arm check | arm check `careerfix-check` PASS; same soak, 0 errors (no count given) | same | careerfix: xplossbuffs | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |
| `overmaxgoal` | on | arm check | arm check `careerfix-check` PASS; same soak, 0 errors (no count given) | same | careerfix: overmaxgoal | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |
| `embezzleclamp` | on | arm check | arm check `careerfix-check` PASS; same soak, 0 errors (no count given) | same | careerfix: embezzleclamp | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |
| `careerclonefreshhh` | on | arm check | flipped by the arm check | same | shares the base counter | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |
| `reportsalarmkeephh` | on | arm check | flipped by the arm check | same | shares the base counter | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |
| `skillstipendloadhh` | on | arm check | flipped by the arm check | same | shares the base counter | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |
| `xplossbuffshh` | on | arm check | flipped by the arm check | same | shares the base counter | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |
| `overmaxgoalhh` | on | arm check | flipped by the arm check | same | shares the base counter | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |
| `embezzleclamphh` | on | arm check | flipped by the arm check | same | shares the base counter | [#1112 body](https://github.com/rodneypantonial/sims3-modernization/pull/1112) |

## #1113 pet fixes (docs/2038)

Doc: `docs/2038-pet-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `horsethrowrider` | on | arm check | arm check `petfix-check` PASS (hooks 8/8, mount hook in, errors 0); soak with two mid-soak saves, 0 errors in all 17 status lines (no count given) | Baseline-BP / Baseline-BP-Spring, his combined build, 12-14 | petfix: horsethrowrider | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `horsemountltr` | on | arm check | arm check `petfix-check` PASS (hooks 8/8, mount hook in, errors 0); soak with two mid-soak saves, 0 errors in all 17 status lines (no count given) | Baseline-BP / Baseline-BP-Spring, his combined build, 12-14 | petfix: horsemountltr, saddle-swapped | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `horsesleepspot` | on | arm check | arm check `petfix-check` PASS (hooks 8/8, mount hook in, errors 0); soak with two mid-soak saves, 0 errors in all 17 status lines (no count given) | Baseline-BP / Baseline-BP-Spring, his combined build, 12-14 | petfix: horsesleepspot, bed-spots-cleared | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `shoostrayroute` | on | arm check | arm check `petfix-check` PASS (hooks 8/8, mount hook in, errors 0); soak with two mid-soak saves, 0 errors in all 17 status lines (no count given) | Baseline-BP / Baseline-BP-Spring, his combined build, 12-14 | petfix: shoostrayroute | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `littledoggreet` | on | arm check | arm check `petfix-check` PASS (hooks 8/8, mount hook in, errors 0); soak with two mid-soak saves, 0 errors in all 17 status lines (no count given) | Baseline-BP / Baseline-BP-Spring, his combined build, 12-14 | petfix: littledoggreet | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `littledoggrowl` | on | arm check | arm check `petfix-check` PASS (hooks 8/8, mount hook in, errors 0); soak with two mid-soak saves, 0 errors in all 17 status lines (no count given) | Baseline-BP / Baseline-BP-Spring, his combined build, 12-14 | petfix: littledoggrowl | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `litterboxnausea` | on | arm check | arm check `petfix-check` PASS (hooks 8/8, mount hook in, errors 0); soak with two mid-soak saves, 0 errors in all 17 status lines (no count given) | Baseline-BP / Baseline-BP-Spring, his combined build, 12-14 | petfix: litterboxnausea | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `feedtreatskittish` | on | arm check | arm check `petfix-check` PASS (hooks 8/8, mount hook in, errors 0); soak with two mid-soak saves, 0 errors in all 17 status lines (no count given) | Baseline-BP / Baseline-BP-Spring, his combined build, 12-14 | petfix: feedtreatskittish | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `lazyracing` | on | arm check | arm check `petfix-check` PASS (hooks 8/8, mount hook in, errors 0); soak with two mid-soak saves, 0 errors in all 17 status lines (no count given) | Baseline-BP / Baseline-BP-Spring, his combined build, 12-14 | petfix: lazyracing, lazy-repaired | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `horsethrowriderhh` | off | arm check | his default off (balance call: untrained horses would throw the player's riders) | same | shares petfix: horsethrowrider | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `horsemountltrhh` | on | arm check | flipped by the arm check | same | shares petfix: horsemountltr | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `horsesleepspothh` | on | arm check | flipped by the arm check | same | shares petfix: horsesleepspot | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `shoostrayroutehh` | on | arm check | flipped by the arm check | same | shares petfix: shoostrayroute | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `littledoggreethh` | on | arm check | flipped by the arm check | same | shares petfix: littledoggreet | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `littledoggrowlhh` | on | arm check | flipped by the arm check | same | shares petfix: littledoggrowl | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `litterboxnauseahh` | on | arm check | flipped by the arm check | same | shares petfix: litterboxnausea | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `feedtreatskittishhh` | on | arm check | flipped by the arm check | same | shares petfix: feedtreatskittish | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |
| `lazyracinghh` | on | arm check | flipped by the arm check | same | shares petfix: lazyracing | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) |

## #1117 household-move fixes (docs/2042)

Doc: `docs/2042-household-move-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `marrymovehomevalue` | on | off/on outcome | forced check `homevalue` PASS: off=8966 on=45141; fix counter +1 | his `bp-forced-1214` run l4, Baseline-BP-Spring, his combined build | movefix: marrymovehomevalue | [#1117 comment 7722169048](https://github.com/rodneypantonial/sims3-modernization/pull/1117#issuecomment-7722169048) |
| `marrymoveinventory` | on | off/on outcome | forced check `marryinv` PASS: off=lost on=received; fix counter +1 | his `bp-forced-1214` run l4, Baseline-BP-Spring, his combined build | movefix: marrymoveinventory | [#1117 comment 7722169048](https://github.com/rodneypantonial/sims3-modernization/pull/1117#issuecomment-7722169048) |
| `automoveinventory` | on | off/on outcome | forced check `moveinv` PASS: off handed over / gone, on kept; fix counter +1 | his `bp-forced-1214` run l4, Baseline-BP-Spring, his combined build | movefix: automoveinventory, keepinv-givenback | [#1117 comment 7722169048](https://github.com/rodneypantonial/sims3-modernization/pull/1117#issuecomment-7722169048) |
| `movebiokeep` | on | off/on outcome | forced check `biokeep` PASS: off=null (bio erased) on=kept; fix counter +1 | his `bp-forced-1214` run l4, Baseline-BP-Spring, his combined build | movefix: movebiokeep | [#1117 comment 7722169048](https://github.com/rodneypantonial/sims3-modernization/pull/1117#issuecomment-7722169048) |
| `boardingmovein` | on | forced check N/A | forced check `boardmovein` N/A: needs a pupil away at boarding school; arm check `movefix-check` PASS (hooks 8/8) | his `bp-forced-1214` run l4, Baseline-BP-Spring, his combined build | movefix: boardingmovein | [#1117 comment 7722169048](https://github.com/rodneypantonial/sims3-modernization/pull/1117#issuecomment-7722169048); [#1117 body](https://github.com/rodneypantonial/sims3-modernization/pull/1117) |
| `automovelotpick` | on | forced check N/A | forced check `lotpick` N/A: no free private, apartment or dorm lot in the world; arm check PASS | his `bp-forced-1214` run l4, Baseline-BP-Spring, his combined build | movefix: automovelotpick | [#1117 comment 7722169048](https://github.com/rodneypantonial/sims3-modernization/pull/1117#issuecomment-7722169048); [#1117 body](https://github.com/rodneypantonial/sims3-modernization/pull/1117) |
| `privatelotcarpool` | on | forced check N/A | forced check `lotcarpool` N/A: needs a real Move To This Lot; arm check PASS | his `bp-forced-1214` run l4, Baseline-BP-Spring, his combined build | movefix: privatelotcarpool | [#1117 comment 7722169048](https://github.com/rodneypantonial/sims3-modernization/pull/1117#issuecomment-7722169048); [#1117 body](https://github.com/rodneypantonial/sims3-modernization/pull/1117) |
| `kickoutofflot` | off | arm check | his default off (the off-lot path could not be shown to finish); not forced | arm check Baseline-BP | movefix: kickoutofflot | [#1117 comment 7722169048](https://github.com/rodneypantonial/sims3-modernization/pull/1117#issuecomment-7722169048); [#1117 body](https://github.com/rodneypantonial/sims3-modernization/pull/1117) |
| `kickoutofflothh` | off | arm check | his default off | same | shares movefix: kickoutofflot | [#1117 body](https://github.com/rodneypantonial/sims3-modernization/pull/1117) |
| `marrymovehomevaluehh` | on | arm check | flipped by the arm check `movefix-check`; the forced check ran the base switch | same | shares movefix: marrymovehomevalue | [#1117 body](https://github.com/rodneypantonial/sims3-modernization/pull/1117) |
| `marrymoveinventoryhh` | on | arm check | flipped by the arm check `movefix-check`; the forced check ran the base switch | same | shares movefix: marrymoveinventory | [#1117 body](https://github.com/rodneypantonial/sims3-modernization/pull/1117) |
| `boardingmoveinhh` | on | arm check | flipped by the arm check `movefix-check`; the forced check ran the base switch | same | shares movefix: boardingmovein | [#1117 body](https://github.com/rodneypantonial/sims3-modernization/pull/1117) |
| `privatelotcarpoolhh` | on | arm check | flipped by the arm check `movefix-check`; the forced check ran the base switch | same | shares movefix: privatelotcarpool | [#1117 body](https://github.com/rodneypantonial/sims3-modernization/pull/1117) |
| `automoveinventoryhh` | on | arm check | flipped by the arm check `movefix-check`; the forced check ran the base switch | same | shares movefix: automoveinventory | [#1117 body](https://github.com/rodneypantonial/sims3-modernization/pull/1117) |
| `movebiokeephh` | on | arm check | flipped by the arm check `movefix-check`; the forced check ran the base switch | same | shares movefix: movebiokeep | [#1117 body](https://github.com/rodneypantonial/sims3-modernization/pull/1117) |

## #1118 spawn and population fixes (docs/2043)

Doc: `docs/2043-spawn-population-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `npcanimalbigpark` | on | off/on outcome | forced check `bigpark` PASS: off=2 on=28 (deer score for big park) | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | spawnpop: npcanimalbigpark | [#1118 comment 7715010227](https://github.com/rodneypantonial/sims3-modernization/pull/1118#issuecomment-7715010227) |
| `occultpopdenom` | on | off/on outcome | forced check `occultpop` PASS: off=0.05435 on=0.08547 (10/184 vs 10/117) | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | spawnpop: occultpopdenom | [#1118 comment 7715010227](https://github.com/rodneypantonial/sims3-modernization/pull/1118#issuecomment-7715010227) |
| `mausoleumghostguard` | on | forced check N/A | forced check `mausoleum` N/A: not forceable in one load; arm check `spawnpop-check` PASS (hooks 9/9) | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | spawnpop: mausoleumghostguard, no-free-urn | [#1118 comment 7715010227](https://github.com/rodneypantonial/sims3-modernization/pull/1118#issuecomment-7715010227); [#1118 body](https://github.com/rodneypantonial/sims3-modernization/pull/1118) |

## #1119 Seasons fixes (docs/2045)

Doc: `docs/2045-seasons-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `kissboothpay` | on | off/on outcome | forced check `kissbooth` PASS: off=customer100/attendant0 on=customer0/attendant100 | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | seasonfix1214: kissboothpay | [#1119 comment 7715011465](https://github.com/rodneypantonial/sims3-modernization/pull/1119#issuecomment-7715011465) |
| `lovetesteroccult` | on | off/on outcome | forced check `lovetester` PASS: off=vampireHighFalse/witchLowFalse on=vampireHighTrue/witchLowTrue | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | seasonfix1214: lovetesteroccult | [#1119 comment 7715011465](https://github.com/rodneypantonial/sims3-modernization/pull/1119#issuecomment-7715011465) |
| `giftpileempty` | on | off/on outcome | forced check `giftpile` PASS: off=ArgumentOutOfRangeException on=ok | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | seasonfix1214: giftpileempty | [#1119 comment 7715011465](https://github.com/rodneypantonial/sims3-modernization/pull/1119#issuecomment-7715011465) |
| `snowdayoff` | on | off/on outcome | forced check `snowday` PASS: off=snowdayTrue on=snowdayFalse | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | seasonfix1214: snowdayoff, snowdayclear | [#1119 comment 7715011465](https://github.com/rodneypantonial/sims3-modernization/pull/1119#issuecomment-7715011465) |
| `snowballhitchance` | on | off/on outcome | forced check `snowball` PASS: off=delta0 on=delta-5 | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | seasonfix1214: snowballhitchance | [#1119 comment 7715011465](https://github.com/rodneypantonial/sims3-modernization/pull/1119#issuecomment-7715011465) |
| `insideoutsidespam` | on | off/on outcome | forced check `insideout` PASS: off=skipped0 on=skipped2 | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | seasonfix1214: insideoutsidespam | [#1119 comment 7715011465](https://github.com/rodneypantonial/sims3-modernization/pull/1119#issuecomment-7715011465) |
| `vaccinationfill` | on | off/on outcome | forced check `vaccination` PASS: off=routed12+12+13 on=routed8+8+8 | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | seasonfix1214: vaccinationfill | [#1119 comment 7715011465](https://github.com/rodneypantonial/sims3-modernization/pull/1119#issuecomment-7715011465) |
| `kissboothpayhh` | on | arm check | flipped by the arm check `seasonfix1214-check` (PASS 6.2 min, hooks 10/10); the forced check ran the base switch | same | shares seasonfix1214: kissboothpay | [#1119 body](https://github.com/rodneypantonial/sims3-modernization/pull/1119) |
| `lovetesterocculthh` | on | arm check | flipped by the arm check `seasonfix1214-check` (PASS 6.2 min, hooks 10/10); the forced check ran the base switch | same | shares seasonfix1214: lovetesteroccult | [#1119 body](https://github.com/rodneypantonial/sims3-modernization/pull/1119) |
| `giftpileemptyhh` | on | arm check | flipped by the arm check `seasonfix1214-check` (PASS 6.2 min, hooks 10/10); the forced check ran the base switch | same | shares seasonfix1214: giftpileempty | [#1119 body](https://github.com/rodneypantonial/sims3-modernization/pull/1119) |
| `snowdayoffhh` | on | arm check | flipped by the arm check `seasonfix1214-check` (PASS 6.2 min, hooks 10/10); the forced check ran the base switch | same | shares seasonfix1214: snowdayoff | [#1119 body](https://github.com/rodneypantonial/sims3-modernization/pull/1119) |
| `snowballhitchancehh` | on | arm check | flipped by the arm check `seasonfix1214-check` (PASS 6.2 min, hooks 10/10); the forced check ran the base switch | same | shares seasonfix1214: snowballhitchance | [#1119 body](https://github.com/rodneypantonial/sims3-modernization/pull/1119) |
| `insideoutsidespamhh` | on | arm check | flipped by the arm check `seasonfix1214-check` (PASS 6.2 min, hooks 10/10); the forced check ran the base switch | same | shares seasonfix1214: insideoutsidespam | [#1119 body](https://github.com/rodneypantonial/sims3-modernization/pull/1119) |
| `giftodds` | off | arm check | his default off (design call); not forced | arm check Baseline-BP | seasonfix1214: giftodds | [#1119 comment 7715011465](https://github.com/rodneypantonial/sims3-modernization/pull/1119#issuecomment-7715011465); [#1119 body](https://github.com/rodneypantonial/sims3-modernization/pull/1119) |
| `giftoddshh` | off | arm check | his default off | same | shares seasonfix1214: giftodds | [#1119 body](https://github.com/rodneypantonial/sims3-modernization/pull/1119) |

## #1122 autonomy and motive fixes (docs/2034)

Doc: `docs/2034-autonomy-motive-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `bedtimeenergydesire` | on | off/on outcome | forced check `bedtime` PASS: off=cost200/gain200 on=cost0/gain200; fix counter +1 | his `bp-forced-1214` run k10, Baseline-BP-Spring, his combined build; its soak `bp-basefix-soak5-k10` PASS 29.3 min, 30 status lines errors=0, two mid-soak saves | autonomyfix: bedtimeenergydesire, bed-picks, other-energy-picks | [#1122 comment 7717166544](https://github.com/rodneypantonial/sims3-modernization/pull/1122#issuecomment-7717166544) |
| `resortpoolhygiene` | on | off/on outcome | forced check `resortpool` PASS: off=hygiene0/acted0 on=hygiene-10/acted1 | his `bp-forced-1214` run k10, Baseline-BP-Spring, his combined build; its soak `bp-basefix-soak5-k10` PASS 29.3 min, 30 status lines errors=0, two mid-soak saves | autonomyfix: resortpoolhygiene | [#1122 comment 7717166544](https://github.com/rodneypantonial/sims3-modernization/pull/1122#issuecomment-7717166544) |
| `decayfreezerestore` | on | off/on outcome | forced check `freezerestore` PASS: off=decayTrue on=decayFalse | his `bp-forced-1214` run k10, Baseline-BP-Spring, his combined build; its soak `bp-basefix-soak5-k10` PASS 29.3 min, 30 status lines errors=0, two mid-soak saves | autonomyfix: decayfreezerestore | [#1122 comment 7717166544](https://github.com/rodneypantonial/sims3-modernization/pull/1122#issuecomment-7717166544) |
| `bedtimeenergydesirehh` | on | arm check | flipped by the arm check `autonomyfix-check` (hooks 9/9, errors 0); the forced check ran the base switch | same | shares autonomyfix: bedtimeenergydesire | [#1122 body](https://github.com/rodneypantonial/sims3-modernization/pull/1122) |
| `resortpoolhygienehh` | on | arm check | flipped by the arm check `autonomyfix-check` (hooks 9/9, errors 0); the forced check ran the base switch | same | shares autonomyfix: resortpoolhygiene | [#1122 body](https://github.com/rodneypantonial/sims3-modernization/pull/1122) |
| `decayfreezerestorehh` | on | arm check | flipped by the arm check `autonomyfix-check` (hooks 9/9, errors 0); the forced check ran the base switch | same | shares autonomyfix: decayfreezerestore | [#1122 body](https://github.com/rodneypantonial/sims3-modernization/pull/1122) |
| `funexittest` | off | A/B, kept off | his default off: rewind A/B, 4 arms of about 25 min: symptom 0 in every arm (fun-quick-exits-human=0, -pet=0); the fix acted 19,620 to 43,752 times per on-arm; two on-arms crashed, a split rerun (this fix alone vs the other three, twice each) passed all 4 arms, so neither half is tied to the crashes; kept off until an in-game case exists | his rewind A/B + split rerun, 12-14 | autonomyfix: funexittest, fun-quick-exits-human, fun-quick-exits-pet | [#1122 body](https://github.com/rodneypantonial/sims3-modernization/pull/1122) |
| `funexittesthh` | off | A/B, kept off | his default off, as funexittest | same | shares autonomyfix: funexittest | [#1122 body](https://github.com/rodneypantonial/sims3-modernization/pull/1122) |

## #1123 household move hangs (docs/2048)

Doc: `docs/2048-household-move-hangs.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `movefinish` | on | off/on outcome | forced check `movefinish` PASS: off=stays on=teleport; fix counter +1 | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | movehang: teleported, placed, near-skips, watchdog-arrive, watchdog-exit, orphans, deleted | [#1123 comment 7715014381](https://github.com/rodneypantonial/sims3-modernization/pull/1123#issuecomment-7715014381) |
| `movereachguard` | on | off/on outcome | forced check `reachguard` PASS: off=threwNullReferenceException on=returned/caught2 | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | movehang: caught, guard-exits | [#1123 comment 7715014381](https://github.com/rodneypantonial/sims3-modernization/pull/1123#issuecomment-7715014381) |
| `moveflagkeep` | on | off/on outcome | forced check `flagkeep` PASS: off=flagFalse on=flagTrue; fix counter +1 | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | movehang: flag-kept | [#1123 comment 7715014381](https://github.com/rodneypantonial/sims3-modernization/pull/1123#issuecomment-7715014381) |
| `automovelotpickhh` | on | forced check N/A | forced check `lotpickhh` N/A: no free private, apartment or dorm lot in the world | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | movefix: automovelotpick (one counter for both scopes) | [#1123 comment 7715014381](https://github.com/rodneypantonial/sims3-modernization/pull/1123#issuecomment-7715014381) |
| `movefinishhh` | on | arm check | arm check `bp-movehang` PASS 6.2 min (hooks 8/8, missed none), `bp-movefix16` PASS 6.1 min; the forced check ran the base switch | his queue mvh-1214a, Baseline-BP | shares movehang counters | [#1123 body](https://github.com/rodneypantonial/sims3-modernization/pull/1123) |
| `movereachguardhh` | on | arm check | as movefinishhh | same | shares movehang: caught, guard-exits | [#1123 body](https://github.com/rodneypantonial/sims3-modernization/pull/1123) |

## #1125 designerfunds (docs/2047)

Doc: `docs/2047-designer-funds.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `designerfunds` | on | off/on outcome | forced check `designer` PASS: off=28073 on=28573 (run k7 and run k9); `bp-allfix` arm check PASS 6.9 min + `bp-basefix-soak5` PASS 29.2 min, 0 errors, 0 script errors (his combined build, queue ball-1214j) | his `bp-forced-1214` runs k7, k9, Baseline-BP-Spring | moneyfix1214: available, could | [#1125 body](https://github.com/rodneypantonial/sims3-modernization/pull/1125); [#1125 comment 7715017292](https://github.com/rodneypantonial/sims3-modernization/pull/1125#issuecomment-7715017292) |

## #1126 dating fixes (docs/2050)

Doc: `docs/2050-dating-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `datenpcask` | on | off/on outcome | forced check `datelead` PASS: off=townie on=household | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build; run k7 PASS too | datingfix: datenpcask | [#1126 comment 7715018495](https://github.com/rodneypantonial/sims3-modernization/pull/1126#issuecomment-7715018495); [#1126 body](https://github.com/rodneypantonial/sims3-modernization/pull/1126) |
| `jiltbreakup` | on | off/on outcome | forced check `jilt` PASS: off=Fiancee/proposeTrue/breakupFalse on=Ex/proposeFalse/breakupTrue | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | datingfix: jiltbreakup | [#1126 comment 7715018495](https://github.com/rodneypantonial/sims3-modernization/pull/1126#issuecomment-7715018495) |
| `dateresult` | on | off/on outcome | forced check `dateresult` PASS: off=badDate0/2 on=badDate2/2 | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | datingfix: dateresult | [#1126 comment 7715018495](https://github.com/rodneypantonial/sims3-modernization/pull/1126#issuecomment-7715018495) |
| `groupmotiveraise` | on | off/on outcome | forced check `groupfun` PASS: off=10 on=80 | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build; run k7 PASS too | datingfix: groupmotiveraise | [#1126 comment 7715018495](https://github.com/rodneypantonial/sims3-modernization/pull/1126#issuecomment-7715018495); [#1126 body](https://github.com/rodneypantonial/sims3-modernization/pull/1126) |
| `ceremonylisten` | on | off/on outcome | forced check `ceremony` PASS: off=diednull/archnull on=diedset/archnull | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | datingfix: ceremonylisten | [#1126 comment 7715018495](https://github.com/rodneypantonial/sims3-modernization/pull/1126#issuecomment-7715018495) |
| `attractioncallgate` | on | off/on outcome | forced check `attractcall` PASS: off=calls1 on=calls0 | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | datingfix: attractioncallgate | [#1126 comment 7715018495](https://github.com/rodneypantonial/sims3-modernization/pull/1126#issuecomment-7715018495) |
| `nemesispartner` | on | off/on outcome | forced check `nemesis` PASS: off=True on=False | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build; run k7 PASS too | datingfix: nemesispartner | [#1126 comment 7715018495](https://github.com/rodneypantonial/sims3-modernization/pull/1126#issuecomment-7715018495); [#1126 body](https://github.com/rodneypantonial/sims3-modernization/pull/1126) |
| `phonedatecooldown` | on | off/on outcome | forced check `phonecool` PASS: off=False/cooldown on=True | his `bp-forced-1214` run k9, Baseline-BP-Spring, his combined build | datingfix: phonedatecooldown | [#1126 comment 7715018495](https://github.com/rodneypantonial/sims3-modernization/pull/1126#issuecomment-7715018495) |
| `datenpcaskhh` | on | arm check | arm hooks + soak only (his #1126 body lists the hh variants as not forced): `bp-allfix` arm check PASS 6.9 min + `bp-basefix-soak5` PASS 29.2 min, 0 errors, 0 script errors (his combined build, queue ball-1214j) | his combined build, 12-14 | shares datingfix: datenpcask | [#1126 body](https://github.com/rodneypantonial/sims3-modernization/pull/1126) |
| `jiltbreakuphh` | on | arm check | arm hooks + soak only (his #1126 body lists the hh variants as not forced): `bp-allfix` arm check PASS 6.9 min + `bp-basefix-soak5` PASS 29.2 min, 0 errors, 0 script errors (his combined build, queue ball-1214j) | his combined build, 12-14 | shares datingfix: jiltbreakup | [#1126 body](https://github.com/rodneypantonial/sims3-modernization/pull/1126) |
| `dateresulthh` | on | arm check | arm hooks + soak only (his #1126 body lists the hh variants as not forced): `bp-allfix` arm check PASS 6.9 min + `bp-basefix-soak5` PASS 29.2 min, 0 errors, 0 script errors (his combined build, queue ball-1214j) | his combined build, 12-14 | shares datingfix: dateresult | [#1126 body](https://github.com/rodneypantonial/sims3-modernization/pull/1126) |
| `groupmotiveraisehh` | on | arm check | arm hooks + soak only (his #1126 body lists the hh variants as not forced): `bp-allfix` arm check PASS 6.9 min + `bp-basefix-soak5` PASS 29.2 min, 0 errors, 0 script errors (his combined build, queue ball-1214j) | his combined build, 12-14 | shares datingfix: groupmotiveraise | [#1126 body](https://github.com/rodneypantonial/sims3-modernization/pull/1126) |
| `ceremonylistenhh` | on | arm check | arm hooks + soak only (his #1126 body lists the hh variants as not forced): `bp-allfix` arm check PASS 6.9 min + `bp-basefix-soak5` PASS 29.2 min, 0 errors, 0 script errors (his combined build, queue ball-1214j) | his combined build, 12-14 | shares datingfix: ceremonylisten | [#1126 body](https://github.com/rodneypantonial/sims3-modernization/pull/1126) |

## #1127 travel fixes (docs/2052)

Doc: `docs/2052-travel-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `earlydepcap` | on | off/on outcome | forced check `earlydep` PASS: off=household4/notInWorld0/sims0 on=household5/notInWorld1/sims1 | his `bp-forced-1214` run k10, Baseline-BP-Spring, his combined build | travelfix1214: earlydepcap | [#1127 comment 7716694812](https://github.com/rodneypantonial/sims3-modernization/pull/1127#issuecomment-7716694812) |
| `vachomerezone` | on | off/on outcome | forced check `vachome` PASS: off=deeds1 on=deeds0 | his `bp-forced-1214` run k10, Baseline-BP-Spring, his combined build | travelfix1214: vachomerezone | [#1127 comment 7716694812](https://github.com/rodneypantonial/sims3-modernization/pull/1127#issuecomment-7716694812) |
| `tripbillsmerge` | on | off/on outcome | forced check `tripbills` PASS: off=bills0 on=bills300 | his `bp-forced-1214` run k10, Baseline-BP-Spring, his combined build; run k7 PASS too | travelfix1214: tripbillsmerge | [#1127 comment 7716694812](https://github.com/rodneypantonial/sims3-modernization/pull/1127#issuecomment-7716694812); [#1127 body](https://github.com/rodneypantonial/sims3-modernization/pull/1127) |
| `midlifetripmerge` | on | off/on outcome | forced check `midlifetrip` PASS: off=marriedFalse/breakups0 on=marriedTrue/breakups2 | his `bp-forced-1214` run k10, Baseline-BP-Spring, his combined build | travelfix1214: midlifetripmerge | [#1127 comment 7716694812](https://github.com/rodneypantonial/sims3-modernization/pull/1127#issuecomment-7716694812) |
| `lasttriptime` | on | off/on outcome | forced check `lasttrip` PASS: off=0 on=14 | his `bp-forced-1214` run k10, Baseline-BP-Spring, his combined build | travelfix1214: lasttriptime | [#1127 comment 7716694812](https://github.com/rodneypantonial/sims3-modernization/pull/1127#issuecomment-7716694812) |
| `tripcostreset` | on | off/on outcome | forced check `tripcost` PASS: off=funds-100 on=funds0 (both arms end in the probe's NullReferenceException) | his `bp-forced-1214` run k10, Baseline-BP-Spring, his combined build | travelfix1214: tripcostreset | [#1127 comment 7716694812](https://github.com/rodneypantonial/sims3-modernization/pull/1127#issuecomment-7716694812) |
| `dyingtripend` | on | off/on outcome | forced check `dyingtrip` PASS: [path] off=threwNullReferenceException/skip0 on=returned/skip1 | his `bp-forced-1214` run k10, Baseline-BP-Spring, his combined build | travelfix1214: dyingtripend | [#1127 comment 7716694812](https://github.com/rodneypantonial/sims3-modernization/pull/1127#issuecomment-7716694812) |
| `portalboarding` | on | off/on outcome | forced check `portal` PASS: off=threwNullReferenceException/refused0 on=returnedFalse/refused1 | his `bp-forced-1214` run k10, Baseline-BP-Spring, his combined build | travelfix1214: portalboarding | [#1127 comment 7716694812](https://github.com/rodneypantonial/sims3-modernization/pull/1127#issuecomment-7716694812) |

## #1128 straycap (docs/2051)

Doc: `docs/2051-stray-cap.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `straycap` | on | off/on outcome | forced check `straycap` PASS: off=picked6/6 on=picked0/6 (run k7 and run k9); `bp-allfix` arm check PASS 6.9 min + `bp-basefix-soak5` PASS 29.2 min, 0 errors, 0 script errors (his combined build, queue ball-1214j) | his `bp-forced-1214` runs k7, k9, Baseline-BP-Spring | straycap: per-type blocked / trimmed / orphans, skipped | [#1128 body](https://github.com/rodneypantonial/sims3-modernization/pull/1128); [#1128 comment 7715020026](https://github.com/rodneypantonial/sims3-modernization/pull/1128#issuecomment-7715020026) |

## #1115 service fixes (docs/2040), in the base

Doc: `docs/2040-service-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `policeprank` | on | off/on outcome | forced check PASS (daytime prank): off=RouteToLot,DontPlayWithThePhone,\|picking=False\|teen=False on=RouteToLot,RoundUpTeens,\|picking=True\|teen=True | his `bp-forced-1214` run k4 | servicefix: policeprank | [#1115 comment 7702514573](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7702514573) |
| `burglarcriminal` | on | off/on outcome | forced check PASS: off=sendTrue/requestedTrue on=sendFalse/requestedFalse | his `bp-forced-1214` run k5, Baseline-BP-Spring, his combined build | servicefix: burglarcriminal | [#1115 comment 7702514573](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7702514573) |
| `repoarrivesettle` | on | off/on outcome | forced check PASS: off=debt500 on=debt0 (EA's Leave throws in both arms, a test artifact; debt read before it) | his `bp-forced-1214` run k5, Baseline-BP-Spring, his combined build | servicefix: repoarrivesettle | [#1115 comment 7702514573](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7702514573) |
| `policeprankhh` | on | arm check | arm check `servicefix-check` PASS 6.2 min (hooks 9/9 in his PR, errors 0); soak `bp-basefix-soak4-kc` PASS 28.9 min, counters 0 | Baseline-BP / Baseline-BP-Spring | shares servicefix: policeprank | [#1115 comment 7696028699](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7696028699) |
| `burglarcriminalhh` | on | arm check | arm check `servicefix-check` PASS 6.2 min (hooks 9/9 in his PR, errors 0); soak `bp-basefix-soak4-kc` PASS 28.9 min, counters 0 | Baseline-BP / Baseline-BP-Spring | shares servicefix: burglarcriminal | [#1115 comment 7696028699](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7696028699) |
| `repoarrivesettlehh` | on | arm check | arm check `servicefix-check` PASS 6.2 min (hooks 9/9 in his PR, errors 0); soak `bp-basefix-soak4-kc` PASS 28.9 min, counters 0 | Baseline-BP / Baseline-BP-Spring | shares servicefix: repoarrivesettle | [#1115 comment 7696028699](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7696028699) |
| `carpoolreset` | off | arm check | arm check PASS; soak counter carpoolreset=0 (did not come up). His PR default on; off in the base (our v0.3.5 call), unchanged here | same | servicefix: carpoolreset | [#1115 comment 7696028699](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7696028699) |
| `maidbonehildaquit` | off | arm check | arm check PASS; soak counter 0. His PR default on; off in the base, unchanged here | same | servicefix: maidbonehildaquit | [#1115 comment 7696028699](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7696028699) |
| `maidactiveonly` | off | arm check | his default off (design call); arm check PASS; soak counter 0 | same | servicefix: maidactiveonly, maidactiveonlycap | [#1115 comment 7696028699](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7696028699) |
| `maidactiveonlyhh` | off | arm check | his default off | same | shares servicefix: maidactiveonly | [#1115 comment 7696028699](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7696028699) |

## #1116 moodlet fixes (docs/2041), in the base

Doc: `docs/2041-buff-fixes.md`.

| switch | default | evidence kind | what he reported | run / set | counter (status line) | source |
|---|---|---|---|---|---|---|
| `fulfilledaxis` | on | off/on outcome | forced check PASS: off=RareDelicacy:Fulfilled,SharedGreatIdea:Fulfilled on=RareDelicacy:Happy,SharedGreatIdea:Happy | his `bp-forced-1214` run k5, Baseline-BP-Spring, his combined build | bufffix: fulfilledaxis, fulfilled-loaded | [#1116 comment 7702515410](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7702515410) |
| `zeromoodbuffs` | on | off/on outcome | forced check PASS: off=0 on=10 | his `bp-forced-1214` run k5, Baseline-BP-Spring, his combined build | bufffix: zeromoodbuffs | [#1116 comment 7702515410](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7702515410) |
| `travelbuffsideeffects` | on | off/on outcome | forced check PASS on a household Sim: off=100 on=-50; skip counter on=1 off=0 (run k7 PASS too) | his `bp-forced-1214` run k5, Baseline-BP-Spring, his combined build | bufffix: travelbuffsideeffects | [#1116 comment 7702515410](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7702515410); [#1127 body](https://github.com/rodneypantonial/sims3-modernization/pull/1127) |
| `singedreact` | on | off/on outcome | forced check PASS: off=0 on=3 (k5); k8 PASS off=0 on=3 with 3 household witnesses (k7 N/A, none in range) | his `bp-forced-1214` run k5, Baseline-BP-Spring, his combined build; run k8 | bufffix: singedreact | [#1116 comment 7702515410](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7702515410); [#1116 comment 7712358924](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7712358924) |
| `meditatementalcat` | on | off/on outcome | forced check PASS: off=null on=Scared. His PR default off; ON in the base (our call, docs/2041), unchanged here | his `bp-forced-1214` run k5, Baseline-BP-Spring, his combined build | bufffix: meditatementalcat | [#1116 comment 7702515410](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7702515410) |
| `fulfilledaxishh` | on | arm check | arm check `bufffix-check` PASS 6.2 min (hooks 11/11 in his PR, errors 0); soak `bp-basefix-soak4-kc` PASS 28.9 min, counters 0 | Baseline-BP / Baseline-BP-Spring | shares bufffix: fulfilledaxis | [#1116 comment 7696029196](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7696029196) |
| `zeromoodbuffshh` | on | arm check | arm check `bufffix-check` PASS 6.2 min (hooks 11/11 in his PR, errors 0); soak `bp-basefix-soak4-kc` PASS 28.9 min, counters 0 | Baseline-BP / Baseline-BP-Spring | shares bufffix: zeromoodbuffs | [#1116 comment 7696029196](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7696029196) |
| `travelbuffsideeffectshh` | on | arm check | arm check `bufffix-check` PASS 6.2 min (hooks 11/11 in his PR, errors 0); soak `bp-basefix-soak4-kc` PASS 28.9 min, counters 0 | Baseline-BP / Baseline-BP-Spring | shares bufffix: travelbuffsideeffects | [#1116 comment 7696029196](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7696029196) |
| `singedreacthh` | off | arm check | arm check `bufffix-check` PASS 6.2 min (hooks 11/11 in his PR, errors 0); soak `bp-basefix-soak4-kc` PASS 28.9 min, counters 0; his default off (needs an A/B first) | Baseline-BP / Baseline-BP-Spring | shares bufffix: singedreact | [#1116 comment 7696029196](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7696029196) |
| `meditatementalcathh` | on | arm check | arm check `bufffix-check` PASS 6.2 min (hooks 11/11 in his PR, errors 0); soak `bp-basefix-soak4-kc` PASS 28.9 min, counters 0 | Baseline-BP / Baseline-BP-Spring | shares bufffix: meditatementalcat | [#1116 comment 7696029196](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7696029196) |

## PR switches that are not switches on this branch

Taken out of the #1115 / #1116 imports for v0.3.5 (3fe9e285b: their hooks ran retyped game code instead of the game's own method); never released. Listed so the runs are not lost.

| switch | PR | what he reported | source |
|---|---|---|---|
| `policeprankcurfew` | #1115 | forced check PASS (curfew hours, run k2): off=RouteToLot,Leave,exited on=RouteToLot,RoundUpTeens | [#1115 comment 7702514573](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7702514573) |
| `cozyfirerestore` | #1116 | forced check N/A in k5, PASS in run k8: off=absent on=value10 | [#1116 comment 7712358924](https://github.com/rodneypantonial/sims3-modernization/pull/1116#issuecomment-7712358924) |
| `butlerweeklyactive` | #1115 | arm check + soak, counter 0 | [#1115 comment 7696028699](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7696028699) |
| `firefightercharge1` | #1115 | arm check + soak, counter 0 | [#1115 comment 7696028699](https://github.com/rodneypantonial/sims3-modernization/pull/1115#issuecomment-7696028699) |

## No off/on outcome and no counter above 0

170 switches have only an arm check, a soak with counter 0 or a forced check N/A: the `arm check` and `forced check N/A` rows above. Not counted: `funexittest` / `funexittesthh` (off), whose A/B counted 19,620 to 43,752 acts per on-arm with no symptom in any arm.
Base switches among them (hh twins left out):

- #1087: `socialdesiretarget`
- #1088: `studybuffbonus`, `geniusiqboost`, `lunacychance`
- #1089: `forcedtraitroom`, `simbotwatergate`, `hydrophobicwaterplay`, `mermaidhydrophobic`
- #1101: `ltrgainloss`, `kissmakeupliking`, `petbffactor`, `petbonushuman`, `dislikeschildrenvisit` (off)
- #1103: `hecklefailscale`, `ufogemweights`, `horsethoughtballoon`
- #1104: `evilfirelaugh`, `dancetargetexit`, `mournguard`, `heartbrokentravel`, `vampiredangeronenter` (off), `shycountfilter` (off)
- #1105: `akttfix`, `juicedromance`, `frankentopicbot`
- #1106: `bsltwguard`, `ltwretest`, `ltwrecurse`, `ltwcashcount`, `ltwcountnull`, `ltwcareerhighest`
- #1109: `inlawmarriedonly`, `newbornparentltr`, `paparazzizeroweight`
- #1110: `vampcuretrait`, `zombieflagswap`, `zombiegohomehh`, `curebite` (off), `brainfreezechance` (off)
- #1111: `resurrectmarryable`, `npcageoccult`, `twingenderdraw`, `lifefruitextend`, `tripregnancymerge`, `supervampelder`, `petaginground`, `lifespantext`
- #1112: `reportsalarmkeep`, `skillstipendload`, `xplossbuffs`, `overmaxgoal`, `embezzleclamp`
- #1113: `horsethrowrider`, `horsemountltr`, `horsesleepspot`, `shoostrayroute`, `littledoggreet`, `littledoggrowl`, `litterboxnausea`, `feedtreatskittish`, `lazyracing`
- #1117: `boardingmovein`, `automovelotpick`, `privatelotcarpool`, `kickoutofflot` (off)
- #1118: `mausoleumghostguard`
- #1119: `giftodds` (off)
- #1115: `carpoolreset` (off), `maidbonehildaquit` (off), `maidactiveonly` (off)

## 2026-12-21 forced repros (#1110, #1111, #1113)

From the "In-game proof" section of the PR descriptions (contributor-reported, his build and harness, not re-run by us). All: off BROKEN, on FIXED, errors 0. Counter numbers are his; ours are slots 9591-9609.

| Switch | PR | would / fixed, off -> on |
|---|---|---|
| `lazyracing` | [#1113 body](https://github.com/rodneypantonial/sims3-modernization/pull/1113) | 22946=1, 22947 0 -> 1, errors 0 |
| `zombieflagswap` | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) | 22808=1, 22809 0 -> 1, errors 0 (second batch) |
| `werewolfvoice` | [#1110 body](https://github.com/rodneypantonial/sims3-modernization/pull/1110) | 22812=1, 22813 0 -> 1, errors 0 |
| `resurrectmarryable` | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) | 22840=1, 22841 0 -> 1, errors 0 |
| `lifefruitextend` | [#1111 body](https://github.com/rodneypantonial/sims3-modernization/pull/1111) | 22849=1, 22850 0 -> 1, errors 0 |

No case used a household Sim (`fixed hh` 0), so the `hh` twins are ON as twins, not proven. The lazyracing load repair (22949) and the werewolf way back to human (22828) stayed 0. The PRs list more proven fixes; only these five were turned on (Rodney 2026-12-22).
