# Handoff gapb2-recskip-homesat-1219 (triage of clouding-gap-b2-1219, EA 1.69, test/clouding-gaps-lenovo-1219 @75a37317a)

Branch `bugfix/gapb2-recskip-homesat-1219` off dev `bugfix/gapb2-homeskeep-decay-1219` @30c86ec59. Static only; no build, no mod code change.

## gapb2-recordskip: HARNESS BUG (hollow repro)
- Evidence (job ts3native.log): `clouded: born list Sunset_Valley.world.txt lots=26` and `clouded: born open ... skipped 26` at the FIRST load,
  so it was not a measuring mark: 26 community lots born, no record rows for them (`recskip open rows=3209 measured=7579`), then
  `recskip: pick lots=0 skips=0 rabbithole=False written=0`, second load `skipped 0` -> hollow.
- Cause: job `clearUserDirs: ["ts3native/lw/clouded"]`, but `clearUserDirs` (tools/harness/queue.ts:1087) deletes files of that folder only,
  not subfolders; the born list lives in `lw\clouded\skip\` (native/ts3native/clouded.cpp:2756). Pick gate: mods/ts3fixes/src/CloudedRecSkip.cs:81-110.
- Fix: rerun job clears `lw/clouded`, `lw/clouded/skip`, `lw/clouded/recskip`. FpIdle (dropped far parking, e271d3961) is unrelated: no far Sim in this path.

## gapb2-homesatload: OUR BUG, NOT FIXED
- Evidence: `homes-at-load arrival why=arrival world-start candidates=6 born=6 left=6` (the fix ran), then
  `clouded: born before-objects lot=0xADE5002963814510 before=4 kept=0 hint=0 foreign=0: -7`, `born foreign-objects ... objects=4: stays born`,
  `homes-at-load unfinished lot=0xADE5002963814510 why=move-in scope=household`, then `pagein-retry-refused ... rc=-7 tries=5..35` every ~300 s;
  CloudedBornLeft stayed 1 for 669 s (FAIL). Lot = "Shang Simla Base Camp" (the household's vacation home, born empty at the mark).
- Code: -7 from native/ts3native/clouded.cpp:2096-2099 (objects on the lot before the page-in, not kept), sticky CL_FOREIGN at clouded.cpp:2190-2194;
  retry log mods/ts3fixes/src/CloudedBorn.cs:1791.
- Open: which 4 objects EA (or our code) placed on the born base camp before world-start page-in (likely arrival objects: household
  car/inventory/vacation items). Next: log class/id of the before-objects at the -7 site (ClB7First), then either count them as kept
  (hint) for household-scope homes-at-load or page in before EA places them. FpIdle not implicated (no far-park lines on this lot).
- The rerun2 queue reruns homesatload unchanged: it will FAIL again until this is fixed.

## Remaining steps
1. Root-cause and fix homesatload (above); if mod code changes: new EA 1.69 build + builds.json row naming the lane, repin queue.
2. docs/405 pre-mortem + static review section, regexCases (none changed here).
3. `node tools/selftest-all.ts --base 75a37317a`, gate same base, `chain --after gapb2-rerun-1219` with clouding-gap-b2-rerun2-1219.json, autoshare, PR #3 note.
Queue dry run: `node tools/harness/queue.ts tools/harness/queues/clouding-gap-b2-rerun2-1219.json --dry-run --no-preflight` exit 0.

## Update 12-19 night: homesatload FIXED (household-rule bug)
- Base camp was marked born at China visit 1 (household unknown, switch ON path let empty travel homes be born). Fix `CloudedHomesCore.MarkGate`: travel homes stay loaded. docs/405 §14, fix-ledger row.
- Build `ts3fixes.package.gapb2-rerun2-1219-ea169`; queue clouding-gap-b2-rerun2-1219 repinned, homesatload proof now candidates=0 born=0 left=0 + no base camp mark. Dry run exit 0.
- Left: selftest-all --base 75a37317a, gate, chain --after gapb2-rerun-1219.


## Update 12-19 late: unknown-household deed lots (WIP, NOT BUILT)
- Check 1 [verified, code]: with the active household unknown, the mark gate (both switch paths) still marked community lots and
  (switch ON) empty homes even when a household holds a deed on them: `hhLot` was computed only with hh known. Fix: CbHomeGate asks
  `AnyHhDeedHolds` (HouseholdDeeds.cs, any household's deed; no list or throw = yes) while unknown; MarkHomeGate / MarkGate return
  kHomeUnknownHh for such a lot (kHome when known). Plain community lots and deed-free empty homes still mark (§216 design; held gate after).
  Mutants `mark/homes: deed lot born while household unknown` killed; householdexempt 137/137, exit 0.
- Check 2: 11 scope-site FAILs. 6 pre-existing on 75a37317a (CloudedGapsA2.cs 4, CloudedCatchUpCoop.cs 2; base selftest exit 1, so the
  incremental selftest-all/gate WOULD fail); 5 introduced on this line (Liveness.cs LgForce/LgForcePick, gapb branch). All reviewed
  (TlHousehold / UdPlayer / ForceMay exemptions present) and registered in sites.json.
- Left (next agent): build `ts3fixes.package.gapb2-rerun3-1219-ea169` (EA 1.69 refs, as 17bfc6d90), builds.json row naming the lane,
  repin tools/harness/queues/clouding-gap-b2-rerun2-1219.json, dry run exit 0; then steps 3-4 of the brief (selftest-all --base 75a37317a,
  gate, push, chain --after gapb2-rerun-1219, autoshare, PR #3 note). Risk: an unplaceable deed object (HhDeedLot known=false) makes
  every lot count as the household's while unknown -> fewer lots born at world-file loads (safe direction; watch the mark line counts).

## Update 12-19 night 2: rerun3 built
- Build `ts3fixes.package.gapb2-rerun3-1219-ea169` (0a6f6661b, EA 1.69 refs, sha256 in builds.json); queue clouding-gap-b2-rerun2-1219 repinned, dry run exit 0. Left: selftest-all, gate, push, chain, autoshare, PR #3 note.
