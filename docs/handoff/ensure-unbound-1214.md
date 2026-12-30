# Handoff: ensure-unbound-1214 (AW27)

Branch `duet/ensure-unbound` from `origin/test/clouded-save-fix-steam-1214` (80542f54fb). Built offline, **not compiled as a product, not run in game**.

## The finding
Steam 1.67, set csfix-1214-steam167b, queue saveload-resave-1214-steam: the guid job FAILs on its forbid rule with
`cloudedborn: ensure-held lot=0x6C11001ADE9027C0 at=check state=unbound noscript=5`. The same line, lot and count come in the smoke and
two-games jobs, in game 1 (new game, Sunset Valley) before any save, at the lot's sliced page-in near the camera. No `ensure-late` follows, so
the lot stays held all session. The lot is a lived-in NPC home (Thornton Wolff, docs/370 §87; a vehicle-keep lot in keepset-drop-repro-1212).

## 1. Design check of the gate
`CloudedCore.EnsureState` (CloudedCore.cs:2525) says unbound when `ns` > the mark's script-less count, and a lot with **no mark in this
session counts as 0 allowed**. `ns` (CloudedBorn.cs `CbEnsureState`) = entries of the lot's native list with no script proxy, no queued
start-up, not an effect, not a recorded transient. The only writers of the mark's list are the born mark (CloudedBorn.cs:700) and the
houseboat units (CloudedHouseboats.cs:353) [verified in code].

How this lot gets there [verified in code, the path; that this lot took it is inferred, see "What decides it"]:
- First mark, new game: the active household is not known yet, so an inhabited home gets no row (`CbHomeGate`, CloudedBorn.cs:738-747;
  `CloudedHomesCore.MarkGate`, `kCloudedHomesAtLoad` off). No `sCbMarkNoScript` entry.
- Second pass (`kCloudedSecondMark` on): writes no row (`written=0`) and feeds every candidate, keep lots included, to the live re-cloud
  (CloudedSecondMark.cs:150-161). The re-cloud pages out the lot's native-only objects with the lot (`RcNativeOnly`, CloudedRecloud.cs:932,
  docs/376 §11.10).
- The camera comes near: sliced page-in, `CbFinish` -> `CbEnsure(.., "check")` before the `RcIsOut` branch. The page brings the native-only
  objects back without script, as they left. No mark, so 0 allowed: unbound, and the count never falls, so no `ensure-late`.

Candidates for script-less objects on a lived-in lot:

| Kind | Counted by the gate? | Verdict |
|---|---|---|
| World-file objects with no script (OBJD `319E4F1D` native-only, docs/370 §104.2) | yes | **expected**: no script by design; they page with the lot and come back the same [verified in code: RcNativeOnly; the 5 = this kind is inferred] |
| Effects (`2DA18F83`) | no (`NativeOnlyOut`) | expected, already out |
| Recorded spawner Spirits | no (`CbTransientNative`) | expected, already out |
| Objects with a queued start-up | no (`GetProxyPreInit`) | pending, not unbound |
| Inventory items, family inventory, mailbox and trash can of the home, Sim-held objects | no: script objects with a proxy; `CbHomeInventories` moves only proxied items (CloudedBorn.cs:2003) | not script-less [verified in code] |
| Sim-owned items not instantiated | not in the lot list (kept in the description) | [inferred] |
| Objects whose script starts lazily / EA keeps unscripted until used | none known in the sources read; every OBJD script object gets its proxy at load | [inferred] |
| Objects placed by the sliced page-in before bind | would be pending (pre-init) or ready by the late look; a hold for good does not fit | [inferred] |
| Native-only objects beside the layer (born page-ins, docs/1000 N rows, `kept .. hidden=`) | **yes**, while the census takes them out of the count (`nLeft`, CloudedBorn.cs:1025, 1033) | expected; not changed here (one thing at a time), open below |
| A saved script that did not bind (save-load without reader, §189) | yes | the real case the gate is for; still held |

Answer: **expected**, not a lost script. The gate has no base for a lot the re-cloud sent out without a born mark.

## 2. Change (commit on this branch)
- `CbEnsureBase`: the base is the lot's last re-cloud page-out (newer than any mark), else the mark, else -1 as before.
  `CbEnsureNoScript` is the gate's per-entry rule; `CbEnsureCount` counts a list by it.
- `RcOutIter` (CloudedRecloud.cs:1593, 1687): counts the page-out's native-only objects by that rule, kept ones included, and stores the base
  once the row is written (after the last refusal). Session only, cleared at both world resets.
- `ensure-held` line gains ` base=N via=recloud|mark|none` (read-only; the queue's forbid regex still matches).
- A page that comes back with more script-less objects than it left with is still held. Household lots never re-cloud, so they keep today's
  rule; nothing is cut or skipped for any Sim. No new switch: a fault of the gate (docs/370 §233 rule).
- Self-test `bornensure`: model cases (the AW27 shape, one more than its page-out, base vs mark both ways, pending stays pending), wiring checks
  for the re-cloud call site and the resets, 26 mutants. The suite's travel-save wiring check was stale on the base (savewrite.cpp now names
  `SwMarkFile` on its own line): it accepts both shapes now.

## What decides it in the game log (no new run needed to read)
In the same log as the forbidden line, for 0x6C11001ADE9027C0:
- `cloudedborn: born-second-pass candidate lot=0x6C11001ADE9027C0 ... fed to re-cloud` (or an auto re-cloud `recloud: ... out lot=`), and no
  `cloudedborn: marked lot=0x6C11001ADE9027C0`.
- `recloud native-only lot=0x6C11001ADE9027C0 object=.. product=..` lines: 5 of them that are not `2da18f83` confirm the count. If the
  product keys there and the ids at the page-in differ, or the lot has a born row, this explanation is wrong and the 5 need their keys
  at the page-in (the new `base=` field then shows `via=mark`).
With the fix: want no `ensure-held ... state=unbound` for that lot, or a line with `via=recloud` and `noscript` above `base`.

## Open
1. N rows (native-only objects beside the layer on a born page-in) count in the gate but not in the census. Not seen here; exclude them
   when a log shows `ensure-held ... via=mark` on a lot with `kept ... hidden=` > 0.
2. A save-load session has no mark at all: a re-clouded lot is covered now, a lot first paged in from a save-load row with native-only
   objects is still held (base -1). Vacant homes on the defer lists have none (mailbox + trash can).
3. Compile ts3fixes (Steam 1.67, EA 1.69), then the queue again; do not loosen the forbid rule.

Assisted with AI
