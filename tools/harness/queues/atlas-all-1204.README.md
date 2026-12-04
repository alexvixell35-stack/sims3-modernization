# atlas-all-1204: start-line repin list

Queue `atlas-all-1204.json` tests the combined Boundless Atlas build `feature/atlas-all-1204` at `31ea5c1`
(boundless-atlas `docs/handoff/atlas-all-1204.md`). This file lists the other Atlas queues whose start-line rule pins
values of an older build. None of them is changed here: each keeps passing on the build it was staged for. Repin a
queue only together with its build (asi, mod set, sha256).

## New pin

Start line of the build, read from the built `atlas.asi`:

```
atlas 0.3.21 p1=5 loadA=5 w8192=1 rings=7 fz=3 rebase=30 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3 built <date> <time>, TS3W.exe link stamp 0x<8 hex>, commit 31ea5c1
```

As a rule (the form `atlas-all-1204.json` uses):

```
^atlas (?:0\.3\.21) p1=5 loadA=5 w8192=1 rings=7 fz=3 rebase=30 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3 built .*, TS3W\.exe link stamp 0x[0-9A-F]{8}, commit 31ea5c1$
```

- The line now ends `, commit <sha>` (Atlas `19eb1df`, 2026-12-04). A rule that ends `link stamp 0x[0-9A-F]{8}$`
  matches no line of a build with the stamp: drop the `$` there or add the commit, whatever the field values are.
- `(?:0\.3\.21)` is the same text as `0\.3\.21`. Written that way `preflight.ts` finds the field run in the format;
  version, date and commit are compile-time pieces, so the rule ends as WARN "not checkable", not FAIL.
- Not on the start line, pinned by their own lines: `atlas:mw native 6` (was 1), `atlas:seed on 0.2.2-seed4` (was
  `0.2.0-seed2`), `atlas:reborn script on version 1 ReBorn=<n> p1=5` (only with `[Stream] ReBorn` on),
  `p1: script half ready (loadA-5)` (unchanged).

## Queues with an old pin

63 queue files, 63 rows (a file with two builds has two rows); 47 of them pin `fd=2 lr=1`. Made from the
required rules of every job (`extraAsi.logRequire` keys that start `^atlas 0`), not from the sample lines in
`regexCases`. "Old pin" and "New pin" name only the fields that differ; `absent` = the field is not on that build's
line. Every row also needs the commit tail of its new build.

