# Re-clouded graves lose their dead Sim (2026-12-13)

Branch `bugfix/recloud-grave-desc-1213` off dev `merge/integration-1212d` @c17c7fbcd. Folded into `merge/integration-1212e` first. Not run in the game.

## Cause [verified, source + 1212c logs]
`CiUrnsRelease` sets `Urnstone.DeadSimsDescription` null at the page-out and holds the Sim in memory. `CbFinish` returns through
`RcFinish` for a re-clouded lot, before `CiPageIn`, so `CiReattach` never ran. All four lots in the logs kept their urn live
(`keepkind kind=urnstone`): the urn never left, only its reference was cleared. The `urn out` lines have no `urn in` line.

Lines at @c17c7fbcd: cleared `CloudedIdentityUrn.cs:264`, early return `CloudedBorn.cs:2088`, skipped reattach `CloudedBorn.cs:2150`, `RcFinish` `CloudedRecloud.cs:1957`.

## Fix: every way a lot comes back
| Path | Before | Now |
|---|---|---|
| Re-cloud page-in (`RcFinish`; normal, must-load, save, travel) | never | `CiLotIn` after `RcReattach`, before the census |
| Born page-in, check equal | `CiPageIn` | same |
| Born page-in, native rc -21 and check differs | never (parked born urns too) | `CiLotIn` in `CbFinish` |
| Page-out refused / aborted after the release (begin, seed, keep arm, write) | `CiReattach` each | same |
| Page-out: keep ids refused, native fault (-20, -99), hull or detach failure, a throw | never | `CiOutEnd`, `finally` of both page-out drivers |
| Page-in failed (other rc) | - | only live urns; the rest stays held for the retry |
| Unchanged grave lot (`same=1`) at a save | stays out, held Sim is in no save | `same = false` while urns are held: page row, so the save pages it in |
| The page-in check threw (new in 1212d: `SgFinishThrew` catches it) | never | `CiLotIn` in `SgFinishThrew`, added at the fold |
| World quit | held Sims of the old world stayed and could reach the next world's urn | `CiUrnsWorldQuit` |

Once per release: an attached ref leaves its list, a second call finds nothing. `CiResPageIn` (id remap) runs first, as in `CiPageIn`.
The save barrier finishes waiting checks (`CbSaveFlush`) before EA writes, so no Alienware-owned function is changed.

## What `nulled=` covers
Every reference field (no value types, no strings) of every script object in the lot's vector that was set at the page-out and is null
at the page-in. Seen in 411 `recloud in` lines on this laptop: `Urnstone.DeadSimsDescription` (13 lines), `ChairSectional.mBuildBuySuite` (2).

| Reference cleared or lost at a page-out | In `nulled=` | Restored on the re-cloud path |
|---|---|---|
| `Urnstone.DeadSimsDescription` | yes | fixed here |
| `Career.mCareerLoc` (job / school building) | no, the Sim holds it | fixed here (same missed call) |
| `BuffInstanceHaunted.mUrnStone` (haunted NPC) | no, the buff holds it | fixed here (same missed call) |
| `PlantDefinition` fields | yes | yes, by name (`repaired=`) |
| `VisualEffect` fields (e.g. `JunkPile.mFullVFX`) | yes | EA startup, `RcRestoreFx`, `RcReslotFx`; the census counts them |
| `BuyModeSuite` fields (`ChairSectional`, `Cabinetry`, `SwingSet`, `BoxStall`) | yes | EA's getter makes a new one; no saved data |
| Kept items' container and slot | no | yes, `RcReattach` |
| Houseboat hull and its lot | no | yes, `RcHullRebind` |
| References to objects outside the lot (tokens) | yes, if unresolved | yes by id; failures are `unresolved=N` (known open item, not changed here) |
| Any other type | yes | not expected; now reported as lost |

## Detection
New line after `recloud in`, when a field is null and neither repaired nor one EA makes again:
`recloud: FAIL refs-lost lot=0x8C41002E8A3EC4D0 lost=1 [48EE0030CDBF8AE0:Urnstone.DeadSimsDescription]`.
`queue.ts` `NEVER_LOG` fails every job that logs it, without a queue entry. Builds up to 1212c do not log it: forbid
`recloud in .*nulled=[1-9]` in their queues.

## Saves already written with the loss
- Detectable [verified, decompiled 1.67]: the urn is saved with `DeadSimsDescription` null, but keeps `mOriginalHouseholdId`,
  `MinuteOfDeath`, `mTimeOfDeath` and the epitaph. A grave EA left empty has none of these set [inferred].
