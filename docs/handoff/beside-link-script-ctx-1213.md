# The script context is left out of `ClBesideLink` on every load (2026-12-13)

Branch `bugfix/beside-link-script-ctx-1213`, from `merge/integration-1212e` (bfdae93f4). Answers I-1213-bs5, whose row is on `bugfix/beside-skip-ea-1213` (9e3159f47).
**Not compiled, not tested yet**: a game chain was running. Do not fold before "Left" 1 and 2 are green.

## The flaw is real
- [verified, source] `ClLayerPre` gives the script context the private vtable `g_clCtxVt` when the load is sliced or `PageInCost` is on, and `ClLayerTeardown` puts EA's back. The create site (`ClBesideSkip`, `ClBesideLink`) runs in between, so the compare with `CL_CTX_VT` misses the context.
- [verified, capstone on 1.69.47] The script context has a second row vector at the place `ClBesideLink` reads: +0x28 / +0x2C, 0x18 bytes a row, u64 object id first, then the class name string (append 0x950890 = Steam 0x9501B0). The name's begin pointer stands where a parent id would, so the row passes every other test.
- [verified, capstone on 1.69.47] The drain 0x950240 (Steam 0x94FB60, all 97 instructions equal in `docs/data/ea169-clouded-addr-map-1208.csv`) walks these rows, skips a gone object and one whose script is bound (+0x20), and else asks the host (+0xE4) for a new script of that class.
- So the effect is: an object on the lot with no transform parent and no bound script gets a new script without its saved state. Read in code, not seen in a game run. Rows with a saved script index are in another vector (+0x18) and were never touched.

## Every place that swaps or compares the vtable
| Place | Sees the private one? |
|---|---|
| `ClLayerPre`, the swap and its own guard | no, the set is new; stays a compare with EA's vtable only |
| `ClLayerTeardown` | puts EA's back |
| `ClScriptCtx` from `ClLayerPre` and from the re-cloud writer | no, the set is new |
| `ClScriptCtx` from `ClWhy` | no, our own page-ins leave at reason 1 (world loaded) before it |
| `ClBesideLink` | yes: the flaw |

## Done
- One test `ClIsScriptCtx` (EA's vtable or `g_clCtxVt`), used by `ClScriptCtx` and `ClBesideLink`. No change where the private vtable is not in use. Both editions, no new address.
- `clouded-test.h`: a script row of the skipped record stays, under EA's vtable and under the private one, while the transform row next to it is linked.
- Three mutants named `beside link: the script context...`. The one about the private vtable is the old code, so its kill proves the case fails without the fix.

## Left, after the game chains are done (also v035-ready-rerun4)
From this worktree:
1. `cmd //c "native\ts3native\build.cmd"` (compile and full native selftest, no mutant).
2. `node tools/selftest/rhcloud/native-mutate.ts --grep "beside link"` (5 mutants, about 25 s each; all must be killed). Any unknown flag, also `--help`, starts all mutants.
3. `git status` (no leftover), write the result here and in docs/51 V-1213-bsl2, push, then fold into `merge/integration-1212e`. `bugfix/beside-skip-ea-1213` changes the same two files near these lines.
