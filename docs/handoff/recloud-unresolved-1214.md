# Handoff: re-cloud page-in with unresolved tokens next to houseboat units (AW25), 2026-12-14

Branch `duet/recloud-unresolved`, base `merge/integration-1212e` (eed9f922eb). Read only first, then one fix (below). No game run.

Case (Steam laptop, night chain int1212e-night, Isla Paradiso sweep): lot 0x08F300536B484C00 FAIL "page-in recloud", census equal,
objects 26/26, pose and state equal, `unresolved=284`, first unresolved a Sim-side id 3A7A0055411FA3A0. The two neighbouring
houseboat units were refused "ext word not carried" (known). In the log the lot went out and in through the automatic re-cloud at
the same time as the units. The other nine lots of the sweep pass.

## What `unresolved` counts
- One count per token record that `RcMarshaler.Read` resolves to null (CloudedRecloud.cs:51-66), reset at the start of every page-in
  (`RcBeforePageIn`, CloudedRecloud.cs:2004-2011), reported in the `recloud in` line of `RcFinish` (CloudedRecloud.cs:2100-2105). Any
  value fails the page-in (`inOk`, CloudedRecloud.cs:2100). [verified in code]
- The seed writes one token record per outside object: every live GameObject not in the page, every household, every description of
  every household and the statics, whether the lot refers to it or not (`RcSeed`, CloudedRecloud.cs:1283-1357).
  EA's writer then writes a back reference wherever the lot refers to that object (the visited table maps it to the record).
  [verified in code for our side; that EA's reader calls `Read` once per record is inferred]
- So 284 is 284 distinct outside objects, Sims, descriptions or households that did not resolve, not 284 references to one id. One Sim
  gives at most a `sim` and a `description` token (plus its household). 284 from one Sim-side id is not plausible. [inferred from the above]
- A token resolves to the live object, else to the page-out reference in the by-ref maps (`RcResolve`, CloudedRecloud.cs:1234-1275).
  A Sim token reads `SimDescription.Find(id).CreatedSim`: a Sim that is not instantiated at the page-in (desimmed NPC, Sim off the
  world) resolves only through `sRcTokSim`. With the maps intact a destroyed object or desimmed Sim still resolves (byref). So an
  unresolved token needs an id that is gone now AND missing from the by-ref map. [verified in code]

## Findings by likelihood
1. **The by-ref maps are dropped while a sliced drop is in flight** [verified in code; that it happened here is inferred].
   A sliced page-out (the automatic re-cloud, `RcOut(id, true)` / RcStep) seeds the maps (CloudedRecloud.cs:1573-1577), but its lot
   joins `sRcLots` only at the drop end (`RcSliceEnd`, CloudedRecloud.cs:1919), several sim steps later. A page-in check of any other
   re-clouded lot that finishes in that window runs `RcFinish`, removes its own lot from `sRcLots` and found `sRcLots.Count == 0`, so
   it dropped every map (base CloudedRecloud.cs:2135). The check loop runs every frame regardless of the drop (CloudedBorn.cs:1865-1898),
   and §172 only refuses a page-out of the same lot (CloudedRecloud.cs:1388). At this lot's later page-in every outside object or Sim
   that is gone by then (desimmed NPCs first: a Sim token is the only kind that is unresolved for any Sim not instantiated) reads null.
   This fits a Sim token first and a large count, and only when page-outs and page-ins overlap (the automatic re-cloud running next to
   the sweep and the unit attempts). The drop-end outside check is also silently skipped then (`if (sRcTokObject != null)`,
   CloudedRecloud.cs:1903). The comment at RcSliceAbsorb (CloudedRecloud.cs:1717-1720) already expects "dropped whole".
2. **Counters belong to the last page-in, not to the lot judged** [verified in code]. `RcBeforePageIn` resets the global counters at the
   start of every page-in, born ones included (CloudedBorn.cs:1660, CloudedSliced.cs:363), and the lot's `RcFinish` reads them frames
   later from the check queue (CloudedBorn.cs:1707, 1898, 2115). A unit pages in as two page-ins (`HbPageUnit`, CloudedHouseboats.cs:388).
   A page-in that starts between this lot's page-in and its check resets (hides) or replaces its numbers. So the 284 may be another
   re-clouded lot's tokens, and that lot passes if a born page-in reset the counters before its own check. This does not create
   unresolved tokens; it decides which lot is blamed. Not fixed here (needs the per-check snapshot in `CbCheck`; see Open).
3. **A later lot's seed prunes its own objects from the maps** [verified in code: CloudedRecloud.cs:1319-1323]. Out A, out C, in A while
   C is still out: A's tokens for C's paged objects read null (destroyed, not in the map). Objects only: a Sim is pruned only when it is
   in C's page vector (`Classify`, RecloudCore.cs:42-43); whether a Sim can be in a lot's native vector is not checked here [inferred: rare]. Needs a lot that stayed out
   while this one came back; the units were refused, so only another trigger lot fits. The unresolved lines would then name
   `census=out-lot=0x<C>` (`RcCensusOf`, CloudedRecloud.cs:2034-2041).
4. **An aborted out of another lot drops the maps** [verified in code: base CloudedRecloud.cs:1578 (seed threw) and 1587 (RkArm refused)]
   while other lots are out. Needs a `recloud: out lot=... fail seed threw` or `... refused ... (aborted` line between this lot's out
   and in. The unit refusal "ext word not carried" is decided before the native begin (CloudedRecloud.cs:1513 vs 1569), so it does not
   drop anything. [verified in code]
5. **The houseboat neighbours themselves** [inferred]. Their refusal touches no map (item 4). Houseboat objects and Sims that were live
   at this lot's seed and gone at its page-in (a unit that paged in or a hull that sailed, CloudedHbSailLive) become unresolved only
   through items 1, 3 or 4. The prefix 3A7A0055 matches a houseboat lot id seen on IP (0x3A7A005540D45EF0, CloudedRecloudUnit.cs:108),
   which suggests the Sim was made in this session (a houseboat NPC household?) [guess].

## Fix (item 1 and item 4): drop the maps only when idle
- `RecloudCore.TokensIdle(lotsOut, dropInFlight)` = no lot out and no drop in flight (RecloudCore.cs, after `TokenKind`).
- `Fixes.RcDropTokensIdle()` (CloudedRecloud.cs, after `RcDropTokens`): used by `RcFinish` and both abort paths. When it keeps the maps
  only because a drop is in flight it logs `recloud: tokens kept (drop in flight lot=0x...)`. World load and quit still drop always.
- Effect: strong references to the page-out objects live until the last lot is in and no drop runs (the documented design,
  CloudedRecloud.cs:1301-1303). No Sim is touched; household and selected Sims are never in a re-cloud (RecloudDecide). No switch:
  restores the intended lifetime of existing state under `cloudedrecloud` (default off). [not compiled] in the game build; the core
  is compiled by the recloud selftest.
- Selftest: recloud suite, 4 checks of `TokensIdle`, 2 mutants (marker lines in RecloudCore.cs and the suite's MUTATIONS), 2 text pins
  of the call sites (W2 list).
- Does not fix item 2 (blame) or item 3 (later lot still out).

## Open: log facts needed to confirm (from the int1212e-night sweep log)
- The `recloud in lot=0x08F300536B484C00` line in full: `tokens=` and `byref=` (byref=0 with tokens in the thousands points at item 1).
- `recloud: unresolved-kinds lot=0x08F300536B484C00` and the 8 `recloud: unresolved ... census=` lines (kinds split; `out-lot=` = item 3).
- Between this lot's `recloud: slicing lot=0x08F300536B484C00` and its `recloud out lot=0x08F300536B484C00`: any `recloud in lot=` of
  another lot (item 1). With this fix: any `recloud: tokens kept` line.
- Between its `cloudedborn: ... pagein` / native page-in and its `recloud in` line: any other page-in start (`pagein`, `cloudedhouseboats:
  pagein unit=`) (item 2), and which lot's `recloud in` carries the same `first` id.
- Any `recloud: out lot=... fail seed threw` or `refused ... (aborted` line in that window (item 4).
- What 3A7A0055411FA3A0 is: the token kind number before the id in `first` (6 sim, 4 description) and the Sim's name / household.
- Code fact not available here: whether EA's `PersistReader` calls the group marshaler's `Read` once per record (back references
  from the read table). Static check in the Mono script DLLs would settle the "one token per object" reading.
