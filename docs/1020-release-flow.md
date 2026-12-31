# 1020: Release flow: from the RC sha to a published release in under 2 h, with one OK and no agent step

2026-12-15. Design, plus proving code for two parts: `tools/release/pre-gate.ts` (the one pre-gate command, §3) and `tools/release/release-combine.ts` (diff classes, edition manifest checks and the combine, §4 and §7). No game run, nothing tagged or published. Base: `release/v035-final-7` at de041d1da (all v0.3.5 release-tool fixes). The `rcBase` fix (fault 5) is task R4, branch `redemptor/rcbase-regex-final7-1215` at a6bf72e60; it is referenced here, not redone. All times are UTC (PHT = UTC+8). Appendix A is the v0.3.5 RCA this design answers.

## Short answer

- **Goal (Rodney, 12-15):** after Rodney's one OK, scripts, CI and one human take a release to the end. Agents may help fix a failure, but they are never a step of the flow.
- **Why:** v0.3.5 lost about 385 min between the OK and the release. No product bug caused it: five tool-chain faults surfaced one at a time, all after both game gates (Appendix A).
- **One command before the first gate.** `pre-gate.ts` runs every check that can fail at publish time on the RC sha:
  - the publish zip version check;
  - the package pins;
  - the release defaults;
  - the public strip, scrub and guard;
  - the public CI `node` job and the tag-only `release` job, both on the stripped tree.
  Run on the real v0.3.5 candidate shas, it stops at faults 1, 2, 3 and 5 [verified, §3.3]. Fault 4 cannot be caught by a check: it is removed by making the gate verdict a function of the sha (§5).
- **Two editions, one code line, one combine.** Both laptops build and gate the same sha. Each one runs `release-edition.ts` (proposed) and publishes a result, not a branch: an edition manifest and the built files, as assets of a draft release on the dev repo. A combine script, run by GitHub Actions on the dev repo, checks both manifests against each other and against the assets. It stops with one reason line and a resume command, or it prints the publish set.
- **A new sha does not always mean two new gates.** The diff between the gated sha and the new one is classed as `product`, `texts` or `tools` (§4). Only `product` voids the edition manifests. On 12-15 that rule would have carried both gates over for final-5 and final-6. That is 3 of the 4 extra candidate shas.
- **Budget:** about 58 min on the critical path. With one tools-only fix loop and 20 min of slack for Rodney's OK it is about 101 min (§2.2). On 12-15 the same span took 385 min.

## 1. Constraints this design keeps

- **The human gate stays.** Releases, tags, public posts and public PRs need Rodney's own word: one OK per release, scoped to a sha and a text digest (§2.3). Nothing here tags, releases or pushes to the public repo by itself.
- **Game gates stay on the laptops:**
  - the EA laptop (EA app 1.69.47);
  - the Steam laptop (Steam 1.67).
  A package or native change always gets both full gates and both start tests. The light path (§4) applies only when the packages, native code and release texts are byte-identical.
- **Public strip.** `tools/public-strip*.json` stays as it is. The design adds files to strip (the dev-only workflow, §7.2) and never removes a rule.
- **No local state in a verdict.** A verdict reads no local branch name, no wall clock and no per-machine file that the other laptop cannot see (§5).

## 2. The new flow

### 2.1 Step order

