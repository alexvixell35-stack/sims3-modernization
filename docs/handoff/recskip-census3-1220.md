# recskip-census3-1220 handoff

## 2026-12-20 triage of clouding-recskip-fix2-1220 recskip-fix2-r1 (build ee43e7aec, 0.36.370-rk1220a), agent 1 stopped at the context cap

Verdict: harness/repro bug [inferred], fix2 itself works (no rc=-6, pagein created=18 then created=1, fail=0).
Evidence (ts3native.log of the job):
- l.3725 `clouded-ids: mark-destroy lot=0x7D6F0014C9E07310 id=0x6C110022C391FE60 class=SearchLightRabbitHole ... < Fixes.RsPageOutOne`
- l.3727 census right after the destroy: `objects=6 expect=6 equal`
- l.3731 `clouded: recskip pagein lot=0x7D6F0014C9E07310 io 0 load 0x1 ctx 1 created 1 left 0` (same call, same tick as the destroy)
- l.3874 step 17 census 6 s later: `objects=6 expect=7 differs`
Cause [inferred]: `RsPageOutOne` paged the record back in inside the same call as `o.Destroy()`; EA finishes a destroy later
(docs/370 §30: a destroy leaves the lot list passes later), so the re-created object either got a new id (not a record, not
counted) or went away with the pending destroy. Not proven which: the new diag line names it.

Done (uncommitted parts committed as WIP in this branch):
- keepkinds fix d3621bac8 cherry-picked.
- `CloudedRecSkip.cs`: `pageout` returns `recskip: pageout lot= obj= class rc=` and no longer pages in; census differs logs
  `recskip: census non-record lot= obj= class` (up to 8) per differing lot (harness half only, kCloudedRecordSkip default off).
- repros.json `clouded-recskip-sv`: pageout (mustMatch rc=1, 5 s) -> census -> pagein (5 s) -> census; regexCases for the pageout regex.
- ts3fixes EA dll built: TS3_REF_DIR=<main>/game-copy/assemblies-ea169 TS3_BUILD_DIR=C:/ts3wt/recskip-census3-1220/build-ea169
  (Ts3Fixes.dll only seen in build-ea169; check whether build-fixes.ts also wrote the package and where).

Left (in order): find/stage the ts3fixes package as `ts3fixes.package.recskip-census3-1220-ea169` in main game-copy,
refs-resolve-check 0, builds.ts add (lineage recskip-census-ea169; native asi unchanged = reuse ts3native.asi.recskip-census2-1220-ea169);
queue tools/harness/queues/clouding-recskip-fix3-1220.json (copy of fix2, gateBranch bugfix/recskip-census3-1220, ts3fixes pin,
job recskip-fix3-r1, add log-forbid nothing new; the `census non-record` line is diag only), dry run 0; docs/370 §57.10 line;
heavy-turn lock (respect heavy-turn.priority: v0.3.6 gate first), selftest-all + gate-check --base ee43e7aec, push, chain at the
alive tail (kit agent reorders behind the v0.3.6 kit), autoshare, PR #3 post.
If the rerun still differs: read the `census non-record` lines: a SearchLightRabbitHole under a new id = native page-in of a
destroyed record re-creates under a new id (our bug, clouded-recskip-ops.inl); nothing extra = the object was lost.