| Queue | Old pin | New pin |
|---|---|---|
| `atlas-4096-release-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-8192-loads-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-8192-patches-1126-m1126c` | `oop=absent seed=absent born=absent tiles=absent paint=absent heights=absent fd=absent lr=absent` | `oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3` |
| `atlas-8192-patches-1126` | `0.3.9 born=absent tiles=absent paint=absent heights=absent fd=absent lr=absent` | `0.3.21 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3` |
| `atlas-8192-patches-p0fix-1127-m18` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-8192-patches-p0fix-1127` | `0.3.16 p1=2 loadA=4 rings=2 rebase=9 fd=absent lr=absent` | `0.3.21 p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-8192-patches-rerun1-1127` | `0.3.9 born=absent tiles=absent paint=absent heights=absent fd=absent lr=absent` | `0.3.21 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3` |
| `atlas-8192-patches-rerun2-1127` | `0.3.9 born=absent tiles=absent paint=absent heights=absent fd=absent lr=absent` | `0.3.21 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3` |
| `atlas-born-paged-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-cas-accept-save-wn2-1128` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-cawstitched-4096-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-cawstitched-farlot-1128` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-cawstitched-render-1128` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-cawstitched-render2-1128` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-cawstitched-render3-1128` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-cawstitched-render4-wn2-1128` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-ctor-rules-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-far-desc-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-frozen-park-1126` | `0.3.13 tiles=absent paint=absent heights=absent fd=absent lr=absent` | `0.3.21 tiles=1 paint=1 heights=1 fd=3 lr=3` |
| `atlas-frozen-sim-1126-m1126c` | `fz=1 oop=absent seed=absent born=absent tiles=absent paint=absent heights=absent fd=absent lr=absent` | `fz=3 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3` |
| `atlas-frozen-sim-1126` | `0.3.15 fd=absent lr=absent` | `0.3.21 fd=3 lr=3` |
| `atlas-houseboat-ip-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-hs1-terrain-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-knowncases-rerun-1204` | `p1=2 loadA=4 rebase=14 fd=2 lr=1` | `p1=5 loadA=5 rebase=30 fd=3 lr=3` |
| `atlas-knowncases-rerun2-1204` | `p1=3 rebase=19 fd=2 lr=1` | `p1=5 rebase=30 fd=3 lr=3` |
| `atlas-knowncases-rerun3-1204` | `p1=3 rebase=24 fd=2 lr=1` | `p1=5 rebase=30 fd=3 lr=3` |
| `atlas-loader-a-1126-m1126c` | `loadA=4 oop=absent seed=absent born=absent tiles=absent paint=absent heights=absent fd=absent lr=absent` | `loadA=5 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3` |
| `atlas-loader-a-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-lotseam-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-main-smoke-1126-m1126c` | `p1=2 loadA=4 rings=2 fz=1 rebase=2 oop=absent seed=absent born=absent tiles=absent paint=absent heights=absent fd=absent lr=absent` | `p1=5 loadA=5 rings=7 fz=3 rebase=30 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3` |
| `atlas-main-smoke-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-main-smoke-p0fix-1127-m18` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-main-smoke-p0fix-1127` | `0.3.16 p1=2 loadA=4 rings=2 rebase=9 fd=absent lr=absent` | `0.3.21 p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-main18-smoke-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-main20c-smoke-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-main20g-cfgprobe-rerun1-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-main20g-rerun1-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-oop-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-p0-load-p0fix-1127-m18` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-p0-load-p0fix-1127` | `0.3.16 p1=2 loadA=4 rings=2 rebase=9 fd=absent lr=absent` | `0.3.21 p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-p1-probe-1126-m1126c` | `p1=2 oop=absent seed=absent born=absent tiles=absent paint=absent heights=absent fd=absent lr=absent` | `p1=5 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3` |
| `atlas-p1-probe-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-p1guard-rerun-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-poc-gate-wn2-1128` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-poc-lots-wn2-1128` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-pond-world-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-predict-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-rebase-p1-1126-m1126c` | `rebase=2 oop=absent seed=absent born=absent tiles=absent paint=absent heights=absent fd=absent lr=absent` | `rebase=30 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3` |
| `atlas-rebase-p1-1126` | `0.3.15 rebase=6 fd=absent lr=absent` | `0.3.21 rebase=30 fd=3 lr=3` |
| `atlas-rebase-strip-build-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-rebase-strip-compare-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-rebase-terrain-slide-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-rings-fog-1126-m1126c` | `rings=2 oop=absent seed=absent born=absent tiles=absent paint=absent heights=absent fd=absent lr=absent` | `rings=7 oop=4 seed=2 born=4 tiles=1 paint=1 heights=1 fd=3 lr=3` |
| `atlas-rings-fog-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-sealocal-8192-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-sealocal-load-a-rerun-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-seed-sims-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-seed2-bake-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-seed2-p3p4-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-stream-reader-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-tile-pager-1126` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-water-window-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |
| `atlas-window-restore-1127` | `p1=2 loadA=4 rings=2 rebase=13 fd=2 lr=1` | `p1=5 loadA=5 rings=7 rebase=30 fd=3 lr=3` |

## Queues with no value pinned

11 queue files require the start line with `\d+` in every field. Their values need no repin, but their rule
ends `{8}$` and so fails on a build with the commit stamp:

`atlas-lazyslide-pond-1204`, `atlas-lazyslide-pond-rerun1-1204`, `atlas-p0-caw-1126-m1126c`, `atlas-p0-caw-1126`, `atlas-p0-load-1126-m1126c`, `atlas-p0-load-1126`, `atlas-p0-load-rerun1-1127`, `atlas-p0-load-rerun2-1127`, `atlas-p0-load-rerun3-1127`, `atlas-pan-stall-1128`, `atlas-pan-stutter-1128`
