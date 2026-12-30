# Handoff: twin takes the slot of a live object (bugfix/twin-slot-overwrite-1213, 2026-12-13, second agent stopped at its context cap)

State: code, detection, queue rules, tests and docs are written. NOT gated, NOT folded, no comment on PR #3. Nothing was run in the game. Base: dev `merge/integration-1212e` at 7d3a8240c, which had not moved at the last fetch (13:05 PHT).
What it does and the static review: docs/370 §220.5c, §220.5d; claims: docs/51 §853 (number reserved with `tools/registry.ts`).

## Done
- Review of `ClTwinLinkDrop`: no fault found, native code unchanged since 5391f90a6.
- `CloudedTwinSlot.cs` with its calls, logged throws in `CbPageInMovieSetPaired`, `NEVER_LOG` rules and `slotReportLine` in `queue.ts`.
- `node tools/selftest/cloudedtwinslot/run.ts` passes. 12 of 12 mutants were killed, but the file changed after that run (`Sims3.SimIFace.Objects`), so the record is stale.
- `queue.ts --self-check` passes. ts3fixes compiles against the Steam assemblies.

## Open, in this order
1. Native: full build and selftest. From `native\ts3native`: `start /low /b /wait cmd /c .\build.cmd out-tso` (with `.\`: plain `build.cmd` is not found from this shell). A run was started at 13:2x and had no result yet when this was written; it may have been stopped with the agent. The earlier stop at `p5b-test.h:432` is a `TIMING_ASSERT` ("destroys and time lent"): it needs a destroy to fall inside a lent window, so load can cause it [inferred]. If it fails again, read the counters first.
2. Mutants, none of these have run:
   - `node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedTwinSlot.cs --check "node tools/selftest/cloudedtwinslot/run.ts"` (again, see above)
   - `node tools/harness/gate-check.ts --run-mutants tools/harness/queue.ts --check "node tools/harness/queue.ts --self-check"` (28 + 5 markers; through `cmd /c start` the quotes are lost, so call it from bash)
   - `node tools/selftest/rhcloud/native-mutate.ts --grep "twin link"` (4 native mutants, needs MSVC)
3. Steam compile: `TS3_REF_DIR=<main checkout>/game-copy/assemblies node tools/setup/build-fixes.ts --tag twin-slot-overwrite-1213` (this worktree has no game-copy junction). Then register the asi and the package in `docs/data/builds.json`.
4. `node tools/selftest-all.ts --changed`, low priority; `cloudedcensus`, `saveguard`, `cloudedsliced` and `householdexempt` read the changed files.
5. Merge the tip of dev `merge/integration-1212e`, lane gate without waiver, then fold and the comment on PR #3: the fix, the new lines, the sha, `ClBesideLink` can hand a row to an object whose slot is already taken [inferred], and the EA address 0x108F87C comes from the unmerged `bugfix/beside-skip-ea-1213` and needs its compile.

## Not checked
- `ClLayerPost` runs EA's transform fix-up `0xAB5130` over the whole lot on a keep page-in. V-660-41: not idempotent on live root objects for layers older than 0x12. Whether kept objects can move is open.
