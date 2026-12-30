# Handoff: mod off when ts3native.asi is missing or does not match (2026-12-25)

Branch `feature/asi-missing-mod-off-1225`, from 5225427845 (follow-up fold). Not for v0.3.7.
State: code written, NOT compiled, NOT tested, not registered, no gate. Stopped at the context cap.

## Decision (Rodney 2026-12-25)
ASI not installed correctly: warn at the start of the load, turn off everything about the mod, so a save cannot be refused for ever for lack of a safety copy.

## Built
- `mods/ts3fixes/src/NativeGate.cs`: decision (ready / not ready yet / missing / wrong version), log line, notice.
- `Instantiator.cs`: the gate is the first thing in the static constructor. Off = no `Fixes.Apply`, no event subscriptions except the notice. Nothing is applied before it, so nothing has to be undone or was taken out of the world.
- `native/ts3native/unseen.cpp`: viewer channel code 40 (lo 0 = present, lo = `TS3N_PAIR` = matching). Same code for EA and Steam.

Detection [verified by reading]: the ASI installs in DllMain before the exe entry point; the `Route_GetOption` detour is installed for every build (EA and retail rows exist). Without it the game answers false. So absent, not loaded, unsupported exe, refused detour and an ASI older than this change all answer false = missing. A wrong pair number = wrong version. A probe that throws = not ready, mod stays on.
[inferred] the probe is safe at static-constructor time (`sYieldProbe` is already constructed there today); needs the smoke.
Pair number is a hand-bumped contract (1), not the build string: package and ASI are built and pinned separately. Bump both on every release or a mismatch goes unnoticed.

Player sees: one game notification at the first world load of the session (first point where one can be shown): `NativeGateCore.kNotice`.
Log line: `native gate: ...` in `Fixes.AppliedLog()`. Not checked whether that list reaches a file without the ASI (other diag output goes through ts3native).

## Question 4: ASI loaded, `cloudedborn` off
Yes, a save can be refused at every save (follow-up-fold-step2-1225.md step 11; verified by reading, reachability inferred): no copy can exist (`CbLive()` false, `CnCopy` returns 11), and a never-played NPC classed busy/kept is refused each time.
Proposal, not built: when `CnCopy` returns 11 (a copy can never exist), take the same path as for a Sim that cannot be warned about a copy (warn once, then write) instead of refusing; or make the copy call independent of `Born`. Read `DsShortSave` before choosing.

## Question 5: docs promise, and existing saves with the mod off
- No sentence found promising the package works without the ASI (searched README.md, mods/ts3fixes/README.md, docs outside archive). But mods/ts3fixes/README.md describes per-switch behaviour without ts3native ("every Sim counts as seen" and similar) and docs/04 line 301 too: now stale, update before merge. README.md:9 promises saves load without the mods.
- Lots: with `kCloudedSaveComplete` = true (default) every out lot pages in before the write, so the save holds it as vanilla does (CloudedSaveAll.cs:13-18). Exception: carried lots (docs/1001, `CarryPick`) stay out; not traced whether their rows are complete in the .sims3.
- Unloaded Sims: a normal save already contains them. `kUnloadDesimFarSave` = true only stops the pre-save flush from rebuilding far takes on their clouded lots; `DsBeforeSave` then rebuilds them beside their homes during the save (`UD.SaveMake`, DesimSave.cs:1070-1139; verified by reading), travel saves included. So loading such a save with the mod off does not depend on `UdReinstate`. Accepted exception: in the rare case that a Sim cannot be rebuilt, after the existing retries and warning, the save can go ahead without that Sim; household Sims keep their fallbacks. `kDirectSimSave` (default false) saves armed NPCs as EA alarms instead; not traced with the mod off.
- Also unchecked: AlwaysPersisted alarms in an existing save with ts3fixes callbacks still fire with the mod off; none checked for reaching a native call (without the ASI an unregistered icall crashes).

## Question 6: is every clouded lot completed on save?
- Lots: yes by default. `kCloudedSaveComplete` = true, `kCloudedSavePageInFirst` = true (Instantiator.cs:1106-1107). Game saves page in, then re-cloud; travel saves page in at once. Carried lots excepted. `cloudedborn` default not rechecked. The CloudedSaveAll.cs:13 comment still says "default off" (stale).
- Unloaded Sims: yes by default. `DsBeforeSave` rebuilds them during the save (DesimSave.cs:1070-1139), apart from the accepted exception above.

## Side effect to check
Any queue or setup that runs this package with no ASI or an older ASI now runs mod-off. Queues must pin the ASI and package from the same build.

## Left
1. `tools/selftest/nativegate/` (run.ts + NativeGateTest.cs, pattern tools/selftest/savecomplete): `Decide` for true/true = ready, true/false = wrong version, false = missing, throws = not ready; `Off` for each; `kPair` = `TS3N_PAIR` parsed from unseen.cpp; gate call precedes `Fixes.Apply` in Instantiator.cs.
2. Smoke queue, ASI removed (do not run): load a test save with the package only; require `native gate: ts3native gave no answer` (first find how that line is read back), no `save-guard` lines, a save succeeds, `scriptErrorsMax: 0`; regexCases; `gateBranch`. Dry run.
3. When the machine is free (`node tools/harness/track.ts status`, `node tools/harness/chain.ts status`, no selftest/gate processes):
   - `native/ts3native/build.cmd <out>` and the native selftest
   - managed build for Steam and EA
   - `node tools/selftest-all.ts`
   - register `ts3native.asi-missing-mod-off-1225` and the package in docs/data/builds.json
   - `node <main checkout>/tools/harness/gate-check.ts --branch feature/asi-missing-mod-off-1225`
4. PLAN.md row, fix ledger, a docs page with static review and pre-mortem.

No process of this agent is running. Fix reaches: needs fold.
