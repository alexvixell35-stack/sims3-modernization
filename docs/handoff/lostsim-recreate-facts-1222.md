# lostsim-recreate-1222: open facts settled, decisions, handoff

2026-12-22, static, nothing built or run. Belongs to `lostsim-recreate-1222.md` and wins over it where they differ. [V] = read in EA's code, [I] = inferred.

Folded into the design and docs/51 (I-LR-1 to 6).

## Decisions by Rodney
1. No valid outfit left: recreate with changed clothes and, if needed, a changed face, with a message to the player.
2. Job data unreadable: recreate with no job and let the save go on, household Sims included. Career and level are kept if they still read. The same message says the job was lost. The safety copy holds the old state.
3. (2026-12-23) No usable own outfit and no clean donor: "Pick a random cas non cc outfit then that is appropriate for the age and gender of the sim." Built: `DsHumanStock` (PetStock.cs) picks a seeded random full body or top and bottom, plus shoes, from the random wardrobe (`PartSearch`, CC parts skipped), own face, skin and hair kept where an own outfit reads (CC parts off); else EA's defaults (`AddMissingParts`, randomize false). No yielding maker is used. A donor with a CC part only outside Everyday gives its clean categories. [I]: random-wardrobe and hidden/hat bits sit in `CASPart.CategoryFlags`; no step here yields.

## a. Failed build
- On an engine create failure `CreateFromKeyAndData` makes a FailureObject at the same spot; `Instantiate` drops it without destroying it [V, GlobalFunctions.cs 314-343]. That a throw in `Init` ends that way: docs/200 section 8.2 [I-LR-1].
- Ours = not in the list taken before the build, within 1 m of our spot, and `mErrorText` starts with "Missing object resource instance Game". All three, then `Destroy()`. Never touch an older one.
- `OnCreation` links the body early (`SetSimDescription`, Sim.cs 56396) [V]: a later throw leaves a dead link. Clear it before each try.

## b. PostLoadFixUp
- No direct caller. `Initializers` calls by name from XML lists [V mechanism; XML entry not read, I-LR-2]. `DoInit` swallows every exception [V], so the load goes on.
- A throw in `Fixup` disposes the record [V, SimDescription.cs 3125]. `Dispose` runs the celebrity manager and `LeaveAllJobs` before it leaves the household [V, 3962]. A throw there ends the pass: later households get no `Fixup`, their `mIsValidDescription` (not saved) stays false, relationship cleanup is skipped [V].
- If `Dispose` ends but the record stays in the member list, the loop never ends [V].
- Unguarded reads that can throw: bad entries in traits, skills, occult, object relationships; job or school data; visa, celebrity, life events, chips, role, outfit table, inventory of a linked body [V unguarded; real-life damage open]. Null managers are refilled.
- So refusing the save (design section 5) is right.

## c. Setters
Public fields: all managers, `Pregnancy`, `OpportunityHistory`, `ReadBookDataList`, `TravelBuffs`, `AssignedRole`, stats, `Singing` [V, SimDescription.cs 664-793]. Private or protected: `mDefaultOutfitKey`; `SimDescriptionCore` `mTraitManager`, `mOutfits`, `mMaternityOutfits`, `mGenealogy`; `CareerManager` `mJob`, `mSchool`, `mRetiredCareer` [V]. Pattern: static readonly `FieldInfo` with `kInstAll`, null-checked (AgeUpAbort.cs 21-24), on the declaring class.

## d. Completeness test (only for a body just built)
1. `Instantiate` returned without a throw, not null, and is `d.CreatedSim`; `CreatedSim` was null before the call. Main test. `DsBuild` drops this return value today.
2. Object valid, not `HasBeenDestroyed`, `sim.SimDescription` is `d`.
3. Not null: `MoodManager`, `BuffManager`, `Autonomy`, `Motives`, `InteractionQueue`, `IdleManager`, `ThoughtBalloonManager`, `SocialComponent`, `SimCommodityInteractionMap`, `LookAtManager` (last in `OnCreation`), `SimRoutingComponent`, `InventoryComp`. Set for every Sim without a test of kind [V, Sim.cs 51921, 52933].
4. `d.Household` not null and holds `d`; `SkillManager`, `TraitManager`, `CareerManager`, `OccultManager` not null.

Not conditions (healthy Sims can miss them): lot, worn outfit, posture, a given motive, health, pet or chip manager, school, job, service, role, wishes, map tags, `mSimUpdateId`, queue content. For older bodies (asleep, in a vehicle, off-lot, loaded) keep `DsHasSim`. Live check per Sim kind: I-LR-3.

## e. Second run
- `Pregnancy.Continue`: hours not reset, but it adds a persisted hourly alarm on the body and each call adds an hour [V, Pregnancy.cs 1818, 1992]. A failed body never disposed = pregnancy at double speed.
- `SetupForInstantiatedSim`: wand and broom only when missing [V]. Werewolf and fairy overwrite their moonrise listener, others their broadcaster: orphans of a failed body [V overwrite, cleanup not read]. Robot gets hidden traits and skill again [I-LR-4].
- Both are safe only after the failed body is cleaned. Whether the engine calls `Dispose` then is unknown [I-LR-5]. Design step 5 must: keep the body, `Dispose()` in its own try, `AlarmManager.OnDispose(body)`, `EventTracker.RemoveSimReferences(body)`, link null.

## f. No job, and school
- Clean way: `Occupation.LeaveJob(false, kDebug)`. It clears coworkers, workers, boss, work alarms, carpool, outfits, career opportunity, listener, anniversary, and the job [V, Career.cs 3663, Occupation.cs 3647]. No retirement data is written. Never `LeaveAllJobs`: it ends school and pension too [V, CareerManager.cs 906].
- On a damaged job it can stop halfway, before the alarms and before the job is cleared [V order]. Then by hand, each part in its own try: workers of every career location, coworkers and boss in other jobs, alarms, carpool, listener, `mJob` null. Check that nothing names the Sim.
- For the build only set `mJob` aside. Do the real leave after the build, on the living body, if the job still throws; no undo from there.
- Remaking a job at a read career and level: path not read [I-LR-6]. Also not read: quit-career history, academic career as the job.
- School is separate (`mSchool`). Child or teen: clean the old one, set null, call `AssignSchool()` (closest elementary or high school). It rightly does nothing for pets, an imaginary friend that is not real, boarding pupils and non-playable dead [V]. False for others = no school in town: EA's own state, log it. A teen can have a job too. Grade is lost: say so.

## docs/51 rows to add
I-LR-1 to I-LR-6 as marked. Tests: live arm with one broken record (1, 5), read the initializer XML (2), log misses per Sim kind (3), read `AddHiddenElement` (4), selftest plus live arm 2 and `DoTransferOfOccupation` (6).
