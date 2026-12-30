# 1008: Clouded lot query exports for Apex Radiance lot streaming

Status: built 2026-12-12 (branch `feature/clouded-query-export-1212`, ts3native 0.36.338-cq1212), tests paused: queue `clouded-query-ls-1212` written and on hold.
Follows docs/1007 §3. Apex side: PR loinyx/Sims3-ApexRadiance#215 (`features/lot_clouded_skip.{h,cpp}`, branch `feat/lot-streaming-skip-clouded`).

## 1. What it does

Apex's Extended lot detail (distance up to 300) can give a clouded lot (born-paged or re-clouded, page-in pending) Detailed View before our
page-in: the impostor goes and an empty lot shows. Apex now asks us per lot and keeps the impostor. Three C exports of `ts3native.asi`
(`native/ts3native/clouded-lotquery.inl`, included by clouded.cpp, Steam 1.67 branch; the EA 1.69 branch exports stubs returning -1):

| Export | Answer |
|---|---|
| `ts3native_lot_query_version()` | 1 |
| `ts3native_lot_clouded(unsigned __int64 lotId)` | 1 clouded, 0 not, -1 unknown (clouding off, no snapshot, id 0, publish kept racing) |
| `ts3native_lot_pagein_request(unsigned __int64 lotId)` | 1 queued, 2 already queued, 0 not clouded, -1 off or unknown, -2 queue full |

- Query: a seqlock snapshot of the clouded set's ids, published by `ClLqPub` on the sim thread at every set change (thunk add, `ClDoneImpl`,
  recloud page row, manifest read, quit). Readers on any thread retry up to 8 times, then answer -1. No lock, no allocation, no managed code.
- Request: `[Clouded] PageInRequests` (ts3native.ini, **default 0**, needs `Born=1`). Queues the id lock-free (16 slots); ts3fixes drains it in the
  once-a-second `CbScan` (`CloudedNative.TakeRequest` icall, `CloudedBorn.CbDrainRequests`) and treats a requested lot as camera-near, so the
  normal `CloudedCore.Decide` gates and the normal page-in run. A request only ever adds a page-in.
- Read-back: `OK   clouded: lot query exports version 1 PageInRequests=<0|1>`.
- Apex gate: it installs its layer only when the exports exist and `ts3native_lot_query_version() >= 1`; an old ts3native leaves Apex unchanged.

## 2. Household and scope

The query is an honest read of the clouded set: it never refuses, delays or clouds anything. A household lot is paged in by `Decide` anyway; a request
cannot cloud or skip a lot. Apex-side skip applies only to a lot that is not yet detailed and is reported clouded; a lot already detailed keeps the
game's answer. Unknown (-1) means "do not skip". No Sim behaviour changes, so no exemption site is added (no Sim is touched).

## 3. Build set

`ts3native.asi.clouded-query-1212`, `ts3native.ini.clouded-query-1212`, `ts3fixes.package.clouded-query-1212` (35 `kClouded*` on, `--tag clouded-query-1212`),
registered in `docs/data/builds.json`. Contains the ring-from-live-LOD change of docs/1007.

## 4. Queue (on hold) and prerequisite

`tools/harness/queues/clouded-query-ls-1212.json`, backlog script `probe-out/queue/backlog/43-clouded-query.sh.hold`. Correctness only, Bin state apex,
repro `lotstream-pan` on Baseline-BP, Apex `LotDetailRange` 300 + `LotVisibilityOverride` on in every arm. Smoke (3 min), arm alone
(`PageInRequests=0`: skip only), arm with (`PageInRequests=1`: skipped lots inside the detail distance request a page-in). Reads: export line with the
arm's value, `[LotCloudedSkip] On`, ring `lod=300 ring=456`, `scriptErrorsMax 0`, no fault / roundtrip diff.

**Prerequisite: an Apex build that contains the layer (PR #215) as Apex latest.** Without it `[LotCloudedSkip] On` never appears and the jobs FAIL.
The queue sets the new harness key `preflightExternal` (tools/harness/preflight.ts, queue.ts) for the Apex-written lines: preflight reports WARN
"not checkable" instead of FAIL (self-check covers it). The Apex PR is untested: no MSBuild locally, no game run.

## Static review

- Diff vs this doc: three exports, version 1, seqlock publish at every writer of `g_clSet`, request default off, EA 1.69 stubs return -1, request queue
  full returns -2 and drops (counter), `PageInRequests` read once at load.
- Dead reads: `ClIcTakeRequest` returns 0 when clouding or `PageInRequests` is off, so the managed drain is inert by default.
- Household / selected-Sim / unknown scope: see section 2; nothing is cut, skipped or throttled on our side.

## Pre-mortem

- Apex calls from a non-sim thread while a publish runs: retries then -1 = no skip (vanilla); [inferred] the metric runs on the sim thread, the seqlock does not depend on it (docs/51 §841).
- Set larger than `CL_MAX`: snapshot clipped to `CL_MAX` ids; a lot past it reads 0 = Apex details it as before.
- Request flood: 16 slots, duplicates answer 2, overflow -2; the drain takes the ids once a second.
- Request for a lot the normal gates refuse (e.g. save in progress): `Decide` decides; nothing forced.
- Old ts3fixes with a new native: queue never drained, slots stay full, requests answer -2; harmless, Apex counts none.
- Apex changes the metric call site: its signature group `LotCloudedSkip` stays off; no effect here.

## Mutants

`clouded-lotquery.inl` manual runner: 9 killed, 0 survived (recorded with gate-check).
