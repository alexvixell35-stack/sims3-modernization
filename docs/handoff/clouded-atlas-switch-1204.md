# Atlas switch-over to the Modernization clouded core (after the 12-10 Atlas release)

2026-12-04. Do NOT start before the Atlas 12-10 sliding release ships. Until then Atlas `born.inl`, `pagedlots.cpp`,
`loadera.inl`, `Born.cs` and `PagedLots.cs` stay unchanged.

Core in Modernization: `native/ts3native/clouded.cpp` (`[Clouded] Born`, default off) exports `ts3native_clouded`
`{ version, abi = 1, enabled, RegisterPageSource, RegisterPolicy, PageIn, calls, skipped, pagedIn, pageFail, refills,
manifestsWritten, manifestsRead, faults }` (all LONG / cdecl fn pointers, 32-bit). `PageIn(lo, hi)` is sim-thread only.

Atlas steps (one PR on boundless-atlas, rebased on main):
1. Native gate: next to `oop.cpp:313-315` (`GetProcAddress(ts3native, "ts3native_caps")`), read `ts3native_clouded`.
   Present, `abi == 1`, `enabled != 0`: `BornInit` does not write slot `0x0106528C` and logs one line
   (`atlas:born stands down: Modernization clouded core owns the lot load slot`). Absent or `enabled == 0`: today's
   behaviour, unchanged. Both swapping the slot cannot happen: each checks the slot still holds `0x00C70320` first.
2. Managed: `Born.cs` binds `Ts3Fixes.CloudedCore.kApiVersion >= 2` by reflection once per world load; when the native
   core is on, Atlas calls `CloudedCore.Decide` / `RectDist` / `ReloadPlan` instead of its own copies and leaves page-ins
   of born lots to ts3fixes `cloudedborn`. `LotFootprint.RectDist` forwards to `CloudedCore.RectDist`.
3. Atlas page sources (page files, OOP store, tile pages) register through `RegisterPageSource` once Abi 2 defines the
   call shape (Abi 1 stores the pointer and never calls it).
4. Differences to check in the PR: the core keys manifests by game guid + clock ticks under `lw\clouded\` (not
   `lw\<save key>\`), refills from the current world file when it changed (Atlas refuses), allows residential rows
   flagged vacant (flag 2), and has no loader A yet (P3). Atlas manifests under `lw\<save key>\<world>\born.*.txt` stay
   readable by Atlas; a one-time importer is a follow-up only if a tester has Atlas born saves (none known).
5. Delete `born.inl` from Atlas only after the first Modernization release that ships the export (docs/370 §3).
6. Atlas self-tests pass; commit author noreply; last line "Assisted with AI".
