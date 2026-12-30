# Fold 1221: core files without mutants (follow-up)

Counted at 92eb268277 against dev/master with the rule of checkMutation in gate-check.ts: 92 files (57 Core.cs, 35 tools). Mutant runs were waived for this fold (Rodney 2026-12-22, relayed by the coordinator), so this is open work.

## Rules for the writers
- Touch only the files of your group. Add 3 to 8 markers per file, on lines the fold changed. The `from` text must be in the code exactly; the marker must be valid JSON.
- No behaviour changes. Run the covering selftest after adding markers: some selftests search the source for anchors.
- Write the exact check command per file in the handoff; the default check is not reliable for .cs files.
- A mutant must be killed by an assertion, not by a compile error or a timeout. If one survives, extend the selftest.
- The merger runs the records at the fold.

## Files that have markers but no valid record
- CloudedCore (wrong check, 0 of 32 killed), profile-world (1 survivor), audit/env, audit/pins, cycle, repro (default check runs nothing): the checks to try are in the leg 13 section of clouding-fold-1221.md.
- lot-check, queue (markers fixed in a3d5c24b2b, not run), CloudedCreateCore, CloudedReentryCore, RecloudCore (not run).
- Every other marked file whose blob or selftest inputs changed by the leg 14 merges: the mutation row of the gate lists them.
- DesimRefsCore marker "household list item removed": its `from` is not found in the CRLF working copy, but is found in the committed LF text.

