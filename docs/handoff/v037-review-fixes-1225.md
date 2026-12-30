# v0.3.7 review fixes (2026-12-25), stopped at the context cap

Done: age-up-abort.json and deadrefs-ageup.json require the new counters (from 8427249d54); CHANGELOG and release notes say a partial build now fails one creation.

Open:
1. BLOCKS THE GATE: waitinglocals fails on AgeUpOutfitHook::SwapHook_v036 local IEnumerator. No allow line added: SwapOrig (FinishOutfitSwap) can sleep
   (GetOutfit > BuildPregnantOutfit > OutfitUtils.SetOutfit > Simulator.Sleep, static callgraph). The enumerator's live range (the foreach) has no sleeping call;
   waiting-hook-sleep.ts says "no", hash 9c6a7ae0f8, same as the existing SwapHook() allow line. Unchecked: whether the save writes a dead local slot.
   Needs TS3_REF_DIR = main checkout game-copy/assemblies.
2. DONE (2026-12-25): both jobs now use run.profile (repros.json / job fixesRequire is judged by profile-world.ts only, not repro.ts). Was: v037-ageupabort-steam (v037-steam-plain-smoke-1225.json) and v037-ageupabort-ea (v037-ea-1224.json) require no counters; they use run.repro, not run.profile.
   Wanted: ageupabort_caught>=1,ageupabort_ran>=1,ageupabort_cleared_npc>=1.
3. AgeTransitionWhileUninstantiated caller research (AgeUpAbort.cs deferred-flag clear): not started.