- The Sim may still be in that first save: `Relationship.sAllRelationships` is saved, and relatives' `Genealogy.mSim` points to it.
- The next load removes it step by step [verified, rule]: only an urn or a household calls `Fixup`, and `PostLoadFixUp` drops the
  relationships of every description without it. After one more save only the family tree can still hold it.
- Repair: possible in principle for a save not loaded and saved again since (find the dead Sim without an urn). The urn has no id of its
  Sim, so a lot with several empty graves is ambiguous. Not built. No save with the loss was read here [inferred].
- Only test builds with `kCloudedRecloud` and `kCloudedStableIds` can have written one.

## Repro and queue (NOT RUN)
Repros `recloud-grave-desc-tb` / `-sv`: new game, dead-Sim reference (`deadrel`: id, relationships, family tree, ghost alarm), the
second pass re-clouds the grave lots, page in, compare, save, reload, compare. `deadrel` used to hide this loss, because the held set
answered for the empty grave; such a grave now counts as `differs`.
Queue: `docs/handoff/recloud-grave-desc-1213.queue-draft.json`, jobs `tb-grave-desc-fix` and `sv-grave-desc-fix`. **Both save and reload.**
A draft on purpose: its pins name the set int1212e-ea169, which is not built yet. Never run it on int1212c-ea169, 1208z or far-sim-1213-ea169
(not save-safe). The control job without the fix is removed: the 1212c logs already show the loss, and it would have saved on 1212c.
When the set is registered: move the file to `tools/harness/queues/recloud-grave-desc-ea-1213.json`, set the native version in the
`logRequire` and `regexCases` rows (they still read 0.36.348-int1212cea) with `tools/harness/repin.ts`, dry-run, then:

    TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe node tools/harness/queue.ts tools/harness/queues/recloud-grave-desc-ea-1213.json

## Review at the fold (2026-12-13, static)
- **No off switch.** The fix adds no behaviour of its own: it gives back what our page-out took, and runs only when `cloudedborn`,
  `kCloudedRecloud` and `kCloudedStableIds` are on. With clouding off nothing is held and nothing changes. A switch could only turn the data loss back on.
- **Household graves**: a grave whose dead Sim belongs to or knows a household, selected or unknown-scope Sim refuses the page-out
  (`CiPlayer`, `CiRelPlayer`), so it is never cleared. If that changes while the lot is out, the Sim still goes back.
- **Graves empty for another reason**: `CiUrnsOf` holds only urns with a Sim, `RcRefs` lists only fields that were set. An empty grave is neither filled nor reported.
- **Frozen page-out**: no step ends between `CiOutGate` (release) and the row write, so `CiOutEnd` cannot give a Sim back in the middle of a page-out.
- **Object-loss fixes of 1212d**: a drop that throws puts its lot in `sRcLots` first (`RcDropThrew`), so the Sims stay held; a short page-in queues no
  check, so they stay held until the rest is in. No path attaches twice: an attached urn leaves its list. One gap closed: a check that throws (table above).
- **Open, rare**: a half loaded lot that a travel or town-move save writes all the same. Its live urns are written without their Sims.
  Normal saves are refused in that state, and the job fails on the half load by itself.

## Builds
Both from the branch BEFORE the fold: without the object-loss fixes, not for a saving run. The 1212e set replaces them.
- Steam 1.67 `ts3fixes.package.recloud-grave-desc-1213-steam` b34f69edfae7
- EA 1.69 `ts3fixes.package.recloud-grave-desc-1213-ea169` e75793fb3dc7

## Not proven
- The whole fix in the game. The rc -21, aborted page-out, `same=1` save and world quit cases come from reading the code, no log shows them.
- A kept urn stays live without its Sim while its lot is out, as before. EA's ghost alarm does nothing then [verified, decompiled].
- The ghost's next visit hour is drawn again at the page-in (EA's own `CreateAlarmSpawnGhost`), as on the born path.

## Checks
- Selftests `recloud`, `cloudedidentity`, `frozenpageout`, `cloudedalarmcarry`, `saveguard`, `modguard`: rc 0 (first two with their mutants).
- ts3fixes builds for Steam 1.67 and EA 1.69: rc 0. Queue dry-run: rc 0.

## Left
- Full `node tools/selftest-all.ts` on the merged tip, after the game chain. Until then the fold is **not fully tested**.
- Build and register the EA 1212e set, activate the draft queue, run it.
