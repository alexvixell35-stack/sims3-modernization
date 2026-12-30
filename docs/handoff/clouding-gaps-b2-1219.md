# Handoff: clouding gap tests B2 (2026-12-19)

Branch `test/clouding-gaps-b2-1219`. Queue `tools/harness/queues/clouding-gap-b2-1219.json`, 6 jobs, dry-run exit 2 has TWO sources: 2 not-checkable WARNs (recordskip, harmless) and, the real blocker for chain.ts, test-audit `V wait-progress` lines (generic x3, homes-at-load-china): chain start refuses to arm on any V line. Fixed 12-19 by queue-level `auditWaive` wait-progress (bounded polls); `test-audit.ts --at start` now exit 0. `reach: 0 error(s)`. Nothing run in game.

Test package: `node tools/setup/build-fixes.ts --on kCloudedGenericProducers,kCloudedGenericDecay,kCloudedGenericProcesses,kCloudedRecordSkip,kCloudedHomesAtLoad --name gapb2-1219 --tag gapb2-1219`, copied to `game-copy/ts3fixes.package.gapb2-1219`, `builds.ts add` (lineage `clouding-gaps-b2-1219`). asi/ini/agent stay rc1219d. Rebuild + re-add if ts3fixes source changes.

| Switch | Job | Repro | Proving line | Unverified |
|---|---|---|---|---|
| HomesKeepOccupied | gapb2-homeskeep | clouded-desim-return-homeskeep-sv | `desimreturn: state on=1 keep=1` x2 | - |
| GenericProducers | gapb2-generic-producers | clouded-catchup-generic-producers-sv (sunflower, junkpile, tiberium; soft place steps) | `clouded-catchup: lot=.. mechanisms=(..,)?<callback>:[1-9]` | catalog item exists (SP/Store), takes the hand-armed alarm, carry keeps it |
| GenericDecay | gapb2-generic-decay | ...-decay-sv (terrariumdirt, chocolatespoil) | same | same |
| GenericProcesses | gapb2-generic-processes | ...-processes-sv (dishwasher, clothesline) | same | callback may throw on an object without state (shows as `threw`) |
| RecordSkip | gapb2-recordskip | clouded-recskip-sv | `recskip: census ... equal=3 differs=0` x4, `recskip: pick ... skips=[1-9]`, `index-written rows=[1-9]` | none new |
| HomesAtLoad | gapb2-homesatload | homes-at-load-china (was homes-at-load-sv, weak) | `cloudedborn: homes-at-load arrival why=arrival .. candidates=[1-9].. born=[1-9].. left=0` (hooks run only with the switch ON, OFF = no line = FAIL; OFF recorded: China 30 lots held, docs/370 sec 167). Need `homesBornAtArrival>=1` (precheck.ts, new): first arrival line with candidates>=1 and born=0 -> HOLLOW-PRE | repro UNVERIFIED (never run), est ~40 min; france = same repro, spare |

Test op: `catchupplace:<item>` (CloudedCatchUpCoop.cs `CpPlace`), reached only by a harness reflect_call, refuses a household lot, prints `clouded-catchup: place item=.. created=.. placed=.. armed=.. alarms=..`.


## 12-19 follow-up
Item check (offline, inferred): callbacks of all 7 items exist in this install's script assemblies (alarm-callback-census.csv, generic-catchup-families.csv). Catalog presence not provable offline; sunflower (PvZ) and tiberium are Store-set items, terrariumdirt needs Pets, chocolatespoil / junkpile / clothesline / dishwasher base-game classes. Place steps are soft; HOLLOW at 0 covers all-missing. Callback bodies were read as state/VFX/sound only by the earlier agent (CloudedCore.cs comments); a throw shows as `threw`. Nothing swapped.