| # | Step | Where | Command | Agent today? |
|---|---|---|---|---|
| S0 | RC cut. The release branch tip is the RC sha. Both laptops hold their game queues for the release window, so no clouding job runs into the start test. | dev, both laptops | `git push dev release/<ver>`. The laptops run `hold.ts on release-<tag>` from S2 of `release-edition.ts` | yes (relayed in PR #3) |
| S1 | Pre-gate P1-P7 on the RC sha (§3), plus mutation records for changed core files that have none yet (§5.4) | dev GitHub Actions, ubuntu | `node tools/release/pre-gate.ts --ref <sha> --tag <tag> --prev-ini .. --prev-package .. --json pre-gate.json` | yes (the dry run, 06:30 PHT, after both gates) |
| S2 | Build the edition's files from the RC sha: `ts3fixes.package`, plus the `ts3native-ea169` zip on the EA laptop | each laptop, in parallel | `release-edition.ts` step `build` | yes |
| S3 | Edition pre-gate on the built package | each laptop | `pre-gate.ts --until P3 --package build/ts3fixes.package` | no check today |
| S4 | Gate: `selftest-all --timing`, then `gate-check --full-timing` with an explicit base sha and the audit clock pinned (§5) | each laptop, in parallel | `release-edition.ts` step `gate` | yes (base, rows, mutation records) |
| S5 | Start test with the built package (folder pin by sha256) | each laptop | `release-edition.ts` step `start-test` (queue + `verdict.ts`) | yes |
| S6 | Upload the built files to the dev draft release, write the manifest, push it to `release-state/<tag>` | each laptop | `release-edition.ts` step `upload` | n/a |
| S7 | Combine (§7) | dev GitHub Actions, triggered by the push to `release-state/<tag>` | `node tools/release/release-combine.ts --sha .. --tag .. --manifests .. --assets .. --pre-gate ..` | yes (cross-machine relay) |
| S8 | Rodney's OK for this sha and text digest | Rodney | one word, given ahead or now (§2.3) | relayed by agents |
| S9 | Publish, resumable (§8) | the laptop that holds the public token (the EA laptop today) | `node tools/publish-public.ts release <tag> --ref <sha> ... --yes` (Rodney's OK); `--resume` after a stop | yes (finished by hand) |

S2 does not wait for S1, because a build is not a gate. S4 waits for a PASS pre-gate record of the same sha, so no game gate starts on a sha whose publish would fail. A failure anywhere prints one reason line and the command that resumes from that step. An agent is then optional: it may read the reason and write the fix commit.

### 2.2 Time budget (gate times from the PR #3 comments)

| Step | Budget (min) | Basis |
|---|---|---|
| S1 pre-gate | 10, in parallel with S2-S3 | Public CI node job 2 min 52 s (public job 152309877078). Release job 19 s (152311596848). Strip, scrub and guard: seconds here [verified, §3.3]. Mutation records only for blobs without a note [inferred] |
| S2 build | 10 | [inferred]: no build time is given in the comments |
| S3 edition pre-gate | 1 | P1-P4 run in seconds here [verified] |
| S4 gate | 15 | EA: full selftest `--timing` about 9 min (7706610624). EA gate 02:43-02:55Z on 4fae22316 (7721465893, 7721689656). Steam: 12 min with the records in place (7722322587, 7722549903), 19 min on final-3 (7714371748 21:24Z, start test 21:43Z in 7715151300). The 84 min on final-4 (7718055489, 7719483042, 7719818604) went into making mutation records one by one, which §5.4 removes |
| S5 start test | 15 | Steam 5 min (21:43-21:48Z, 7715151300). "About 14 min" including the game start (7714371748). EA smoke about 10 min [R: note]. The 19 min wait behind a clouding job (01:21-01:40Z, 7719531317, 7720197990) is removed by the S0 hold |
| S6 upload + manifest | 2 | [inferred] |
| S7 combine | 3 | [inferred]: REST reads and hashes only |
| S8 OK | 0 on the path if given ahead | On 12-15 Rodney approved "as soon as both gates and both start tests have passed" (7717146818) |
| S9 publish | 12 | Publish 3 took 10 min end to end (PR checks 06:04-06:08Z, tag run 06:08-06:12Z, published 06:14Z; public run 49476687443) |
| **Critical path** | **58** | max(S1, S2+S3) 11 + S4 15 + S5 15 + S6 2 + S7 3 + S9 12. The two laptops run S2-S6 in parallel; the slower one sets the path |
| Reserve: one tools-only fix loop | 23 | Fix commit 10 [inferred] + pre-gate 10 + combine 3. No laptop work: both manifests carry over (§4) |
| Reserve: Rodney's OK not given ahead | 20 | [inferred] |
| **Total with reserves** | **101** | Under the 2 h goal. A product fix loop costs S2-S7 again, about 46 min. One product loop alone fits in 2 h (58 + 46 = 104), but not together with both reserves |

**Critical path between the laptops.** The Steam laptop was the slower one every time on 12-15: two nudges before it started, a late relay, a queue behind clouding, and mutation records. Nothing waits for the other laptop until S7, so the path is the slower laptop's S2-S6. Every late start is removed by S0 and S1. The remaining risk is one laptop being offline. The combine names the missing manifest and the command to run there, and that line is the whole request (§10).

### 2.3 Rodney's one OK

- **What the OK names.** It names the tag, the RC sha and the digest of the release texts: the CHANGELOG section, PLAYERS.md and the README lines that the publish shows. It can be given ahead ("publish when it lands", as on 12-15) or after S7.
- **When it still holds.** A later sha keeps the OK only when its diff class is `tools`. A `texts` diff changes the digest and needs a new word. A `product` diff needs new gates first.
- **No relay.** This removes the 07:48 PHT relay that named the wrong sha (7717855872, corrected by 7717857924). The publish step prints the sha and the text digest it will publish, and Rodney's word names them.
- **Where the OK is typed.** Option A (default): Rodney runs or approves S9 on the laptop that holds the public token. Option B: a GitHub Environment with Rodney as the required reviewer on the dev repo's publish job. That needs the public-repo token as a dev Actions secret, so it is a question for Rodney (§13).

## 3. Pre-gate: one command, first reason

### 3.1 Checks

`node tools/release/pre-gate.ts --ref <sha> --tag vX.Y.Z --prev-ini <shipped ini> --prev-package <shipped package> [--package <built>]... [--public-paths <file>] [--from Pn] [--until Pn] [--json <out>] [--publish-dry-run]`

Exit codes: 0 when every check passes; 1 on the first failure, with `PRE-GATE FAIL Pn <sha>: <reason>` and a `resume:` line; 2 on bad usage. The tree comes from `git archive <ref>`. The check functions come from that tree too: `<ref>`'s own `publish-public.ts` and `release-defaults-check.ts` judge it, because those are the files that would publish it. Only the CI job runners fall back to pre-gate's own copy, when `<ref>` predates them. The jobs themselves are always `<ref>`'s `build.yml`.

| Id | Check | Catches |
|---|---|---|
| P1 | No built or kit file in the tree | a binary in a public sync |
| P2 | The tag has the form vX.Y.Z. `--native-version` equals `TS3NATIVE_VERSION`. A CI-style zip of the source version passes `<ref>`'s `verifyZip` | fault 5 |
| P3 | `verifyPackage` + `pinnedTuningOff` on the tuning template (`tools/setup/build-fixes.ts`) and on each `--package` | fault 1 |
| P4 | `release-defaults-check` against the previous release's shipped ini and package (the public release assets, read over REST) | a default dropped since the last release |
| P5 | The strip lists, personal-name scrub, guard patterns and binary check, as `publish-public.ts` applies them | a private file in the public tree |
| P6 | The public CI `node` job of `<ref>`'s `build.yml`, run on the stripped tree with CI=true | fault 2 |
| P7 | The public CI `release` job scripts, run on the stripped tree with gh, zip and sha256sum stubbed | fault 3 |
| P8 | Only with `--publish-dry-run`: `publish-public.ts release <tag> --ref <sha>` as a dry run. It reads the public repo and never passes `--yes` | anything only the real clone shows |

The pre-gate writes a record: the sha, the input hashes, the verdict, the range (`P1-P7`) and the checks. The record has no time in it, so the same sha with the same inputs always gives the same record.

### 3.2 Where it runs

- **On the dev repo's GitHub Actions (ubuntu).** P1-P7 need no game files, no token and no network except reads of the public repo: the previous release assets and the public path list. P6 belongs on an ubuntu GitHub runner, because public CI runs there. On this Linux sandbox, P6 of final-6 failed on `tools/harness/reap-watchers.ts --self-check` ("orphan killed"), a process-model check that public CI passed [verified]. A laptop run of P6 is a Windows run and can differ the same way.
- **On each laptop as the edition pre-gate.** `--until P3 --package <built>` checks the real built package in seconds, before that laptop's gate.

### 3.3 Run on the real v0.3.5 candidates [verified, this branch]

Inputs: the v0.3.4 public assets as the previous release, and the public main path list read over REST. P8 was not run, because it reads the public repo through a full clone.

| sha | Run | Result | Fault |
|---|---|---|---|
| 429e60cb16 (final-3) | from P1 | `P2 FAIL the publish zip check refuses the source version 0.36.350-v035rc1: asi version 0.36.350, want ts3native 0.36.350-v035rc1` | 5 |
| 429e60cb16 | `--from P3` | `P3 FAIL package tuning: tuning kCloudedSaveComplete=False in tools/setup/build-fixes.ts: pinned to True` | 1 |
| 6bed6128d (final-4) | `--from P5` | P5 ok, 124 files stripped. `P6 FAIL public CI node job: node tools/selftest-all.ts --ci: ... FAIL tools/selftest-all.ts` | 2 |
| 4fae22316 (final-5) | `--from P7` | `P7 FAIL public CI release job: docs/PLAYERS.md does not list: kPlantAlarmRepair` | 3 |
| 06fe70f0b (final-6) | `--from P3` | P3, P4 and P5 ok. P6 failed only on the sandbox-only reap-watchers check (§3.2) | none |
| de041d1da (final-7) | `--until P4` | `P2 FAIL` (fault 5, open until R4 merges) | 5 |
| a6bf72e60 (final-7 + R4) | `--until P4` | `PRE-GATE PASS (P1-P4)` | none |

All five faults were present on 12-15 before the first gate of final-3. One pre-gate run on 429e60cb16 at about 20:45Z on 12-14 would have shown them in four rounds of minutes: P2, then P3, P6 and P7. Instead each one cost a round of two gates.

## 4. Diff classes and carry-over

`release-combine.ts --classify <from> <to>` classes a diff. The worst class among the changed paths wins.

| Class | Paths | EA laptop | Steam laptop | Also |
|---|---|---|---|---|
| product | `mods/**`, `native/**` (ini included), `tools/setup/build-fixes.ts` and `fixes.json` (the package defaults), `tools/ea-ini.ts`, `tools/ini-sections.json`, `.github/workflows/build.yml` (CI builds the public asi) | full gate + start test | full gate + start test | pre-gate |
| texts | `CHANGELOG.md`, `README.md`, `docs/PLAYERS.md`, `docs/release-notes/**`, `release/mts/**` | manifest carries over | manifest carries over | pre-gate, and Rodney's OK on the new text digest (§2.3) |
| tools | everything else: tools, docs, queues, registries, strip lists | manifest carries over | manifest carries over | pre-gate. One laptop runs `selftest-all --carry --timing` only when the diff reaches a LOCAL_ONLY check (Windows csc). Everything else is covered by P6 |

**How a Steam result carries over.** The Steam manifest names the sha it was gated on (`sourceSha`). When the combine runs for a newer sha, it classes `sourceSha..sha`. For a `tools` or `texts` diff it accepts the manifest and notes `carried over (<class> diff)`. For a `product` diff it stops with `both editions re-gate`. The built files are not rebuilt, so the uploaded assets stay the files that were gated and start-tested. A carried manifest is never rewritten by a laptop: the combine sets `carriedFrom` in its own output only.

**The v0.3.5 candidates, classed by the tool [verified]:**

| Diff | Class |
|---|---|
| 429e60cb16 → 6bed6128d | product (the kept hook bodies) |
| 6bed6128d → 062ecf452 | tools |
| 062ecf452 → 4fae22316 | tools |
| 4fae22316 → 06fe70f0b | texts (the PLAYERS line) |
| 06fe70f0b → de041d1da | tools |

With the pre-gate, final-4's two check fixes (fault 1, fault 2) and the PLAYERS line would have landed before the first gate. The kept hook bodies would have been the one product change. Policy: once the RC is cut, a fix commit is tools-only or texts-only. A product change goes to the next candidate, unless it fixes a blocker (Appendix A, fault 1, root cause 2).

**Why the light path is safe.** A `tools`/`texts` diff leaves every file that the game loads or that CI builds byte-identical. The build inputs are `mods/`, `native/`, the tuning template, the EA ini generator and `build.yml`. The combine also checks that the assets still have the manifest hashes. What changed is either checked by the pre-gate on the new sha (P1-P7) or never reaches a player. Rodney still has to OK this rule, because today a release gate needs a fresh full stamp per laptop (`gate-check.ts` `freshStampGate`) (§13).

## 5. Gate reproducibility

A release gate verdict must be a function of the RC sha and of inputs named in the manifest.

1. **Explicit base sha.** Today `gate-check.ts:546` reads `const base = v.base ?? 'master'`, and lane-gate (`audit/pins.ts:43`) compares pins with that base [verified]. On 12-15 the EA laptop's local `master` dated from 12-03 (Appendix A, fault 4). The change: for a `--full-timing` gate on a `release/*` branch, gate-check refuses a missing `--base`. `release-edition.ts` passes the previous release's tag commit on dev, as a full sha, and writes it into the manifest. The combine refuses a manifest whose `gate.base` is not a 40-hex sha (coded in `validate`).
2. **No clock flip.** `audit/env.ts:34` `PROMOTE_AT` turns proposals into violations at a fixed time. `envFor` already takes the clock from `TS3_AUDIT_NOW_MS` when it is set (`env.ts:62`) [verified]. `release-edition.ts` sets `TS3_AUDIT_NOW_MS` to the RC sha's committer time and writes it into the manifest as `gate.auditNow`. A promotion after the RC cut cannot flip that sha's gate, and a later re-gate of the same sha gives the same verdict. New promotions still apply to the next RC, whose commit is newer. Rule for whoever sets `PROMOTE_AT`: never inside an announced release window. With the pinned clock this rule is a courtesy, not a safety need.
3. **builds.json rows by identity.** Today `checkBuild` needs a row that names the branch slug (`gate-check.ts` `c.buildsAdded.some(l => l.includes(c.slug))`). A new branch name therefore needed alias rows and a new sha (4fae22316). The change: in release mode the build check accepts any row whose identity equals the edition's built files, whatever its name. For the asi the identity is sha256 + version; for the package it is `tuningDigest` (+ `srcDigest`), which is how `builds.ts` already identifies a package [verified, `tools/builds.ts:13-20`]. This is feasible: the rows of the RC's lanes already carry these digests.
4. **Mutation records travel.** A record is keyed by blob (`gate-check.ts:94`), but it lives in one machine's `probe-out/mutation`. On 12-15 records were copied through a share (7714955015) or made again serially on the Steam laptop (7719483042). The change: `--run-mutants` also writes the record as a git note (`refs/notes/mutation`, like `refs/notes/gates`, docs/1015 N3), and gate-check reads notes as well. S1 makes the missing ones once on CI, so neither laptop runs mutants for a release.

## 6. Edition manifest and the one command per laptop

### 6.1 Schema (version 1, coded as `Manifest` and `validate` in `release-combine.ts`)

```json
{
  "schema": 1, "edition": "steam", "tag": "v0.3.6", "sourceSha": "<40 hex: the sha built and gated>",
  "game": "Steam 1.67",
  "gate": { "verdict": "PASS", "base": "<40 hex>", "fullTiming": true, "selftestTree": "<tree sha of the stamp>",
            "auditNow": "<RC committer time>", "logSha256": "<sha256 of the gate-check --json output>" },
  "startTest": { "verdict": "PASS", "queue": "release-start-steam", "logSha256": "<sha256 of the verdict.ts digest>" },
  "preGate": { "verdict": "PASS", "sha256": "<sha256 of the edition pre-gate record>" },
  "artifacts": [ { "name": "ts3fixes.package", "kind": "ts3fixes", "sha256": "<file>", "tuningDigest": "<..>", "srcDigest": "<..>" } ]
}
```

- **The EA manifest** also lists `ts3native-ea169.zip` (kind `zip`) and names its package `ts3fixes-ea169.package` on the draft.
- **Logs** stay on the laptop. Only their sha256 travels: they can hold local paths, and the manifest may become public through the release.
- **Where the manifest goes.** It goes to `release-state/<tag>:editions/<edition>.json`, a side branch that is never merged, and not onto the release branch. A commit on the release branch would move the sha that the manifests name.
- **Where the built files go.** They go as assets of a draft release on the dev repo, never as git blobs.

### 6.2 `release-edition.ts <tag> --sha <sha>` (proposed, not coded)

Each step is idempotent and resumable (`--from <step>`). Every stop prints one reason line and the resume command.

1. `checkout`: a clean worktree of the release branch at `<sha>`. It refuses another sha.
2. `hold`: `hold.ts on release-<tag>`, then `hold.ts wait-job-end`. Both are existing tools, so no new game job starts during the release window.
3. `build`: the package (`tools/setup/build-fixes.ts`), plus the EA zip on the EA laptop. Then `builds.ts check` against the identity row.
4. `edition-pre-gate`: `pre-gate.ts --ref <sha> --until P3 --package build/ts3fixes.package --json`.
5. `wait-pre-gate`: polls the dev repo (REST, read-only) for the PASS record of `<sha>`, with a managed wait (`waitfor.ts`) and a deadline.
6. `gate`: `selftest-all.ts --timing`, then `gate-check.ts --branch release/<ver> --base <prev release sha> --full-timing`, with `TS3_AUDIT_NOW_MS` set (§5).
7. `start-test`: the edition's start queue with the built package as a folder pin (sha256), then `verdict.ts`.
8. `upload`: draft-release assets (REST upload) and the manifest pushed to `release-state/<tag>`.
9. `release`: `hold.ts off`.

## 7. Combine

### 7.1 Checks (coded: `combine()` in `release-combine.ts`, with a self-check)

Each check stops with one reason line and the command that resumes, usually on the laptop it names.

1. A pre-gate record of this sha with verdict PASS and range P1-P7 or P1-P8. A partial `--until` record does not count.
2. Both manifests are present, `validate` passes (full shas, `gate.base` a sha, `--full-timing`, digests present), and both name the tag.
3. Each manifest's `sourceSha` is this sha, or the diff from it is `tools`/`texts` (carry-over, §4). A `product` diff stops: `both editions re-gate`.
4. Both gate verdicts are PASS. The start test is PASS on every manifest gated on this sha. The edition pre-gate is PASS.
5. Every manifest artifact is on the draft, with the same sha256.
6. Both editions built the same ts3fixes: equal `srcDigest` and `tuningDigest`. One package ships for both editions; on 12-15 that was the Steam-built file (7725616015).
7. Output, the publish set: `ts3fixes.package` from the Steam manifest and `ts3native-ea169-<tag>.zip` from the EA manifest. The Steam `ts3native-<tag>.zip` is built by the public tag's CI, and `publish-public.ts` verifies it (`verifyZip`). With Rodney's OK, S9 then runs the publish with exactly these files and this sha.

### 7.2 What GitHub Actions on the dev repo can do, and what stays on the laptops

| Dev GitHub Actions (no game, no EA files) | Laptops (game files, the game) |
|---|---|
| S1 pre-gate P1-P7 (and P8: reads the public repo) | building `ts3fixes.package` against each edition's game assemblies |
| mutation records for changed core files (node only) | the EA zip from the EA laptop's tested build |
| S7 combine: REST reads of the manifests and the draft assets, sha256 of the assets | `selftest-all --timing` (TIMING checks need the machine and its lock), C# offline tests (Windows csc) |
| status line per sha for both laptops (reads only) | `gate-check --full-timing` (queue dry-runs read `game-copy`) |
| | start test in the game |
| | S9 publish while the public token stays on a laptop (Option A, §2.3) |

The workflow file `.github/workflows/release-dev.yml` would be dev-only, so it gets a new `remove` entry in `tools/public-strip.json`. That adds a rule and removes none. Workflow runs of a private repo use the account's included Actions minutes: about 15-20 min per release [inferred]. That is a question for Rodney (§13).

## 8. Publish resumability

`publish-public.ts release --yes` today runs these steps in a fixed order: push, PR, checks, merge, tag, watch the tag run, verify the draft zip, upload the package, publish. A stop after the tag (fault 5) leaves a tag and a draft, and the rest was finished by hand. The design:

- **Every check that can fail runs before the first network write.** The steps after the tag are re-checked before the push: the version and zip check (P2), the package pins (P3) and the tag-only release job (P7), all on the committed tree. The tag build cannot fail on a check the dry run did not run, with one exception: the native jobs, which run in the PR checks before the merge.
- **Each step after the push checks its own state first and skips when it is already done:**

| Step | Done when | Conflict (stop, Rodney decides) |
|---|---|---|
| push | the remote branch is at the commit | the branch is at another commit |
| PR | an open or merged PR exists for the branch | |
| merge | the PR is merged (the merge sha is read back) | |
| tag | `refs/tags/<tag>` points at the merge sha | it points at another sha: a tag move is a public action |
| watch | the tag's build.yml run for that sha (`pickTagRun`) is a success | |
| verify zip | pure; always runs again | |
| upload | the asset exists with the same sha256 | a different file under that name |
| publish | the release is not a draft and is Latest | |

- **A journal of the steps.** `probe-out/publish/<tag>.json` records each finished step and its sha, and `--resume` starts at the first step not done. With that, fault 5 would have been one re-run after the R4 fix, not a hand finish.

## 9. Steps that need an agent today, and their replacement

| # | Step on 12-15 | Replacement | Can it be scripted? |
|---|---|---|---|
| 1 | Asking the other laptop for a gate, nudging, relaying shas (7713330135, 7714250815, 7721296592, 7721689656) | manifests on `release-state/<tag>` + the combine's stop line (§7) | yes |
| 2 | Building or choosing the Steam package and comparing its hash with the row (7714371748, 7719884939) | `release-edition.ts` steps `build` and `upload`; the start test pins the file by sha256 | yes |
| 3 | Making or copying mutation records (7714955015, 7719483042) | notes-based records made once on CI (§5.4) | yes |
| 4 | Choosing the gate base and the gate branch name, adding alias rows (7714955015, 7721689656) | explicit base sha + identity rows (§5) | yes |
| 5 | Running the dry run and reading its failure (Appendix A, 06:30 PHT) | `pre-gate.ts` at S1 | yes |
| 6 | Deciding whether a new sha needs two full gates (7721296592: "tools only ... Steam gate only") | `classify` + carry-over in the combine | yes |
| 7 | Running the start test and reading its verdict | `release-edition.ts` step `start-test` with `verdict.ts` | yes |
| 8 | Relaying Rodney's OK and checking its sha (7717855872, 7717857924) | the OK names the sha + text digest that S9 prints; Rodney gives it directly (§2.3) | partly: the OK stays Rodney's |
| 9 | Finishing the publish by hand after step 25 | resumable publish (§8) | yes |
| 10 | Recording the published asi in builds.json (chore/v035-published-1215) | last step of S9: `builds.ts add` of the downloaded asset on a chore branch | yes |
| 11 | The tag move and the gate waiver (Appendix A, 04:20Z and 06:00Z) | made unneeded by P7 and §5. When one is still needed it stays Rodney's decision (public action, waiver) | no, by design |
| 12 | Writing a fix commit after a stop | stays an agent or a human | no: fixing is the one place an agent helps |

## 10. Cross-machine request (when one is still needed)

The combine's stop line is the request: it names the laptop, the sha and the one command. Post it in PR #3 only when a laptop is not watching `release-state/<tag>`, and then in this form:

```text
Release <tag>: <EA|Steam> laptop, please run
  node tools/release/release-edition.ts <tag> --sha <40-hex sha> [--from <step>]
Why: <combine stop line, verbatim>
Diff class vs your last manifest (<short sha>): <product|texts|tools>
Expected package identity: tuningDigest <12 hex>, srcDigest <12 hex>
Answer: nothing needed; the manifest on release-state/<tag> is the answer. Post one line only if a step stops: its reason line.
```

## 11. Faults 1-5 and the step that catches them

| Fault | Caught by | Before the first gate? | Evidence |
|---|---|---|---|
| 1 `kCloudedSaveComplete` pinned True | S1 pre-gate P3 on the tuning template; S3 on the built package | yes | P3 FAIL on 429e60cb16 [verified, §3.3] |
| 2 public CI `node` job differs from the dry run | S1 pre-gate P6 (the node job of `<ref>`'s build.yml on the stripped tree, on ubuntu) | yes | P6 FAIL on 6bed6128d [verified]. The alias-row gate failure is removed by §5.3 |
| 3 tag-only `release` job (PLAYERS.md) | S1 pre-gate P7 | yes | P7 FAIL on 4fae22316 [verified] |
| 4 gate flips by clock and local base | Not a check; removed by design: the explicit base sha (§5.1) and the pinned audit clock (§5.2). Final-6 was also a `texts` diff from a gated sha, so with carry-over it needed no gate at all (§4) | n/a: the gate verdict can no longer change after it was taken | `gate-check.ts:546`, `env.ts:34`, `env.ts:62` [verified] |
| 5 `rcBase` keeps `-v035rc1` | S1 pre-gate P2 | yes | P2 FAIL on 429e60cb16 and de041d1da, PASS on a6bf72e60 (R4) [verified] |

## 12. Migration

| # | Step | Needs | Closes (Appendix A "Still open") |
|---|---|---|---|
| M1 | Merge R4 (a6bf72e60) and this branch's `pre-gate.ts`. RELEASE.md and the `ts3-release-wrapup` skill: the dry run moves from step 3 to before the first gate ("pre-gate on the RC sha"), and stays as a cheap pre-publish step | the merger | 1; faults 1, 2, 3, 5 are caught early from v0.3.6 on |
| M2 | gate-check: release gates refuse a missing `--base`; `release-edition`/hand runs set `TS3_AUDIT_NOW_MS` to the RC commit time | ~20 lines + self-check | 3, 4 |
| M3 | Mutation records as git notes (`refs/notes/mutation`), read by gate-check | ~40 lines | the 84-min Steam gate |
| M4 | Release-mode builds rows by identity (`tuningDigest`/asi sha256) | ~20 lines | alias-row commits |
| M5 | `release-edition.ts` on both laptops; the `release-state/<tag>` branch; the draft release on dev | ~300 lines; one dry release on a test tag on dev | cross-machine relays |
| M6 | `release-dev.yml` on dev Actions: S1 and S7 (`release-combine.ts`, coded here) | Rodney's OK on Actions minutes and on the light path | 5 (light path, after OK), 2 (final-7 gets its dry run on CI) |
| M7 | Resumable publish: per-step state probes + journal + `--resume` | ~120 lines in `publish-public.ts`, self-check against a local bare repo | 7 |
| M8 | Native jobs: stay in the PR checks before the merge (they run on Windows runners). Mirror `shell: bash` pipefail in `releaseJobDry` when the release job gets such a step (the shortcut comment at `publish-public.ts:259`) | none now | 6 (accepted as is) |

Open item 8 (public PR #1129 and branch release/v0.3.5) is Rodney's decision and is outside this design.

## 13. Questions for Rodney

1. **Light path.** Do you accept that a `tools`/`texts` diff from a gated sha carries both edition gates over, with only the CI pre-gate on the new sha, plus one laptop when a LOCAL_ONLY check is reached? Today a release gate needs a fresh full stamp per laptop.
2. **Where the OK is typed:** on the laptop that publishes (Option A, the token stays there), or as a required review on a dev Actions publish job (Option B, the public token becomes a dev secret)?
3. **Dev Actions minutes** for S1 and S7, about 15-20 min per release [inferred], on the private repo's included minutes: OK?
4. **Text digest.** Should the OK name the text digest, so that a text-only change needs a new word but no new gate?
5. **Fix policy.** After the RC cut, only tools/texts fix commits; product changes go to the next candidate unless they fix a blocker. OK?

## Pre-mortem

- **The pre-gate and the publish drift apart.** Mitigation: the pre-gate imports `<ref>`'s own check functions, and P6/P7 run `<ref>`'s `build.yml` jobs. The only own logic is the order and the stand-in zip and asi (P2). If `publishPublic` gains a check that is not exported, the pre-gate misses it. Countermeasure: P8 (the full dry run) as a weekly CI run.
- **A light-path diff that does reach players.** For example, a tool that writes the ini at build time and lives outside the product paths. Mitigation: the product path list includes the generators known today (`ea-ini.ts`, `ini-sections.json`, `build-fixes.ts`, `fixes.json`). The combine compares asset hashes, and the built files are not rebuilt for a carried manifest. A new generator must be added to `PRODUCT` in the same commit (review item).
- **P6 on the wrong runner.** It shows a false FAIL (seen here with `reap-watchers.ts`) or a false PASS. Mitigation: P6 is authoritative only on a GitHub ubuntu runner, like public CI.
- **The audit clock pinned to the commit time** lets a queue that violates a newly promoted rule pass a release gate. That is intended: the rule applies from the next RC on. It is not a waiver.
- **A manifest names a file that was rebuilt later.** The combine compares sha256 with the uploaded asset, and the start test pins the file by sha256.
- **One package for both editions.** If the EA laptop's package ever has to differ (an edition-only tuning), check 6 of the combine stops. That needs a new design decision, not a waiver.

## Static review

- `pre-gate.ts`, 257 lines: 11 mutants, all killed by its self-check. `release-combine.ts`, 159 lines: 10 mutants, all killed. Together about 415 lines, tests included, under the ~600 limit. The mutants were run with a scratch runner here, not `gate-check --run-mutants`, which would write records into the shared checkout. Both are listed in `tools/selftest-pure.txt` (pre-gate SLOW: it imports `publish-public.ts`, whose waits use the clock; combine PURE).
- Reviewed against §3-§7: the pre-gate's verdict reads no clock and no local branch. `--from` keeps P5, because P6 and P7 read the stripped tree. A thrown check is a FAIL with its reason, never a crash. P8 never passes `--yes` (a mutant that adds it is killed).
- Not reviewed against the game: nothing here builds the mod or runs the game.

---

## Appendix A: v0.3.5 release RCA (adapted from the R1 appendix, 12-15; times converted to UTC)

The release took from about 22:30Z (12-14) to 06:14Z (12-15).

**Evidence tags:**
- **[R: ...]**: read. It cites a dev PR #3 comment id, a commit sha, file:line on `release/v035-final-7` (de041d1da), or a public GitHub API record.
- **[R: note]**: read in the orchestrator's own session note of 12-15. That note is AI-written, and some of its time labels run ahead of the real clock, so a public record wins wherever the two differ.
- **[I]**: inferred, not checked against a primary record.

### A.1 Summary

- **The product was ready at 21:54Z.** Final-3 (429e60cb16) had a green EA gate, an EA smoke test, a green Steam gate and a Steam start test [R: 7715151300].
- **The OK and the release.** Rodney's OK to publish arrived at 23:48Z [R: 7717855872]. v0.3.5 went public at 06:14Z on 12-15 [R: public release publishedAt 06:14:13Z].
- **What was lost.** About 6.5 h passed after the OK, and no product bug caused any of it. Four checks in the release tool chain and one time switch in the gate fired only after the gates had passed, one at a time. Each fix made a new sha, and every new sha had to pass the gates again on both laptops.

### A.2 Timeline (UTC; 12-14 until 23:59Z, then 12-15)

| UTC | Event | sha | Lost (min) | Evidence |
|---|---|---|---|---|
| 16:52 | EA gate PASS on final-3 | 429e60cb16 | | [R: note] |
| 21:24-21:54 | Steam gate GREEN and Steam start test PASS on final-3. The Steam laptop was asked twice before it started (20:45, 21:19) | 429e60cb16 | | [R: 7713330135, 7714250815, 7715151300] |
| 22:30 | Release dry run of final-3 starts. This is the first time `tools/publish-public.ts` runs on the release candidate | 429e60cb16 | | [R: note] |
| 22:35-22:45 | Side question: W86TimerHook was removed without a retirement entry. Verdict: no change needed | | 0 (in parallel) | [R: note] |
| ~22:41 | **Fault 1.** The dry run stops at a pinned default: `release-defaults-check.ts` demands `kCloudedSaveComplete=True`, and every package ships False | 429e60cb16 | | [R: 7716332472] |
| 22:45-23:15 | Final-4 is built. It holds the check fix (a0fe7aac4) **and** a product change, the kept v0.3.4 hook bodies (715d3d9a3). The product change means full gates and start tests on both laptops | 6bed6128d | | [R: git log release/v035-final-4] |
| 23:32 / 23:42 | EA gate PASS / EA smoke PASS on final-4 | 6bed6128d | | [R: note] |
| 23:48 | Rodney's OK, relayed by the Steam laptop. The first relay named the wrong sha and was corrected a minute later | | | [R: 7717855872, 7717857924] |
| 23:57-01:40 | Steam gate: started 23:57, GREEN 01:21. The start test waited behind a clouding job, then PASS at 01:40 | 6bed6128d | **~110** (23:50 to 01:40) | [R: 7718055489, 7719531317, 7719818604, 7720197990] |
| 02:01 | **Fault 2.** Publish 1 opens public PR #1129. The public CI `node` job fails, because `selftest-all --self-check` names `.claude/hooks/night-ask-guard.ts`, a file the public strip removes | public 7b7539491 | ~20 (01:40 to 02:01: publish start) | [R: public PR #1129 createdAt, CI run failure; 7721296592] |
| 02:09-02:17 | Fix: the strip drops the hook from `selftest-pure.txt`, and the dry run now runs the public CI node job | 2cff883ae, 062ecf452 | | [R: git log final-5] |
| ~02:35-02:43 | EA gate on 062ecf452 FAILS: no builds.json row names the new branch. Alias rows are added | 4fae22316 | | [R: 7721465893, 7721689656] |
| 03:28-03:40 | Steam gate GREEN on final-5 (12 min, no start test) | 4fae22316 | **~100** (02:01 to 03:40) | [R: 7722322587, 7722549903] |
| 03:56-03:59 | Publish 2: public PR #1130 is merged and tag v0.3.5 is created. **Fault 3:** the tag build fails with `docs/PLAYERS.md does not list: kPlantAlarmRepair`. Nothing is released | public 033ad0c02 | | [R: public PR #1130, CI run on v0.3.5 failure; note] |
| 04:00 | **Fault 4 is armed.** Audit rules are promoted from proposal to violation at a fixed wall-clock time | | | [R: tools/harness/audit/env.ts:34 `PROMOTE_AT = 2026-12-15T12:00:00+08:00`] |
| 04:20 | Rodney chooses to move the tag (delete and recreate it) | | ~20 waiting for a decision | [R: note] |
| 04:28-05:02 | Fix: the dry run also runs the public CI `release` job, and PLAYERS.md gains the line Rodney approved at 05:00. Result: final-6 | 89eca041a (fix branch), 5ea4a4da9 + 15aa84154, 06fe70f0b | ~60 (03:59 to 05:02) | [R: git log final-6, fix/release-tag-checks-1215] |
| ~05:20 | **Fault 4.** Final-6 passes selftest and the dry run (rc=0), but its gate FAILS: 6 queue dry runs report "m1203n registered on this branch only … no gateBranch". Final-5 also fails after 04:00 | 06fe70f0b | | [R: note; rule text tools/harness/audit/pins.ts:43] |
| 05:45-06:00 | Rodney is asked whether to wait for final-7 (~09:30-10:00) or to waive the gate. At 06:00: "Waive it. Release now." | | ~40 (05:20 to 06:00) | [R: note; 7725616015] |
| 06:04-06:08 | Publish 3: public PR #1133 is merged, the tag build is GREEN and a draft release exists | public 3840738f7 | | [R: public PR #1133, CI run v0.3.5 success, release createdAt 06:08Z] |
| 06:08-06:14 | **Fault 5.** The tool stops at step 25, because `rcBase` does not strip `-v035rc1` from the asi version. The agent finishes by hand: uploads the assets and publishes as Latest | | ~6 | [R: tools/publish-public.ts:312; note] |
| 06:14 | v0.3.5 is Latest. It was announced on PR #3 at 06:15 | | | [R: publishedAt; 7725616015] |

From Rodney's OK to published took about 385 min. Without the faults, the dry run plus the publish would have taken about 25 min [I: from publish 3, which took 10 min end to end].

The session note puts publishing at "~06:45Z". The public API says 06:14Z, and this RCA uses 06:14Z.

### A.3 Faults and 5-whys

#### Fault 1: a pinned default made for clouding, inside a release without clouding (about 110 min)

1. Why did the final-3 dry run stop? `pinnedTuningOff` demands `kCloudedSaveComplete=True`, and the packages ship False [R: 7716332472; publish-public.ts:512].
2. Why does the check demand True? It was written in the clouding lane as a save safety, with no condition on clouding being on [R: b671cf4b5 "WIP save guard", 12-12; 7718072535].
3. Why was it on the release branch? It came along as a dependency when the publish guard d73357f89 was cherry-picked onto release/v035 (7aae603f9, 12-13 11:51Z). The commit message says "only that hunk taken" [R: 7aae603f9]. No one checked it against a release that ships with clouding off [I].
4. Why was it not caught on 12-13? The check runs against the real package only inside `publish-public.ts` (line 512), and its self-check uses fixtures. Neither the gate nor the selftest runs it against the built package [R: publish-public.ts:40,512; only caller per git grep].
5. Why only at 22:30Z on release day? The flow runs the dry run after the last green test: the skill says "DRY RUN" in step 3, with "ETA ~20 min after the last green test" [R: .claude/skills/ts3-release-wrapup/SKILL.md; docs/RELEASE.md].

**Root cause.** Release-only package checks run last, after the costly gates. The release branch also takes tool code from feature lanes without a release-scope review.

**Fixed** by a0fe7aac4 (True is demanded only when clouding is on). Making final-4 a combined fix and product change forced full gates and start tests on both laptops, so the check fix alone was not the whole cost [R: git log].

#### Fault 2: the public CI node job differs from what the dry run ran (about 100 min)

1. Why did public PR #1129 fail CI? `selftest-all --self-check` names a private hook file that the strip removes [R: 7721296592].
2. Why was it out of sync? On 12-14 the night hook was made private-only (c4315e4b9), but `selftest-pure.txt` still listed it [R: c4315e4b9; 2cff883ae].
3. Why did the dry run not see it? The dry run did not run the public CI jobs on the stripped tree [R: 2cff883ae "release dry run runs the public CI node job"].
4. Why did a 2-line tools fix cost about 100 min? Every new sha needs a full EA gate and a full Steam gate. The gate also wants a builds.json row named after the branch, so the first EA gate on 062ecf452 failed and needed alias rows (4fae22316) [R: 7721465893, 7721689656].
5. Why both gates for a tools-only change? There is no light gate path for diffs that change no package, native code or text [R: note "light check for docs-only diffs (needs OK)"].

**Root cause.** The dry run was not a copy of public CI, and the gate cost does not scale with the size of the diff.

**Fixed** by 2cff883ae and 062ecf452.

#### Fault 3: the public CI release job runs only on the tag (about 60 min, plus 20 min for the tag decision)

1. Why did the tag build fail? kPlantAlarmRepair ships on, but it is not in docs/PLAYERS.md [R: .github/workflows/build.yml:142-143; note].
2. Why was it missed? The `release` job runs only on `refs/tags/v*` [R: build.yml:110]. The dry run ran only the node job.
3. Why was a tag already public? The flow creates the tag before the tag build has checked it, so a failure forces a tag move, and Rodney has to decide that [R: note 04:20Z].
4. Why is PLAYERS.md not generated or checked earlier? `release-features.ts` knows the rule (line 234), but nothing runs it before the tag [I].
5. Same root as faults 1 and 2.

**Root cause.** The CI checks that run only on the tag had no local copy.

**Fixed** by 5ea4a4da9 on final-6, and also 89eca041a on fix/release-tag-checks-1215: the dry run runs the release job scripts, with gh, zip and sha256sum stubbed (publish-public.ts:256-262).

#### Fault 4: the gate verdict depends on the clock and on the local master (about 40 min, then a waiver)

1. Why did final-6 fail its gate when final-5 had passed? The audit rules were promoted at 04:00Z that day, so lane-gate and wait-progress findings became violations [R: env.ts:34; note 05:45Z].
2. Why did old queues violate them? lane-gate compares each queue's pins with the base ref, and the default base is the local `master` [R: gate-check.ts:546 `const base = v.base ?? 'master'`; pins.ts:43].
3. Why did the base not hold m1203n? The local `master` on the EA laptop was from 2026-12-03 (b00e49a2d), while dev/master already had m1203n [R: local master commit date; note 06:30Z; f7 handoff]. [I: that the EA gate run of final-6 used the default base. The Steam laptop was told to pass `--base 427ceb565` (7714955015).]
4. Why did a promotion date land on release day? PROMOTE_AT was set as a fixed date, without regard to the release calendar [I].
5. Why a manual waiver? There was no rule for "same packages as a gated sha, diff = docs and tools". Only Rodney can waive [R: 7725616015].

**Root cause.** Gate results are not a function of the sha alone. They depend on the wall clock and on the local ref state.

**Partly fixed:** final-7 639657997 and de041d1da make the queues meet the promoted rules. They are not dry-run or gated yet [R: f7 handoff].

#### Fault 5: rcBase regex (about 6 min, manual finish)

`rcBase` strips only `-(rc|m)<digit>…`, so `0.36.350-v035rc1` is kept, and the zip check fails after the tag and the draft exist [R: publish-public.ts:310-312].

**Root cause.** The version naming changed (`-v035rc1`) without a matching test case in the publish tool. The tool's late steps (after the tag) are never exercised by the dry run [I].

**Open on de041d1da.** Fixed on `redemptor/rcbase-regex-final7-1215` (a6bf72e60, task R4), not merged yet.

### A.4 Contributing factors

- **Two machines, one channel.** The Steam gate runs on the Steam laptop and is requested through PR #3 comments. That cost two nudges before the first start, one relay with a wrong sha, and waiting behind clouding jobs [R: 7713330135, 7714250815, 7717857924, 7719531317].
- **Gate rerun cost.** An EA gate is about 25-45 min (full `--timing` selftest plus gate-check). A Steam gate is 12-85 min, plus a start test when packages change. There were 4 candidate shas after final-3 (final-4, 062ecf452, 4fae22316, final-6) [R: comments above; I: durations rounded].
- **Branch-named rows.** The gate wants a builds.json row naming the branch, so a new branch name means a new commit and a new sha [R: 7721689656; 7714955015 point 3].
- **Stale local master** on the EA laptop is the gate's default base [R: gate-check.ts:546; local master 12-03].
- **Late dry run.** It ran after all tests, by design of the skill [R: SKILL.md].
- **Fix shas that also carry product changes.** Final-4 added kept hook bodies, which need start tests again [R: 715d3d9a3].
- **Manual waiver and the tag decision** needed Rodney: about 20 + 40 min of waiting [R: note].
- **Publish is not resumable.** It stops after side effects (the tag, the draft), so the rest is finished by hand [R: note 06:35Z].

### A.5 Already fixed

| Fault | Fix | Where |
|---|---|---|
| 1 | a0fe7aac4 pin conditional on clouding | final-4 onward |
| 2 | 2cff883ae, 062ecf452 strip plus node job in the dry run | final-5 onward |
| 2 (side) | 4fae22316 alias rows (workaround, not a fix) | final-5 |
| 3 | 15aa84154 PLAYERS line; 5ea4a4da9 / 89eca041a release job in the dry run | final-6, fix/release-tag-checks-1215 |
| 4 | 639657997, de041d1da queues meet the promoted rules | final-7 (not dry-run or gated) |
| 5 | a6bf72e60 rcBase strips `-vNNNrcN` | `redemptor/rcbase-regex-final7-1215` (task R4, not merged) |

### A.6 Still open (as of de041d1da; §12 maps each to a migration step)

1. rcBase does not strip `-v035rc1` (publish-public.ts:312). R4 fixes it on its branch.
2. Final-7 has had no dry run and no gate. None of the release branches are merged into dev/master: dev/master is 1e9de05e0, from 12-14 02:38Z [R: API].
3. The gate's default base is the local `master` (gate-check.ts:546), and the EA laptop's local master is from 12-03.
4. Promotion by a fixed wall-clock date (env.ts:34): any future promotion can flip a gate mid-release.
5. There is no light gate for diffs that change no package, native code or text. The proposal waits for Rodney's OK.
6. The dry run still skips the native CI jobs (publish-public.ts:258, by design), and `shell: bash` pipefail is not mirrored (the publish-public.ts:259 shortcut).
7. Publish is not resumable after the tag or draft step.
8. Public PR #1129 and branch release/v0.3.5 are still open: Rodney decides.

### A.7 Lessons

- Run every check that can fail at publish time **before the first gate**, on the RC sha, and again as a cheap pre-publish step. That covers the dry run, the public CI node and release jobs, the package pins, PLAYERS.md and the version regexes.
- A gate verdict must be reproducible from the sha: an explicit base sha (never a local branch name), and no wall-clock rule flips inside a release window.
- Classify the diff between a gated sha and a new one. If the packages, native code and texts are byte-identical, run a light check, not both full gates. If the packages changed, run the full gates.
- Keep fix shas tools-only. Product changes go to the next candidate.
- Publish must be resumable, and it must stop before any public side effect when a later local check would fail.

## v0.3.6 PLAYERS.md fix (92dcc0146e)
- Pre-mortem: the change is one docs line. The only way it fails is a wrong player-facing description of a tunable, or the public sync check (step 15) still missing a name.
- Static review: the five PLAYERS.md entries (`kNoTraitTips`, `kMarryMoveFunds`, `kMarryMoveFundsHh`, `kMoveShareGiver`, `kMoveShareGiverHh`) were checked against their `Instantiator.cs` comments and against `tools/setup/build-fixes.ts`, which sets all five to True in the release package.

## Release queues 2026-12-30 (NOT RUN)

Branch `feature/release-queues-1230`: seven `tools/harness/queues/release-*-ea.json` queues for the clouding release, on the shipped EA rc ini with harness keys only. Details, pins and open items: `docs/handoff/release-queues-1230.md`.

Ini rule (2026-12-30): preflight and `--dry-run` refuse a `release-*` queue whose job ini (`iniBase` or repo ini, plus overrides) differs from the ini players get (`ea-ini.ts` rc build for EA, the repo ini for Steam) in a key that the queue's `iniDiffOk` does not list with a reason (`queue.ts` `releaseIniDiffs`). Older `release-*` queues have no list, so they need one before a rerun. The final `iniBase` must be rebuilt from the final ini.

### Static review

- Diff against `merge/clouding-final-1229` @ 9d798dd773: queues, harness (`save-matrix.ts`, `page-files.ts`, `repros.json`), `builds.json` ini row, docs. No product code.
- Each job needs its scenario: `logRequire` lines or repro steps with `mustMatch`, `value_check` or `hh_check`. `save-own-b` and `save-own-c` have no `logRequire`; their repro requires the Sim away from home with Work queued.
- Switches the repros name (`saveown`, `hhcleanupdup`, `cloudedresortstaff`) ship ON. No personal paths; save names are harness test names.

### Pre-mortem

- A queue passes on old builds: pins are placeholders, so repin every job (asi, fixes, agent, `iniBase`) and read the dry run before the final run.
- `save-own-b` and `save-own-c` load `SvOwnQ-1230`: a copy left by an earlier run would hide a failed `save-own-a`. Check that no such save exists before the run.
- The matrix proves the page-in path only: with shipped `CarrySaveArmed=0` no lot is carried through a save.
- `trip` matrix job asks for one save page-in line: the travel leg itself is judged by the `save-matrix.ts` case verdict.
- The missing-grave path has no job.

## Trip smoke 2026-12-30 (NOT RUN)

`release-0-trip-smoke-ea.json` runs the travel case alone before release queue 1, with `save-matrix.ts` re-clouding a lot before every trip save.

### Pre-mortem

- The away world refuses the re-cloud: the job FAILs and names each refusal.
- The interim packages differ from the final build: a PASS proves the harness path only, not the release set.

### Static review

- Harness, queue and docs only. Each required log string is present in the source of both pinned package commits.

## Trip smoke chain187 and the re-cloud rounds (2026-12-30, `1a34ec5852`, `8ccff38413`, NOT RUN in game)

chain187 (14:34 PHT) was HOLLOW back in the home world: 32-78 s after arrival the first ask and 4 more of 82 lots were refused, and the case ended. France worked (1 lot out and loaded back). 2 of 5 matrix saves are proven (travel-start, travel-away).

Change: `recloud-first` asks lots that went out earlier first, then all others (community lots, accepted homes), in new rounds every 30 s until 360 s. HOLLOW lists one reason per lot. `release-1-matrix-ea.json` uses the same `save-matrix.ts` code. Rerun: `release-0-trip-smoke-rerun1-1230-ea.json`.

### Pre-mortem

- One ask can hold up to 600 s (`maxS: 600`). The 360 s budget is checked between asks only, so one re-cloud can take about 960 s.
- No lot is free within 360 s: the job FAILs as hollow with one reason per lot.
- The lot that is out is not the one its save loads back: the save must log `recloud save page-in` for that lot, so the job FAILs.
- Queue time limit: several slow re-clouds in one job can pass `timeoutMin`. The job then fails on time, it does not pass.

### Static review

- One re-cloud, 360 + 600 = 960 s: covered. Smoke job `timeoutMin` is 90 (`release-0-trip-smoke-rerun1-1230-ea.json`, 5400 s), trip case budget `timeoutS` is 3600 (`tools/harness/save-matrix.ts:1233`).
- Every re-cloud at the 960 s worst: the smoke job has 4 (`save-matrix.ts:1427`, `:1239`, `:1282`, `:1289`), 3840 s plus est 14 min = 4680 s of 5400 s, covered. `release-matrix-bp-trip-ea` has 5 (also `:1111`), 4800 s plus est 25 min = 6300 s, NOT covered by its `timeoutMin` 90 (`release-1-matrix-ea.json`). It needs all five to use the full 960 s and still pass.
- The case deadline (`save-matrix.ts:1441`) is checked in `until` waits (`:601`), not inside `recloudFirst`.
- A job still running after 600 s ends the rounds with FAIL (`save-matrix.ts:110`). The clock checks are `:114` and `:122`. The reason map keeps one entry per lot (`:111`).
- `save-matrix.ts:87` takes the pick from the newest `recloud pick` log line. If the first ask is refused without a new pick line, the reason can carry an older lot id (label only, the verdict does not change) [inferred].

## Trip smoke: rc-fail judge, reload verdict and travel reload (2026-12-30, `c8f1cc4b6b` and later, NOT RUN in game)

- `c8f1cc4b6b`: the chain190 FAIL was a harness fault. A travel home logged `rc-fail` page-ins and a later `born pagein-native rc=0` with `census=equal`. `save-matrix.ts` now asks for that success before the save that follows, and the queues forbid only `threw`.
- A failed check on a pending reload case (the first run, or the first load) now prints `FAIL:` lines and counts as failed. Before, the later load's PASS hid it. A failed first load still gets the second load. A missing second load stays FAIL.
- The OFF load is judged against the world at the OFF save (`3d5024aac0`, cherry-picked).
- `--trip-reload`: after the trip the queue loads travel-home, then travel-away, each against the snapshot taken at its own save. travel-home also compares every stable object of the re-clouded lot, Rocks included.
- Rerun2 (chain195) false alarm: a page-in with rc=-21 (in; a native-only effect is remade by its owner) now passes with `census=equal objects=N/N`. Open: travel-home put no lot out in the 360 s budget; 8 of the refusals were `household`, mixed with jobs that got further, so a household not yet active is not the cause.
- Rerun: `release-0-trip-smoke-rerun3-1230-ea.json` (130 min). The `release-1-matrix-ea.json` trip job has the same case (160 min).
- Not covered: a save less than 1 s after `recloud: sliced`. The re-cloud job is polled, so the harness cannot force that timing in a small step.

### Pre-mortem

- The vacation save does not load, or the agent does not answer in the vacation world: the job FAILs. Loading a vacation save is untested.
- An error that only the home load has (not the vacation load) FAILs "new errors with fixes on", although the fix is on in both loads.
- Lot objects change while the re-cloud waits for a free lot: the object compare FAILs although nothing was lost.
- The re-clouded lot is not in `list_lots`: the compare has 0 objects and FAILs.

### Static review

- `tools/harness/save-matrix.ts:1393`: the ScriptError compare of the two loads spans two worlds (marked `shortcut:`).
- `save-matrix.ts:1375`: lot objects are read before the re-cloud, which can run the game for up to 960 s before the save.
- `save-matrix.ts:1380`: without `--recloud-first` there is no lot, and the object compare is a `skip`, not a FAIL. Both trip queues pass the flag.
- `save-matrix.ts:1365`: `--stay` returns before the snapshots, so `--trip-reload` then does nothing and says nothing.
- `save-matrix.ts:1369` and `:1379`: with `--trips` above 1 only the last trip's saves are reloaded.
- `tools/harness/queue.ts:5278`: the reload loads run unpinned. No timing is measured there.
- The 130 and 160 min limits use an estimated 5 min per restart. A slower run fails on time, it does not pass.

## travel-home re-cloud (2026-12-30)

- `save-matrix.ts --recloud-first` orders the lots by `lot_objects`, the camera and the household Sims; the household's home lot is not asked.
- A role refusal drops the lot. A household refusal holds it until the list runs out, then 60 s without agent calls and those lots again. Any other refusal asks the same lot again after 10 s without agent calls, 5 tries.
- Before travel-home the limit is 900 s; no lot out is HOLLOW with a count per refusal reason. Page-in proof unchanged.
- The trip smoke job limit is 140 min. Not game-tested. Role Sims are read only as Sims on the lot; owned lots other than the home lot are left to the product.

## Trip smoke rerun3: a lot with nothing to compare (2026-12-30, harness only, NOT RUN in game)

- Rerun3 (chain205) FAIL "0 objects before, 0 after": no object loss. Lot `0xF5900033F11ED760` had 1 object, a `Wildflower` (stored in `reload-pending.json`); `MOVING_OBJECT` excludes it, so both counts were 0. The page-ins logged `objects=1/1`.
- Before travel-home and reload-on, `recloudFirst` now passes over a lot with no comparable object in the census taken before the re-cloud. No such lot left is HOLLOW. `lotObjectCheck` is unchanged: 0 comparable objects is still a FAIL.
- Rerun: `release-0-trip-smoke-rerun4-1230-ea.json`.

### Pre-mortem

- Every other lot is refused at the first pick (for example a household near): the save is HOLLOW at once, without the later rounds that wait for Sims to move.
- The only stable object leaves the lot while the re-cloud waits: the compare FAILs, as before.

### Static review

- `save-matrix.ts` `recloudFirst`: with `compare` given the product's own pick is never used, since it cannot be held to the filter.
- The travel-away lot is not compared by id (that load is the OFF side), so it is not filtered.

## Trip smoke rerun4: rounds for a compared save, travel-away by id (2026-12-30, harness only, NOT RUN in game)

Replaces the first pre-mortem point and the travel-away point of the section above.

- With the lot compare on, a first pick with every candidate refused now waits and asks again in rounds until the step's time limit. Only object-less lots and role refusals are dropped for good.
- Of lots that are equally free, one with more than one comparable object is asked first.
- The travel-away lot is census-read before the re-cloud and compared by id on the `--off` load.
- The reload check writes a `lots by id` info line: saves with a lot out, and loads compared by id with their result. travel-start has a lot out and is never reloaded.

### Pre-mortem

- No lot with an object is let out within the limit: the step is HOLLOW with each lot's last reason.
- The away world has only object-less lots: travel-away is HOLLOW, where it passed before without a compare.

### Static review

- `save-matrix.ts` `recloudFirst`: first pick and later picks share `nextRound`; it ends when nothing but dropped lots was refused, or at the limit.

## Smoke queues after the release ini rule (2026-12-31)

Gate slot trip250 refused `release-0-trip-smoke-ea.json` and rerun1 to rerun3: their ini came from the older `v037rc3-1226` pins, not the shipped ini. `release-0-trip-smoke-ea.json` now has the same content as rerun6. Rerun1 to rerun3 ran, their results are in `docs/data/results`, and they are removed; the sections above name them as history.
