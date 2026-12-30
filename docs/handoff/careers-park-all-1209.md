# Handoff: careers park-all, native caller identification (2026-12-09)

Branch `feature/careers-park-all-1209` (on `merge/clouded-cost-1208n` @736211c29), pushed to dev. Nothing run in game. Design and
state: docs/370 §159, §159.1 (pre-init leave of a parked career by a mod), §159.2 (every override hooked at load); ledger
docs/51 §732-734, §736. Queue `tools/harness/queues/careers-park-all-rerun-1209.json` (4 jobs, dry-run preflight ok), package
`game-copy/ts3fixes.package.careers-park-all-1209-ovr` (builds.json `ts3fixes.package.careers-park-all-1209-ovr`).

## Done on this branch
- §159 park-all careers, occupation gate, owner record, active-career pin (every config), `RhRecloudGate`.
- §159.1 outermost leave decision (`RhLjEnter`, `CloudedRhGateCore.LeaveNow`), deferred calls (`RhLjStep`, `DeferStep`), relocation
  setter hold-back (`BlockReloc`). Fixes the sv-l1 1208n loss (NRaas Overwatch `Corrections.FixCareer` at delayed load).
- §159.2 load scan of every override of the gated virtual entries in every script assembly, pool slots
  (`CloudedRhGateSlots.cs`, generated), fail closed on an unhooked EA override, partial ceiling for mods.
- Tests: `tools/selftest/rhhousehold` (RhGateTest + run.ts): gate 3456 combos, leave 160 combos, overrides fake tree; core
  mutants 38/38, game mutants 58/58.

## Built since: native caller identification (docs/370 §159.3, ledger §737; part 2 of this handoff, done 2026-12-09)

The text below is the original plan; what was built differs: TS3's Mono has no JIT, so the walk is the interpreter's
MonoInvocation chain (as modtime.cpp), not a jit-info lookup. EA 1.69 answers -2 (managed fallback).

## Plan as handed off: native caller identification (asked 2026-12-09)
Today `RhLjModCaller` reads the managed `System.Diagnostics.StackTrace` (first frame outside Ts3Fixes and the EA
`LeaveJob` / `LeaveJobNow` chain, its assembly name through `CloudedRhGateCore.FrameKind`). It runs only on the rare path (a
parked, unbound career asked to leave with `kJobBecameInvalid`). The request: identify the calling assembly natively, keep the
managed stack as fallback, log which one decided.

What the native side needs (none of it exists in ts3native today; `grep jit_info|stack_walk` in native/ts3native finds nothing):
1. Static RE on TS3W.exe 1.67 (Steam) and 1.69 (EA): the embedded Mono's `mono_jit_info_table_find(domain, ip)` and the
   MonoJitInfo -> MonoMethod -> MonoClass -> MonoImage name path (field offsets of this Mono build), or the `mono_stack_walk`
   equivalent. Record addresses for both editions (EA parity mapping), ledger entries for every offset.
2. A new icall next to the `CloudedNative` ones (clouded.cpp, registered only when `[Clouded] Born=1` went live: wrap it in
   `CloudedIc` with the `CbLive()` guard, tools/selftest/cloudednativeguard): walk the EBP chain from the icall frame, skip frames
   whose image is Ts3Fixes or whose method is `LeaveJob` / `LeaveJobNow`, return the image name of the first other frame
   (or "" when unknown). Bump `CL_IC_VERSION` and the asi version; native selftest cases for the frame filter (synthetic frames).
3. Managed: `RhLjModCaller` asks native first when the IC version has it, falls back to `StackTrace`, and the
   `rhleave deferred ... by <who>` line adds `via native|managed`.
Effort: static RE ~1-2 h (two editions), native + managed + tests ~1 h, one asi build; then one correctness job (the sv-l1
rerun already in the queue shows `by Corrections.FixCareer via ...`).

Why not now: the managed check is correct for the known case [inferred I-736-5: Mono's StackTrace reports the swapped
bodies under the hook class, which we skip], and the native part is RE on two editions plus an asi rebuild; the lane passed its
context budget. Run the queue first: if `by` names the right frame in the sv-l1 reruns, the native path is a robustness gain only.

## Next steps
1. Run `careers-park-all-rerun-1209.json` after the clouded-cost-1208 chain (correctness; 4 jobs).
2. Read `rhleave deferred ... by` and `rhleave hooks ... pool-full=0 failed=0` in the results.
3. Read `by=native` on the sv-l1 lines; EA: verify the §737 offsets on the EA laptop, then lift the -2 guard.
