# Save-load deferral undone by EA's placeholders (2026-12-14)

Branch `bugfix/saveload-defer-1214` from `merge/savemark-1214` 43f4851d4. Job `sv-mbx-smoke`, EA 1.69, set savemark-1214b-ea169.

- Save and mark worked: `defer-list-written lots=11 ... nhd=386f9ff107a1728f` (the run of 12-13 had nhd=0 and `defer list dropped`), then
  `defer-match yes ... deferred=11` and `hold lots 11 objects 115` at the load [verified, ts3native.log].
- EA's world start then ran `Lot.EnsureLotObjects` on the empty deferred lots and made a mailbox and a trash can. The create
  detector (`CloudedCreate.cs`, `CdPageOne`) took them for a foreign object: 11 of 11 lots paged in, `why=clouded-create`
  [verified]. `household deferred 0 of 0` follows. The EA run `sv-saveload-ea` of 12-12 has the same counts (0 of 0, 11).
- `CdPageOne` runs before the pause check, so an earlier pause in the repro does not help.
- Fix: a deferred lot with no household that holds only EA's placeholders (and ponds) is not paged in by the detector.
  `CbClearEnsure` removes them before the real page-in, as before. Any other object still pages the lot in.
- Review: the skip also needs a known active household and that no other object was created there by somebody else (`sCdForeign`: a mailbox
  from a household, a mod or an unknown creator pages the lot in as before). When the lot loads later, `CbClearEnsure` destroys the
  placeholders before the page-in and waits while one is still listed, so only the stored pair is left; the same path gave `objects=2
  vanilla=2 census=equal` on all 11 lots of sv-mbx-smoke [verified, log]. A placeholder the player moved is replaced by the stored one
  [verified in the source, not run]. Full text: docs/370 §235.
- Same code on Steam (managed, shared) [inferred for Steam, no Steam log read] and on `feature/chain-lots-1214` (same line).

Open: the fix has not run in the game. All 11 lots of this save hold 2 objects only, so the job does not test a furnished home.
Placeholders now stay on the lot for minutes instead of one frame: save 2 and the `pairs` steps of the smoke check that.

## State 2026-12-14, 09:00
Built for EA 1.69 at a94d2b842 and registered as `ts3fixes.package.savedefer-1214-ea169`; refs check 0 unresolved. The marker lines of
`CloudedCreateCore.cs` came after the build (comments only). **Not run yet: any self-test, any mutant, the gate, the dry run, the game.**

Next, in this order, heavy steps through the capped script and only when no other compile runs:
1. `node tools/selftest/cloudinggates/run.ts` (tests and every mutant, needs more than 5 min), then cloudedindex, cloudedspawngate, modguard,
   cloudedcensus, cloudedpreload, savekept, saveguard, cloudedsaveloadgroups.
2. `node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedCreateCore.cs --check "node tools/selftest/cloudinggates/run.ts --quick"`
   (writes the record). `tools/selftest/cloudinggates/run.ts` changed too: see if the gate wants a record for it.
3. Gate: a `bugfix/` branch is a lane, so a stamp with the TIMING checks deferred is enough (`gate-check.ts` header, check 1) and no quiet
   machine is needed. `node tools/selftest-all.ts --carry` (the base 43f4851d4 has a full green stamp with TIMING), then
   `node tools/harness/gate-check.ts --branch bugfix/saveload-defer-1214 --base 43f4851d4`. Commit everything first: the stamp is per commit.
4. `queue.ts save-savedefer-1214-ea.json --dry-run`, then chain `save2-1214` when no game job runs. The queue stops on a smoke FAIL.