## List (path, changed lines, state, selftest)
```
# A farsimshells (8)
mods/ts3fixes/src/BoatTripCore.cs | +41/-0 | new | farsimshells, householdexempt
mods/ts3fixes/src/CatchupTimedCore.cs | +18/-0 | new | farsimshells
mods/ts3fixes/src/CloudedHolderCheckCore.cs | +21/-0 | new | farsimshells, householdexempt
mods/ts3fixes/src/CloudedSpawnerSweepCore.cs | +31/-0 | new | farsimshells
mods/ts3fixes/src/CloudedTimePortalCore.cs | +22/-0 | new | farsimshells
mods/ts3fixes/src/FarSimCorrectCore.cs | +45/-0 | new | farsimshells, householdexempt
mods/ts3fixes/src/FieldTripAdultCore.cs | +42/-0 | new | farsimshells
mods/ts3fixes/src/UnseenVisitTripCore.cs | +37/-0 | new | farsimshells, householdexempt
# B cloudedcensusflags (+epcensus, cloudedhouseboats) (7)
mods/ts3fixes/src/CloudedAlarmParkCore.cs | +38/-0 | new | cloudedcensus, cloudedcensusflags
mods/ts3fixes/src/CloudedCensusCore.cs | +53/-0 | new | cloudedcensus, cloudedcensusflags
mods/ts3fixes/src/CloudedEpCensusCore.cs | +190/-0 | new | cloudedcensus, epcensus
mods/ts3fixes/src/CloudedGenericCore.cs | +60/-0 | new | cloudedcensus, cloudedcensusflags, householdexempt
mods/ts3fixes/src/CloudedSpecialCore.cs | +118/-0 | new | cloudedcensus, cloudedcensusflags, namedwarphold
mods/ts3fixes/src/CloudedTombCore.cs | +13/-0 | new | cloudedcensusflags
mods/ts3fixes/src/CloudedHouseboatsCore.cs | +108/-2 | modified | cloudedcensus, cloudedhouseboats, csldeferredcatchup, householdexempt
# C household / RabbitHole (householdexempt, cloudedhousehold, cloudedmasterpush, cloudedmodplaced, cloudedcarry, rh*) (9)
mods/ts3fixes/src/CloudedHomesCore.cs | +71/-0 | new | householdexempt
mods/ts3fixes/src/CloudedHouseholdCore.cs | +100/-0 | new | cloudedhousehold, householdexempt, recloudtrigger
mods/ts3fixes/src/CloudedMasterPushCore.cs | +83/-0 | new | cloudedmasterpush, householdexempt
mods/ts3fixes/src/CloudedModPlacedCore.cs | +63/-0 | new | cloudedmodplaced, householdexempt
mods/ts3fixes/src/PlayerScopeCore.cs | +20/-0 | new | householdexempt, npcstallend, rhlive, unloaddesim
mods/ts3fixes/src/CloudedCarryCore.cs | +140/-0 | new | cloudedcarry, householdexempt, namedwarphold
mods/ts3fixes/src/CloudedRhGateCore.cs | +176/-0 | new | householdexempt, rhhousehold
mods/ts3fixes/src/CloudedRhLiveCore.cs | +2/-0 | modified | careerssettle, householdexempt, keepidentity, recloud
mods/ts3fixes/src/CloudedRhQueryCore.cs | +25/-1 | modified | rhquery
# D clouding, one selftest each (10)
mods/ts3fixes/src/CloudedArriveCore.cs | +43/-0 | new | cloudedarrive, farsimsearch
mods/ts3fixes/src/CloudedCareersSettleCore.cs | +51/-0 | new | careerssettle
mods/ts3fixes/src/CloudedFestivalCore.cs | +94/-0 | new | festivalcloud
mods/ts3fixes/src/CloudedLotJournalCore.cs | +98/-0 | new | cloudedlotjournal
mods/ts3fixes/src/CloudedPlayPickCore.cs | +42/-0 | new | playpick
mods/ts3fixes/src/CloudedPreloadCore.cs | +95/-0 | new | cloudedpreload, recloudtrigger
mods/ts3fixes/src/CloudedSaveLoadCore.cs | +68/-0 | new | cloudedsaveloadgroups
mods/ts3fixes/src/CloudedSpawnGateCore.cs | +116/-0 | new | bornensure, cloudedcache, cloudedspawngate, cloudinggates
mods/ts3fixes/src/CloudedVenuesCore.cs | +49/-0 | new | cloudinggates, householdexempt
mods/ts3fixes/src/VenueGateCore.cs | +117/-0 | new | cloudedsliced, frozenpageout, householdexempt, venuegate
# E far world (farobj, farhold, farfire, farcareer, ...) (11)
mods/ts3fixes/src/FarCareerCore.cs | +203/-0 | new | farcareer, farrhl1
mods/ts3fixes/src/FarCareerL1Core.cs | +100/-0 | new | farrhl1
mods/ts3fixes/src/FarFo6OracleCore.cs | +44/-0 | new | fo6oracle
mods/ts3fixes/src/FarSeedCore.cs | +28/-0 | new | farfire, farobj, farsim, fo6oracle
mods/ts3fixes/src/FarTrafficCore.cs | +34/-0 | new | farobj, fo6oracle
mods/ts3fixes/src/FarWorldLotCore.cs | +26/-0 | new | farobj, fo6oracle
mods/ts3fixes/src/FarHoldCore.cs | +30/-6 | modified | farfire, farhold, farholdsim, farhub
mods/ts3fixes/src/FarHoldSimCore.cs | +84/-0 | new | farholdsim
mods/ts3fixes/src/FarInstCore.cs | +59/-0 | new | farinst
mods/ts3fixes/src/FarSidecarCore.cs | +213/-0 | new | farsidecar
mods/ts3fixes/src/FarSurfaceCore.cs | +149/-0 | new | farsurface
# F far-sim and misc, one selftest each (12)
mods/ts3fixes/src/FarSimLiveCore.cs | +67/-0 | new | farsimlive
mods/ts3fixes/src/FarSimNraasCore.cs | +53/-0 | new | farsimnraas
mods/ts3fixes/src/FarSimParkCore.cs | +188/-0 | new | farsimpark, householdexempt
mods/ts3fixes/src/FarSimVisitCore.cs | +85/-0 | new | farsimvisit
mods/ts3fixes/src/GenericCatchUpCore.cs | +186/-0 | new | genericcatchup
mods/ts3fixes/src/HbSailCore.cs | +225/-0 | new | hbsail, householdexempt
mods/ts3fixes/src/InstProbeCore.cs | +4/-1 | modified | instprobe
mods/ts3fixes/src/ModGuardCore.cs | +132/-0 | new | frozenpageout, modguard
mods/ts3fixes/src/NpcStallEndCore.cs | +24/-5 | modified | npcstallend
mods/ts3fixes/src/NraasCompatCore.cs | +29/-0 | new | householdexempt, nraascompat
mods/ts3fixes/src/CompatResolveCore.cs | +15/-2 | modified | compatresolve, nraascompat
mods/ts3fixes/src/DirectSaveCore.cs | +110/-0 | new | directsave
# G tools/*.ts, own self-check (16)
tools/apply-tuning-gate.ts | +256/-0 | new | own self-check flag
tools/carry-records.ts | +183/-0 | new | own self-check flag
tools/clouded-holders-matrix.ts | +31/-9 | modified | own self-check flag
tools/clouded-mutation-census.ts | +197/-0 | new | own self-check flag
tools/clouded-static-coverage.ts | +552/-0 | new | own self-check flag
tools/clouded-world-scan.ts | +23/-5 | modified | own self-check flag
tools/export-plugins.ts | +1/-1 | modified | own self-check flag
tools/imposter-count.ts | +16/-5 | modified | own self-check flag
tools/jit-cloudwarm.ts | +234/-0 | new | own self-check flag
tools/managed-callgraph.ts | +2/-0 | modified | own self-check flag, autshadow, savedlanding
tools/mutate-clouding-native.ts | +42/-0 | new | none
tools/mutate-clouding.ts | +119/-0 | new | own self-check flag, farsimshells
tools/native-reentry-audit.ts | +267/-0 | new | own self-check flag
tools/pr-preflight.ts | +22/-1 | modified | own self-check flag
tools/save-objs.ts | +210/-0 | new | own self-check flag
tools/ts3a-raw-addr-check.ts | +95/-0 | new | own self-check flag
# H tools/harness/*.ts, own self-check (19)
tools/harness/agent-pin.ts | +138/-0 | new | own self-check flag
tools/harness/build-agent.ts | +1/-1 | modified | none
tools/harness/clouded-objdiff.ts | +22/-0 | modified | own self-check flag, recloud
tools/harness/game-alive.ts | +2/-2 | modified | own self-check flag
tools/harness/hold.ts | +32/-0 | modified | own self-check flag, alarmcarryshell, autlive, bornensure, camsafe
tools/harness/known-script-errors.ts | +11/-0 | modified | own self-check flag
tools/harness/log-sinks.ts | +1/-1 | modified | own self-check flag
tools/harness/lottype-pair.ts | +99/-0 | new | own self-check flag
tools/harness/mem-at-load.ts | +5/-0 | modified | own self-check flag
tools/harness/meteor-target-core.ts | +21/-0 | new | own self-check flag
tools/harness/queue-rewind.ts | +51/-7 | modified | own self-check flag
tools/harness/recloud-all.ts | +1/-1 | modified | own self-check flag
tools/harness/rewind-refusals.ts | +7/-1 | modified | own self-check flag
tools/harness/save-hash.ts | +77/-0 | new | own self-check flag
tools/harness/sweep-hhaway.ts | +85/-0 | new | own self-check flag
tools/harness/sweep-venues.ts | +76/-0 | new | own self-check flag
tools/harness/tiers.ts | +36/-0 | new | own self-check flag, reprostep, unseenfb
tools/harness/triage-pack.ts | +208/-0 | new | own self-check flag
tools/harness/world-coverage.ts | +20/-9 | modified | own self-check flag
```
