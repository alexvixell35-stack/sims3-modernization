# Changelog

Player-facing changes per release. Each `## vX.Y.Z` section becomes the GitHub release notes for that tag (`.github/workflows/build.yml`).

## v0.3.6 (2026-12-21, contributor release)

A contributor release on top of v0.3.5. It brings 28 of Dalexlol's pull requests with fixes for bugs in the game itself (moving house, dating, trips, food, pets, careers, Seasons), and many fixes that used to skip your own Sims now work for them too. Lot clouding is in the code and stays off. There is no new speed number; the table in the README is from v0.3.1. **Many of the new fixes have no in-game test yet:** see "Tested" below for which ones do.

### Download

- `ts3native-v0.3.6.zip` (Steam 1.67): `ts3native.asi` and `ts3native.ini`; replace both. The log shows `ts3native 0.36.372-v036rc4`.
- `ts3native-ea169-v0.3.6.zip` (EA app 1.69.47): `ts3native.asi`, `ts3native.ini` and `ts3fixes.package`; replace all three.
- `ts3fixes.package`: replace the v0.3.5 file.
- Same setup as before (Apex Radiance with its RTX Remix bridge recommended).
- **Before you update or remove the mod,** back up `Documents\Electronic Arts\The Sims 3\Saves`.

### Fixed since v0.3.5

- **Moodlet panel (by Dalexlol, PR #1178).** A player reported that the panel could get stuck in v0.3.5. A change to another Sim's moodlets no longer replaces the update of the Sim you have selected (`kBuffGridTick`, `kBuffGridReuse`, both on). Checked in the game with a forced test, in a build before the release candidate.

### Your own Sims

- **More fixes work for your household.** Many fixes that skipped your own Sims now cover them: stairs, ladders and lifts, queues, doors, blocked chores and seats (by Dalexlol and us).
- **Use the toilet before the shower.** A Sim who is sent to shower with a full bladder goes to the toilet first, your own Sims too (`kShowerPeePlan`, `kShowerPeePlanHh`). Checked in the game on Steam with an earlier candidate.
- **Heckled magicians fail and die more often.** A magician who is heckled while doing the Box of Danger trick on their own box now fails the trick more often and dies more often (`kHeckleFailScale`, `kHeckleFailScaleHh`, both OFF in v0.3.6: left out of this release, code stays in). The total chance of dying per heckled trick is about 7 to 8% at low magic skill (was about 1.5%) and about 3% at skill 10 (was about 0.5%). Without heckling nothing changes. It applies to Sims you do not control too. We do not know what the game's designers intended, and we decided to keep it on.
- **Stuck on their own idea.** One of your Sims who is stuck in something they chose to do themselves is let go after 12 Sim hours. Something you ordered is never ended.

### Money, ageing, traits and moving

Many of these new fixes have not had a game test of their own (see Tested). They change results you may notice.

- **Money.** Marrying into another home brings the family's full funds, without the game's cap, and the value of the old home is paid out once. Unpaid restaurant and bar bills from trips are owed at home. Six recipes cost more at bars and at the food synthesizer. Your Sim is paid at the kissing booth. Consignment items sell more often at higher skill.
- **Life stages.** Super Vampire elders no longer die of old age, your own Sims too. Pet life stages follow the lengths set in the options, so with custom lengths a pet past its time may age up after loading. The 24-hour dry-land countdown of mermaids no longer restarts when you reload.
- **Traits and wishes.** Sims who turn into mermaids and are not yours lose Hydrophobic. The random trait picks for newborns changed, your own Sims too. A "reach level 10" lifetime wish can complete for a Sim who already meets it (not seen working in the game: the test run never met the situation).
- **Moving.** A family that is not yours may stay without a home until a normal lot is free, instead of getting a reserved, apartment or dormitory lot.

### Fixes for the game's own bugs (by Dalexlol)

Most of these also cover your household. The setting names are in the developer part of the player guide.

- **Moving house (PRs #1109, #1117, #1123).** Moving in with a spouse no longer loses the value of your old home, the belongings of an emptied household, the other family's money or the household description.
- **Dating and weddings (PR #1126).** Dates that another Sim asked for, and dates between two Sims of your household, get a result. Cancel Wedding ends the engagement. A wedding ceremony goes on after loading a save. Joining a group no longer lowers Fun and Social.
- **Trips (PR #1127).** Bills and midlife crisis changes from a trip are kept when you come home, and a rezoned vacation home is no longer refunded on every trip.
- **Food (PRs #1120, #1124).** Natural Cooks learn higher recipes by eating, vegetarians no longer buy meat at food stands (ice creams count as vegetarian, tofu dishes use tofu props, six recipes get their price, bars list Crepes, Banana gives nectar, four stand foods spoil, MacAndCheese and two more are no longer adult-only, a cooked meal takes the cheapest fitting ingredient, register lists hide adult-only food from teens; all on, PR #1124, contributor-reported in-game PASS with the switch off and on), the top Culinary level keeps its restaurant discount, and generated Sims can get the first favourite food on the list.
- **Seasons (PR #1119).** The kissing booth no longer pays the customer, the love tester knows occult Sims, a snow day is a real day off, and clumsy Sims are easier to hit with a snowball.
- **Needs (PR #1122).** Not every change in Energy makes a Sim want to go to bed, and an unchlorinated resort pool lowers Hygiene as meant.
- **Work and town (PRs #1112, #1118, #1125, #1128).** Careers no longer share data after loading a save (PR #1112, on), an Interior Designer's overspend counts once, and the limits for stray and wild animals hold.
- **Trait tips (PR #1085).** The game's hints about traits ("... is an Evil Sim, which means ...") are no longer shown.
- **In the files but off:** 139 of the new settings have no recorded game result with the fix off and on, so they are off in this release. That covers most fixes for social interactions, traits, lifetime wishes, ageing, occult Sims, pets and horses, reactions and chances (PRs #1087 to #1113, except the money part of #1109, the lunacy chance of #1088, the scuba fix of #1102 and the career fix of #1112, which are on), and parts of the career, family, food, moving and travel fixes.

### Installing

- **Old files are moved aside.** If an update renames or drops one of our files, the old copy is moved to a folder the game does not read. Nothing is deleted (`[Cleanup] RetiredModules`).

### Tested

- **What we tested ourselves (Steam 1.67):** a general start-and-play test, a test with Sims walking to a venue, and save tests (saving over a save, saving next to it, comparing two saves). Saving over and saving next to passed. The compare test failed; a check without the game showed the difference comes from our test tool, not from the mod. The general test and the venue test each needed a rerun; their result is not confirmed here. Results for the general Steam jobs exist only on the older build `v036rc4b`: mood panel (forced decision), shower on and off, stair hold, stair landing and NPC stall venue. The code of the first four areas changed after `v036rc4b`, so those results do not carry over to `v036rc5d`. Their queue (`v036-steam-v036rc5d-general-1220`, branch `bugfix/rc5d-steam-general-1220`) has not been run yet: **PENDING**. The final-candidate run that did finish is `srm3-rc5d-1220` (smoke, save matrix and 30 saves PASS on c3b4b3e957).
- **Dalexlol's checks are their own reports on their own build.** Many of them only forced the fix's decision (with the switch off, then on) and did not play the whole situation. For about half of their smaller fixes (social, food, travel, dating, service and wish fixes) that is all we have.
- **Seen working in the game:** many of the walking and routing fixes (around furniture, doors, stairs and plants), the mood panel, bunk beds and moving.
- **Not seen working in the game by anyone:** Evil Sims laughing at fires (`kEvilFireLaugh`), the study buff bonus (`kStudyBuffBonus`), the lifetime wish fixes, the boarding-school, lot-pick and carpool moves, the mausoleum ghost fix, six more wish fixes (tested without the game only), the fire half of the door fix, the fire memory for NPCs, the dish and puddle memory, the service worker walk-off, and the household variants of several fixes. A fix tested without the game may do nothing in the game.
- **Saving:** per 30 saves, 3 saves failed to finish without mods, 16 with v0.3.5 and 18 with an earlier build of this release; the cause is known (see Known issues). The fire half of the save fix: Not tested in v0.3.6.
- **Save tests on the final build (Steam 1.67, build `v036rc5d`, repo c3b4b3e957, queue `srm3-rc5d-1220`, 2026-12-20):** the full save matrix passed (saving over, back-to-back, unpaused, in build mode, counters; then a reload with all save changes off, one case, passed). Its second reload (all on) is not in the result line, so it is not claimed. The start-and-play smoke test on the same build also passed.
- **Unfinished saves on `v036rc5d`:** 30 saves were written (job `srm3-sf-rc5-steam`, PASS only means the 30 saves were written). The game-side counter found 0 failed tasks of ours and 0 of the game's in them, and 3 saves with a failed task of unknown origin. The offline scan of the 30 saves (`srm3-scan.ts`, the measure behind the "3 / 16 / 18 of 30" numbers) was not kept, so there is **PENDING** no like-for-like number. A later scan of the 30 saves (2026-12-20 19:53 PHT, kept as `probe-out/keep/srm3-scan-rc5d-1220.out`) found 3 of 30 with one failed task each (fix-05, fix-07, fix-09). The 30 saves in `game-copy/harness-saves` have file times 13:27:48 to 13:37:20 PHT on 2026-12-20, inside the `srm3-rc5d-1220` run (13:06:40 to 13:40:52 PHT) and after the rc5 run (queue log ended 11:05), so they come from the final candidate by file time. The scan tool's saves folder is not recorded in the output, so that the scan read these 30 files is inferred. Do not read this as "fixed".
- **Fire put-out reach (`kFireClip`, `kFireClipHh`) and the NPC stall end (`kNpcStallEnd`): not tested.** The two fire-rounds jobs on `v036rc5d` ran and passed, and the fix's code ran (its counters rose), but "passed" only means the rounds ran. The round report (`fire-round-report.ts`) could not be produced: no round data was kept, and run on the saved summaries it says INSUFFICIENT (0 rounds). So there is no on-versus-off result. `kNpcStallEnd` was only read back as on.
EA app 1.69.47: final EA proof PASS (smoke-ea and showerpeeplan-ea on set `v036final3-1221-ea169`, run on the Lenovo). The Privacy-door "shoo" fix (`privacyshoo`) on the EA app: **PENDING**, no result yet.
- Automatic tests without the game: 603 passed, 0 failed.

### Known issues

- **Busy Sims can start over after loading a save.** Some Sims who were busy when you saved may start over when the save is loaded. One of your own Sims can be affected. This also happens in v0.3.5 and, less often, in the unmodded game. A fix is in progress for v0.3.7. After you remove the mod, busy Sims may start over once.
- **A Sim saved while getting on a horse** starts over once when you load that save in v0.3.6. This has not been tested in the game.
- Everything listed under v0.3.5's known issues still applies.

### Thanks

- Thank you, Dalexlol (alexvixell35-stack), for the contributor fixes in this release, and Redemptor (redpantonial02) for bringing them in, extending fixes to your household, and testing.
- Thank you to the player who reported the stuck moodlet panel.

## v0.3.5 (2026-12-15, contributor release)

A contributor release on top of v0.3.4, with two fixes for our own bugs: children go to school again, and plants and food keep going after you remove the mod. The contributor fixes that are on have in-game proof: a check that shows the bug with the switch off and gone with it on, or a normal run where the fix did its work. There are three exceptions. For five service and moodlet fixes, that check did not record whether it ran on a played household. Six of the wish fixes are tested offline only. In the travel fix, only the Power Nap case was seen in the game. Other fixes without that proof ship off. The lot clouding code still ships off. There is no new speed number in this release; the table in the README is from v0.3.1.

### Download

- `ts3native-v0.3.5.zip` (Steam 1.67): `ts3native.asi` and `ts3native.ini`; replace both. The log shows `ts3native 0.36.350-v035rc1`.
- `ts3native-ea169-v0.3.5.zip` (EA app 1.69.47): `ts3native.asi`, `ts3native.ini` and an EA `ts3fixes.package`; replace all three.
- `ts3fixes.package`: replace the v0.3.4 file.
- Same setup as before (Apex Radiance with its RTX Remix bridge recommended).
- **Before you update or remove the mod,** back up `Documents\Electronic Arts\The Sims 3\Saves`. We put no data of our own in your save, but a save can hold the names of some of our functions. Earlier notes said that nothing of ours is written into it; that was not quite right.

### Fixes for our own bugs

- **Children and teens go to school again (our bug, in v0.3.0 to v0.3.4).** A fix of ours (`kGoToWorkStale`) wrongly dropped the game's "time to go to school" call. Neighbourhood children and teens, and any child of yours without a school bus, stayed at home. Children picked up by the school bus were not affected.
- **Plants and food:** plants no longer stop growing, and food goes bad again as it should, after you remove the mod. If your plants have already stopped, load the save with v0.3.5 and they grow again. If you're coming from an older version and want to remove the mod, load and save once with v0.3.5 first. Checked in the game on the EA app edition.

### New, on by default (by Dalexlol unless named)

- **Pet idle re-arm (PR #1024, by IceFlovver).** A pet that fell back into its default idle after a load or a reset gets its breathe/idle loop back (`kPetIdleRearm`, `kPetIdleVersion`).
- **Basement visitors (PR #1017).** NPC visitors are greeted on a basement level like on the ground floor; Sims in water are left to the game (`kBasementGreet`).
- **Running for ever after Turn Real (PR #895).** A Sim that is reset while it runs to turn an imaginary friend real no longer keeps running everywhere afterwards (`kTurnRealWalk`).
- **NPC loop exit (PR #1028).** An NPC stuck in a loop interaction past the game's own timeout is let out (`kNpcLoopExit`). Household Sims are not touched.
- **Fire and window routes (PRs #1019, #1025, #1021).** The game's repeated route planning to an unreachable window fire, sink or dishwasher is remembered for a short time, and forgotten when you build or buy on the lot (`kWindowReachMemo`, `kReachMemoDish`). Household Sims are not touched.
- **Selected Sim and the HUD (PR #1034).** If an error happens while you select a Sim (for example after a mod reset it), the funds, opportunity panel, map tags and other panels keep following the selected Sim. Before, the game stopped updating them until you loaded the save again (`kHudSelectKeep`).
- **Houseboat helm (PR #1037).** A houseboat captain who waits at the helm for ever is sent on after an hour when you cannot see the boat (`kHouseboatHelmEnd`).
- **Gardening and fridges (PRs #1046, #1030).** A Sim whose route to a plant fails is no longer sent to the same plant over and over, and tends it by walking through movable objects when that is the only blocker (`kTendSkip`, `kTendClip`); a failed fridge route goes to the next fridge (`kFridgeSkip`). Your household Sims keep the game's behavior.
- **Service Sims (PRs #1047, #1052).** Fade-out walks of service Sims check that the Sim is in the world; leaving service Sims and timer alarms no longer leave data behind.
- **Upper bunk beds (PR #1059).** "Make Bed" on the upper bunk now walks to the bed and finishes instead of never starting. EA bug fix, for every Sim including your household (`kBunkMakeBed`, `kBunkMakeBedHousehold`).
- **Buffs held by inventory items (PR #1057).** A buff that the game keeps paused while an inventory item is carried is released when the item is gone. This is for your household too (`kInventoryBuffSweep`, `kInventoryBuffSweepHh`).
- **Wishes (PR #1013).** Ten EA wish bugs fixed, each checked in the game by Dalexlol (his report, on his own build): empty-liking wishes, trait roots, the nurturing tree, photo sales, the full-moon listener, the school gate, promise decay, the geyser rift wish, learn-skill zero checks and wish-list nodes. These repairs are for your household too (`kWishLikingEmpty`, `kWishTraitRootHh`, `kWishNurturingHh`, `kWishPhotoSaleHh`, `kWishFullMoonHh`, `kWishSchoolGateHh`, `kWishPromiseDecayHh`, `kWishGeyserRiftHh`, `kWishLearnSkillHh`, `kWishNoListHh`).
- **Six more wishes (PR #1013, by Dalexlol).** Tested offline only, not yet in the game. These are for your household too. The two Fortune Teller lifetime wishes check their own career branch; the game had them swapped. "Win a fight" wishes against a mummy or another occult Sim look at who really won. Canine Companion counts little dogs too. "Give fashion advice" can be completed. A driving range record counts only at the range the wish names, and a wish for a perfect or great meal counts only for the meal it names; before, any range or meal did (`kWishFortuneBranch`, `kWishFightWinner`, `kWishCanineLittle`, `kWishFashionAdvice`, `kWishGolfRange`, `kWishMealSubject`).
- **Reach: cheer, scare, come and see, dance (PRs #997, #1003, #1004).** An NPC whose walk to a ring round a Sim is closed by objects (birthday cheer, scare), to come and see something, or to a stereo, jukebox, speaker, DJ booth or karaoke while dancing, now gets as close as the game allows after a short grace. Your household and selected Sim are never moved (`kReachMore`, `kReachProp`, `kReachPlay`).
- **Doors (PR #1007).** An NPC walking to a door, arch or gate no longer stops dead for every Sim in the way. Your household keeps the game's own behaviour (`kDoorStop`).
- **Social jigs (PR #1022).** An NPC whose route is blocked only by another pair's social jig walks through the jig after the grace. Your household is left to the game (`kSocialJigClip`).
- **Door greetings (PR #1039).** The front-door greeting step also runs in the pre-planned route callback, so an NPC visitor is not left ungreeted at the door (`kPrePlanCallbackGreet`).
- **Finished routes (PR #1040).** A Sim whose route is already worked out no longer waits for other Sims' routes before it sets off. The route itself is the same, only the wait is shorter (`kReadyOwnDone`, works with `kJobYieldReady`). Needs both files of this release. Only a native self-check is shown in the PR; no in-game result is claimed here.
- **Moodlet panel (PRs #1078, #1079).** Adding or removing a moodlet no longer rebuilds the whole moodlet panel each time: changes in one frame rebuild it once, and moodlets that stay keep their place (`kBuffGridTick`, `kBuffGridReuse`). This only changes the panel of the selected Sim, nothing in the world or in the save.
- **Prank victims no longer pay the police (PR #1115, by Dalexlol).** When somebody pranks your home and the police come, the officer picks up the prankster instead of lecturing and charging you. This is for your household too. It works in the daytime; during curfew hours the officer still just leaves and nobody is charged (`kPolicePrank`, `kPolicePrankHh`).
- **No burglar for a Criminal's home (PR #1115, by Dalexlol).** The game means to spare homes with a Sim in the Criminal career, but sent a new burglar anyway. This is for your household too (`kBurglarCriminal`, `kBurglarCriminalHh`).
- **The repo man clears the rest of the debt (PR #1115, by Dalexlol).** When he finds nothing left to take, the rest of the debt is cleared instead of growing; your family funds pay it if they cover it. This is for your household too (`kRepoArriveSettle`, `kRepoArriveSettleHh`).
- **Fulfilled moodlets count (PR #1116, by Dalexlol).** Moodlets like Rare Delicacy and Shared Great Idea now move the mood bar; the game left them out. This is for your household too (`kFulfilledAxis`, `kFulfilledAxisHh`).
- **Moodlets that gave no mood (PR #1116, by Dalexlol).** Enjoying Music from a jukebox or MP3 player, Rejuvenated from the science test and Comfy from a pet bed now give the mood the game meant them to give. This is for your household too (`kZeroMoodBuffs`, `kZeroMoodBuffsHh`).
- **Meditate takes away a negative moodlet (PR #1116, by Dalexlol).** Meditate should take away a mental negative moodlet, but the game marked none as mental, so nothing happened. Now a Sim loses one at random for every 15 minutes of meditating, from a list of 21 moodlets chosen by Dalexlol (such as Scared, Overworked and Scolded). This is for your household too (`kMeditateMentalCat`, `kMeditateMentalCatHh`).
- The in-game checks of the last five fixes did not record whether they ran on a played household.
- **Reactions to a singed Sim (PR #1116, by Dalexlol).** Other Sims now run over and react to a singed Sim; before, only service Sims did. Only Sims you do not play react this way (`kSingedReact`).
- **Moodlets when you travel (PR #1116, by Dalexlol).** Leaving for a trip no longer fills up the needs of a Sim with Power Nap, and no longer turns a Sim with Botinitus into a PlantSim. This is for your household too. Only the Power Nap case was seen in the game. Depleted Magic behaves as in the unmodded game (`kTravelBuffSideEffects`, `kTravelBuffSideEffectsHh`).

### Still off

- The household variants of every new fix except `kBunkMakeBedHousehold`, `kPolicePrankHh`, `kBurglarCriminalHh`, `kRepoArriveSettleHh`, `kFulfilledAxisHh`, `kZeroMoodBuffsHh`, `kMeditateMentalCatHh`, `kTravelBuffSideEffectsHh`, `kInventoryBuffSweepHh` and the wish fixes named above.
- For your own household: `kSingedReactHh`.
- Service and moodlet fixes with no in-game result yet, or where we are not sure you want the change (PRs #1115, #1116, by Dalexlol): `kCarpoolReset` (a second maid upsets the first maid's finish time), `kMaidBonehildaQuit` (a maid who quits over Bonehilda) and `kMaidActiveOnly` (the maid only visits the home you play).
- **Waiting social worker (ours):** `kSocialWorkerOnLot`, a social worker who arrives on the lot waits on a timer that the game saves. Not yet tested in the game.
- `kReachDoor` (door openings in the older reach fixes): Dalexlol checked its social part in the game, but it also changes how NPC firefighters reach a fire, and that part is not tested. The fire put-out reach (`kFireClip`) works exactly as in v0.3.4: the part of PR #1003 that moved it onto the shared reach step is not in this release. The kitchen-chore reach (`kReachUse2`) also keeps its v0.3.4 steps while `kReachDoor` is off.
- `kReachMemoFire` (PR #1021): NPCs remember for a short time that they cannot reach a fire. Not proven yet: in the game it was only seen at work in an earlier build, and no gain could be shown.
- `kReachMemoFireHh` (PR #1021): the memory for fires that cannot be reached, for your household. Its in-game proof ran an earlier build.
- `kWishDateRootHh` and `kWishPetGateHh`: they rewrite saved wish state of household Sims at load; no save test yet. `kWishLifetimeLoad`: no in-game result yet.
- `kDoorSeatOpen`, `kFrontRoomOnce` (no real case found); `posturecastguard`, `petreactionclips`, `houseboatwait`, `stalelevel`, `levelpin` (no proof yet); the log-only switches `petidletrace`, `npcstallendlog`, `houseboatwaitlog`.

### Known issues

- Everything listed under v0.3.4's known issues still applies.

### Thanks

- Thank you, Dalexlol (alexvixell35-stack), for almost every fix in this release, and IceFlovver for the pet idle fix.

## v0.3.4 (2026-12-11, contributor release)

A contributor release on top of v0.3.3. It adds the contributor fixes that have in-game proof (a check that shows the bug with the switch off and gone with it on, or a natural run where the fix fired), and they ship on. A second group has an in-game check or an offline test of its decision logic (a self-test that catches changes to the rule) and ships on too. Contributor fixes with neither are not in this release. The lot clouding work is in the code but every part of it stays off (`[Clouded] Born=0`, all `kClouded*` tunables false). There is no new overall speed number in this release: no new timing run was made for it, so the v0.3.1 table in the README stands.

### Download

- `ts3native-v0.3.4.zip` (Steam 1.67): `ts3native.asi` and `ts3native.ini`; replace both. The log shows `ts3native 0.36.338-rc1211b`.
- `ts3native-ea169-v0.3.4.zip` (EA app 1.69.47): `ts3native.asi`, `ts3native.ini` and an EA `ts3fixes.package`; replace all three.
- `ts3fixes.package`: replace the v0.3.3 file.
- Same setup as before (Apex Radiance with its RTX Remix bridge recommended).

### New, on by default (by Dalexlol)

- **Playpen, voodoo doll and sauna (PR #583).** After a reset, a toddler no longer cancels everything it queues and the next adult no longer stands at the playpen for good; cancelling a voodoo bind on a sleeping Sim ends the wait; a visibly pregnant Sim is no longer offered sauna WooHoo. EA bug fixes, for every Sim. (`kPlaypenFlags`, `kVoodooBindWait`, `kSaunaWooHooPreg`)
- **Idle watchdog by the ocean (PR #584).** The idle watchdog no longer route-checks a Sim in the game's own ocean play loop, so it does not reset Sims who are only playing in the ocean. (`kStuckWatchdogOcean`)
- **No Sims built for lots you cannot see (PR #496).** The game's background crowd filler places its pool Sims only on lots you can see. (`kFakeMetaSeen`)
- **NRaas Overwatch and NPCs at home (PR #860).** With NRaas Overwatch installed, NPCs standing idle at their own home are no longer destroyed and re-made every night. Your household is never skipped. (`kOwIdleHome`)
- **No more "Collection was modified" in the line switch (PR #897).** A race in our own line-switch search is fixed.
- **Lots without a front door (PR #1005).** The game remembers that a community lot has no front door instead of searching it again on every visit. Your household lot is left to the game. (`kFrontDoorNull`)
- **Basements.** Sprinklers on a basement level water, put out fires and wet the soil like on the ground floor (PR #1001, `kSprinklerBasement`); the game no longer picks random spots only on floors 0 and up, so Sims and objects can use a basement room (PR #1002, `kRandPosBasement`).
- **Stairs and ladders (PR #963).** An NPC walking to the start of a stair, spiral stair or ladder lane no longer stops and restarts for every Sim in the way (`kStairStop`). Your household Sims keep the game's own behavior.
- **Kitchen chores and fires (PRs #990, #992).** An NPC whose fridge, counter, stove or dishwasher spot is blocked now finishes the chore instead of waiting for good (`kReachUse2`); a room on fire whose every put-out spot is covered by furniture gets put out (`kFireClip`). Your household Sims are never moved.
- **Celebrity fans (PR #1020).** Fans of a celebrity no longer stay stuck waiting to react, the autograph ask tests the right Sim, and the impress meter is skipped for a celebrity out of the social (`kCelebWaitReact`, `kAutographFan`, `kCelebImpress`). NPC pairs only.
- **Waits that cannot end (PRs #913, #903).** An NPC standing and waiting with nowhere to go ends the wait as the timeout would (`kStandWaitNoDest`); our fixes now also work when a mod such as NRaas Woohooer replaces an interaction with its own subclass (`kModSubclass`).
- **Less work at world exit and load (PRs #982, #1006).** Our repeating alarms are removed when you leave the world (`kAlarmQuitRemove`); the module hash that the shadow check runs at load goes to a worker thread (`kImageShaAsync`, in `ts3native`).
- **Contributor fixes we fixed before shipping.** The fixes below were reviewed line by line, each review finding was fixed by us (household and unknown-scope gates, leaks at world quit, missing error guards), and each has an offline test of its decision logic that catches changed rules (mutant checks). Their household variants stay off.
- **Placement searches (PRs #901, #908, #911).** NPC placement searches stop at 12 m instead of scanning the whole lot when nothing is near (`kSafeSpotRadiusOn`); fishing spots on a shoreline are remembered for NPCs (`kShoreMemo`); the find-a-spot family keeps EA's filters but searches the right room, remembers failures and tries a sane lot-wide search before giving up (`kFglnMemo`, `kFglnAdjRoom`, `kFglnSaneAny`, `kFglSocialMid`, `kFglRopFloor`). Your household Sims get the game's own search.
- **Create a Style (PR #857).** Category switches and finished colour picks are applied at once instead of over many frames (`kCastQuick`, `kCastColorNow`).
- **Objects left "in use" (PR #918).** Seats, beds, tables and tiles that an NPC stopped using without releasing them are freed (`kInUseSweep`, `kSitEatChair`, `kNapSeat`, `kTileGuard`); a tile any interaction of its owner still holds is kept.
- **Waits that never end (PRs #923, #914, #927, #784).** the route planner no longer sends a toddler up a spiral stair or a Sim through a secret bookcase it cannot open (`kPortalAsk`), and a wait by a box stall ends after a cap or when the horse is gone (`kBoxStallWait`); a held elevator with NPC riders launches once nobody can still board, and an NPC turned away from a locked private bathroom walks to a free one (`kElevHold`, `kBathTwin`); toddler playpen and walker waits, and the flag waits of toy ovens, baby baskets, ping pong, shower WooHoo, tattoos and DJ booths, end when the Sim that set them stopped (`kPenWait`, `kFlagWait`); an NPC at the head of a line whose action ended leaves the line (`kLineStale`).
- **Careers and shows (PRs #929, #934).** A show stage cut short by a reset, a script error or a cancel is given back, and an NPC performer whose gig never started gets its autonomy back (`kShowStageRelease`, `kNpcShowAutonomy`); the end of a pager call-out no longer cancels what an NPC is doing elsewhere, a left job's skipping-work alarm is dropped, and a medical lot alarm with no Sim no longer throws (`kBeeperEnd`, `kSkipWorkStale`, `kMedAlarmNull`).
- **Stairs and ladders (PRs #939, #955, #957).** A replan request near a ladder or spiral stair is kept for after the climb (`kLadderKeep`, `kSpiralKeep`); chained flights are walked one into the next (`kStairChain`); objects by a stair landing, stairs with every lane end blocked and stairs that are gone mid-walk no longer fail or freeze the route (`kStairAdj`, `kStairObjPass`, `kStairReset`). Household Sims keep the game's own stairs.
- **EA bugs found by sibling sweeps (PRs #916, #944, #941).** A TV disc listener is no longer replaced without removing the old one, a deep fryer no longer handles another fryer's fritter, a weather stone whose weather can no longer start rests at midnight, and the massage table fertility buff is tracked per Sim (`kTvDiscListen`, `kFryerTarget`, `kWeatherStoneStuck`, `kFertilityBuff`; the first and last stand down while the fix we already ship covers them); all-in-one bathroom and sonic shower lines can switch to a free twin (`kLineSwitchAio`); a reset at an ancient portal, a water jump or a fire watch no longer leaves the Sim on a stale list (`kPortalBeamGone`, `kWaterJumpGone`, `kWatchFireFail`); a Whack-a-Supernatural watcher and a queued cavaletti jump no longer end in a script error (`kWhackWatchNull`, `kHorseJumpLoop`).
- **NPC population (PRs #925, #1026).** Door greetings that changed nothing are not sent again, and a failed NPC instantiation, a throwing service or a missing service robot no longer stops the services task (`kDoorBumpDedup`, `kInstNullGuard`, `kServicesLoopGuard`, `kServiceRobotNull`, `kSendHomeNull`); a townie or service worker you can see walks off before fading out (`kVhomeFadeWalk`, `kServiceFadeWalk`).

### Still off

- The household variants of the new fixes, `kAutQueueHh` (household-first autonomy queue, PR #935), the other hourly-sweep switches of PR #982 and `kSprinklerSnowShelter` (PR #1002) stay off.
- Of the fixed-by-us group: `fglcensus`, `npcpopcensus`, `taxiwarm` / `servicewarm` (PR #908), the other cuts of PR #901, `routefailflagfix` and `autonomyfailcooldownimm` (PR #979), the situation watch of PR #917 (`wwagonexit`, `burglarreact`, `copbreakleave`, `timetravelleave`), `errfirstlog` (PR #941) and the sibling fixes of PRs #945, #946, #947 and #949 stay off.
- `kLotEntryPet` and `kHorseLotEntry` (PR #583) fired in a natural run but have no off/on check yet; the household variants (`*hh`) of every fix stay off.

### Known issues

- Everything listed under v0.3.3's known issues still applies.

### Tested

Steam 1.67 with Apex Radiance and its RTX Remix bridge, on the exact files above (set `rc-v034-1211c`): the release smoke on Bridgeport (passed, 7.5 minutes), the travel checks with S3SS and with three trips in a row, the dance floor guard and the three stair checks, 7 of 7 passed; the release checks before that (save matrix, bar service, unseen boats and houseboats, book carry, outfit wait) passed. EA app 1.69.47 (laptop run, set `earc-v034-1211c`): the parity smoke, the dance floor guard and the three stair checks, 5 of 5 passed. Four Steam checks and the EA smoke also check that no user folder path is written to our log. The results are listed in `docs/release-notes/v0.3.4.md`. We do not publish new speed numbers for this release.

### Thanks

- Thank you, Dalexlol (alexvixell35-stack), for every fix in this release, each checked in game or by an offline test.

## v0.3.3 (2026-12-03, stable release)

A stable release on top of v0.3.2: all eight parts of the script compiler are now on, the script stack is 128 frames deep instead of a smaller limit, the unseen bar service works again, many more fixes for Sims you do not control (by Dalexlol), and the EA app 1.69.47 gets the same crash guards and diagnostics as Steam. Sims you play keep the game's own behavior. There is no new overall speed number in this release: no new timing run was made for it, so the v0.3.1 table in the README stands. Everything from v0.3.0 to v0.3.2 stays.

### Download

- `ts3native-v0.3.3.zip` (Steam 1.67): `ts3native.asi` and `ts3native.ini`; replace both. The log shows `ts3native 0.36.310-m1203d`.
- `ts3native-ea169-v0.3.3.zip` (EA app 1.69.47, `TS3.exe`): `ts3native.asi`, `ts3native.ini` and an EA `ts3fixes.package`; replace all three. EA app (1.69) players: use `ts3native-ea169-v0.3.3.zip`. It includes its own ts3fixes.package built for EA; use it instead of the Steam one.
- `ts3fixes.package`: replace the v0.3.2 file.
- Same setup as before (Apex Radiance with its RTX Remix bridge recommended).

### New

- **The script compiler is complete.** The last parts of the compiler for hot script methods are on: value-type calls, the lazy return path, yield bodies with their clauses, the small-integer template and the yield-body inline, plus the core-mod match. Methods stay compiled across more of the game's own loops. Checked in game on the Bridgeport save, with save and reload.
- **Deeper script stack (by Dalexlol, PR #816).** A script call chain may now nest 128 frames inside one interpreter step, so a deep mod or EA call chain no longer overflows the stack and breaks a Sim. On Steam and the EA app; the retail 1.67 build skips it.
- **Unseen bar service works again.** NPC Sims you cannot see who order at a bar get their drink and food and leave, instead of waiting at the counter. The fix is in how the game's run-behavior step is called.
- **A faster door check for the route worker (`[DoorFast] Mode=1`, by Dalexlol, PR #395).** It compares our prediction of the game's door answer with the real answer and counts mismatches. It does not answer in the game's place in this release: the answering mode (Mode 2) showed a mismatch in a test and stays off until that is understood.

### Sims you do not control

Fixes by Dalexlol (PRs #669 to #785 and others), tested by him in soak runs and repros; our side only checked that they are exact for your household. On by default:
- Fewer wait loops: NPC Sims queue for a free seat, slot or twin fixture, take the next free slot after a failed one, and give up stalled errands after a few game hours.
- Family and shared places: families use bathrooms with a private fixture together, share a fridge and a sink, and a puddle being mopped is not mopped twice.
- Partners and social: partners walk to each other instead of waiting, and WooHoo and paired social partners snap into place (household Sims only when unseen).
- Skating, stairs and doors: skaters leave the ice at the game's own time-out, NPCs flow straight into stairs, venue gender doors and the door service answer are covered.
- Costs: several hourly passes are linear instead of quadratic, nearest-lot searches are lazy, and stuck-check and watchdog work defers when busy.
- Create-a-Sim: outfits after the game's copy step, physique, default skin, the elevator light rig and an options apply that does nothing.

### EA app 1.69.47

More of the Steam features now run on the EA app, where they were off before: the swarm guard, the yield-refusal diagnostic, the heap-call crash tag (and the Apex lamp crash count), the stale-write guard for S3SS, the exit-hook diagnostic, the cold-park for the allocation shadow, and the deeper script stack. The EA build reports the same `ts3native` version as Steam.

### EA app only: still off

Features that are on in Steam but still not ported to the EA app (docs/369): about 24 default-off features and some diagnostics have no address rows on 1.69.47 yet. The timing diagnostic `[Diag] ModTimeHz` is held at 0 on EA until an EA run covers it. Nothing that is on in Steam by default is silently missing on the EA app any more.

### Known issues

- A rare yield script error can show up at quit or when switching worlds. The game continues; it is being looked at.
- Rare EA bug: if a boat is removed while an NPC is still sitting in it, getting out of the boat can show a script error (vanilla does the same). A guard (`kBoatRouteNull`, off by default) is being tested for the next release.
- The door fast path's answering mode (`[DoorFast] Mode=2`) showed a mismatch in a test and is off. Mode=1 ships.
- Apex Radiance 4.1.0: see the v0.3.2 note; update Apex if you see the lamp crash.
- Everything listed under v0.3.0's, v0.3.1's and v0.3.2's known issues still applies.

### Thanks

Dalexlol, for the fixes for Sims you do not control, the door fast path and the deeper script stack (PRs #395, #669 to #785, #816).

### Tested

Steam 1.67 with Apex Radiance and its RTX Remix bridge, on the exact files above: the final suite on set m1203d (the stable gate, `v033-final-suite-1203`), the bar-service and compiler read-backs, and the save matrix. EA app 1.69.47 (laptop run): the parity items and the Depth128 rows; the EA suite (`ea2`) passed the release save matrix, the natural Isla Paradiso run and the book-carry crowd check, and the watchdog repro passed on both Steam and the EA app (the EA repro is still flaky and tracked). The results are listed in `docs/release-notes/v0.3.3.md`. We do not publish new speed numbers for this release.

## v0.3.2 (2026-11-25, maintenance release)

A maintenance release on top of v0.3.1: mostly fixes for stuck Sims, crashes and mod compatibility, plus many fixes for Sims you do not control (townies, pets, boats, firefighters). Sims you play keep the game's own behavior. There is no new overall speed number in this release: no timing run was made for it, so the v0.3.1 table in the README stands. Everything from v0.3.0 and v0.3.1 stays.

### Download

- `ts3native-v0.3.2.zip` (Steam 1.67): `ts3native.asi` and `ts3native.ini`; replace both. The log shows `ts3native 0.36.305-m1124d`.
- `ts3native-ea169-v0.3.2.zip` (EA app 1.69.47, `TS3.exe`): `ts3native.asi` and `ts3native.ini`; replace both.
- `ts3fixes.package` (sha256 starts `f7c58a9c`): replace the v0.3.1 file.
- Same setup as before (Apex Radiance with its RTX Remix bridge recommended).

### Fixed

- **A rare crash while drawing the scene.** The game's main-view job could still be adding to a list the renderer was already reading. The renderer now waits for that job first, as the game's other draw passes already do.
- **Freed draw data in Buy mode.** The game could draw a deleted object with memory that was already freed. Freeing is now delayed by two seconds, and the object that owned the draw is kept as long. Tested on Steam and on the EA app with repeated Buy-mode deletes; this is a different guard from the one in v0.3.1, so a rare Buy-mode crash on Apex Radiance may still happen.
- **One broken script mod no longer breaks the rest.** An add-on installed without its base mod used to stop tuning and start-up for every script mod loaded after it. The log now names the broken mod and the missing file.
- **Background tidy-ups wait while the game is paused,** while the clock is stopped, and in Buy, Build and Create-a-Sim. They used to keep working then.
- **A faster door check is on again,** with the wrong answer on lots with privacy doors fixed. It keeps an answer only when the script fixes vouched for it.
- A Sim deleted while waiting to leave a jungle gym no longer stays on our waiting list.
- Fewer script frames on the route and rabbit hole path (a rare script stack overflow). Built and tested offline; not yet confirmed in the game.

### Sims you do not control

Fixes by Dalexlol (PRs #478 to #592, #605 to #618, #622, #623, #632) unless noted. Each was tested by him in soak runs and repros; our side only checked that they are exact for your household. On by default:

- Townies you cannot see: drive off and park without long walks, enter rabbit holes without the trip, arrive at visits and community lots at once, skip repeated safe-spot searches, snap to the planned lane or trip end, choose a nearer community lot, and relax a failed plan instead of looping.
- Boats: boat trips, placing and unsticking boats, houseboat gangway rescue and a cap on endless boat roaming.
- Spawn and festival fixes: crowd spawning no longer runs useless handler calls, and festival objects skip needless work.
- Smaller script costs: bouncers, unseen townies' outfit changes, the autonomy fail cooldown and a few checks cost less per tick.
- Routing: a short cut for stalled routes of unseen Sims on the worker thread.
- A rare crash when a Sim's slave object is removed in the middle of a call is stopped.

### More fixes by Dalexlol and twopointjj

PRs #625, #637 to #659, #672, #680, #681, #715, #716. On by default except where noted:

- Firefighter emergencies end when their last rescue cannot be done, no longer abort on two game errors, and the "free N Sims" count only counts real rescues. A large fire no longer unlocks every door on the lot.
- Earthquake gas leaks, ghost-hunter spirit hops and burglars no longer pick spots inside hidden apartment units or loot nobody can reach.
- Sims playing horseshoes alone are sent on their way after 2 sim-hours. Sims standing on a ladder's ends are asked to step aside. NPC Sims share narrow lanes, ladders, spiral stairs, rabbit hole doors and serving platters instead of waiting one by one.
- A Sim whose object is boxed in by furniture walks up and uses it. Chores whose spot is closed are done from within reach. Contemplating, viewing and watching no longer show a route-fail balloon. Boxed-in Sims walk out and talk socials work from a distance.
- Making a double bed makes both halves. Partners shower together, and a Sim with no usable toilet takes a shower instead of wetting themselves. Make Simbot shows on the workbench in every world.
- A Sim waiting in a toilet, sink, shower or bath line uses a free twin object of the lot (NPC Sims only).
- A busy NPC Sim reacts to a social at once instead of after its action.
- A Sim who changes clothes waits less: the ready outfit job is built first.
- NPC pets walk through a lying pet instead of waiting; unseen pets on long trips are placed at their goal; generated NPC boats are no longer refused as owned. Boats and swimming cost less planner time.
- Off by default: the household variants of all of the above, WooHoo and paired-social snapping, and a few experimental diagnostics.

### Also

- Far-view pictures of lots refresh in a queue when the season changes, instead of all at once (rare-case fix, checked in a before/after run).
- Groundwork for cheaper upkeep in big worlds: the game keeps a lot change count and a world-change event as lots stream in and out. No gameplay change.
- A bigger table for compiled script methods, so heavy mod setups stay compiled longer.
- EA app: more of the Steam fixes now run on 1.69.47 (route and compiler groups, tuning isolation).

### Known issues

- Apex Radiance 4.1.0: a lamp-related crash is fixed on the Apex side (Apex pull requests #153 and #154, not ours). Update Apex if you see it.
- Everything listed under v0.3.0's and v0.3.1's known issues still applies.

### Tested

Steam 1.67 with Apex Radiance and its RTX Remix bridge, on the exact files above: a Bridgeport smoke test (passed, 7.1 minutes, no script errors), the door-memo and Buy-mode delete checks, and the stuck-Sim checks. EA app 1.69.47 (laptop run): Buy-mode deletes 6 of 6, the release checks, venue clocks 2 of 2. Some EA runs ended in game or harness failures that are not in the code above and are listed in `docs/release-notes/v0.3.2-dev.md`. We do not publish new speed numbers for this release.

## v0.3.1 (2026-11-21, hotfix)

A small fix release on top of v0.3.0: the fix for the game staying paused after Buy or Build mode, a crash fix, an EA app start-up fix found by EA app testers, and a fix that keeps the script speed-up on with Apex Radiance; nothing else changed. If v0.3.0 runs fine for you, this update is still worth taking: the crash it fixes can happen on any edition.

### Download

- `ts3native-v0.3.1.zip` (Steam 1.67): `ts3native.asi` and `ts3native.ini`; replace both. The log shows `ts3native 0.36.295a`.
- `ts3native-ea169-v0.3.1.zip` (EA app 1.69.47, `TS3.exe`): `ts3native.asi` and `ts3native.ini`; replace both.
- `ts3fixes.package` (sha256 starts `0662ff4a`): new in this release, replace the v0.3.0 file.
- Everything else is as in v0.3.0: same settings switched on, same setup (Apex Radiance with its RTX Remix bridge recommended).

### Fixed

- **The game stayed paused after Buy or Build mode, and the time controls did nothing (v0.3.0 bug).** It happened when you switched between Buy and Build mode (or Blueprint) before going back to live mode: our speed-lock fix lost track of who paused the game, so it never let go, until a restart. Fixed by Dalexlol (PR #616), thanks to the player who reported it. Saves were never affected (the lock is not stored in the save), so after the update there is nothing to clean up; the v0.3.0 workaround (save, then restart the game) is no longer needed.

- **A rare crash while Sims and objects come and go (`0xD71E7D` on Steam, `0xD71EBD` on the EA app).** This is a bug in the game itself, so it can hit any edition, with or without mods. While the game handles its list of scripted objects, adding an object at the wrong moment can make the list grow and move, and the game then removes an entry using a position in the old, freed copy, which crashes. It is rare, and more likely on busy lots with many objects. The plugin now finds the right position before the game removes the entry. In our test we forced the bad moment 20 times: with the fix the game kept running all 20 times; without it, it crashed. On by default; `Enabled=0` under `[HostMapIterFix]` in `ts3native.ini` switches it off. Thanks to Eli for the crash report.
- **With Apex Radiance: our script speed-up no longer switches itself off when Apex Radiance handles its own internal errors (`[MonoJit]`, Steam 1.67).** Apex Radiance catches and handles a few thousand of its own harmless internal errors per session. When one of those happened while a compiled script method was further up the call chain, the plugin could take it for a fault in that method and send the method back to the slower game interpreter for the rest of the session. We saw it in a test build; our v0.3.0 test sessions with Apex showed no such case, so this is a safety fix. Errors that Apex handles itself are now left to Apex; a real fault in compiled code is still caught as before.
- **EA app: the plugin switched itself off on some EA app installs.** Some EA app copies of The Sims 3 1.69.47 have a slightly larger copy-protection part in `TS3.exe` (the game code is the same). v0.3.0 saw the different size, decided it was a different game version, and installed nothing: the game ran without any of our fixes, and `ts3native.log` showed `SKIP all: host is not EA app 1.69.47 (pe 6707155C size 0xEB7000)`. The plugin now accepts that copy-protection size. It still checks every place it changes before changing it, so a really different game version is still left alone. If your log shows `host build: EA app 1.69.47`, you were not affected.

### Known issues

- **Apex Radiance 4.0.13 with the RTX Remix bridge: a rare crash in `d3d9.dll` when you enter Buy mode.** It is on the Apex side (it happens before any of our code runs) and can happen on v0.3.0 too; we saw it in 2 of 3 tries in one test session. If it hits you, please report it to Apex Radiance with your crash files.
- Everything listed under v0.3.0's known issues still applies.

### Tested

Steam 1.67, Apex Radiance 4.0.13 with the RTX Remix bridge, on this exact `ts3native.asi`, `ts3native.ini` and `ts3fixes.package`: a Bridgeport smoke test (passed, no script errors) and the Buy -> Build -> live check (the game unpauses back in live mode; with the v0.3.0 package it stayed paused). The `[HostMapIterFix]` crash fix was tested with forced bad moments on our development build (above). The EA app files got an offline check of the start-up gate on real `TS3.exe` headers, not a game run.

## v0.3.0 (2026-11-21)

The biggest release so far. On Steam the game's busiest script methods now run as compiled machine code (the script compiler), and over 400 fixes for the game's own bugs (about 440) are switched on, most of them by Dalexlol with an in-game before/after test for each. No new overall speed numbers in this release: the compiler's gain is estimated from offline benchmarks, not timed in game.

### Download

- `ts3native-v0.3.0.zip` (Steam 1.67): `ts3native.asi` and `ts3native.ini`; replace both. The log shows `ts3native 0.36.295-rc1119b` (the release candidate we tested is the release; ini sha256 starts `d399d7c9`).
- `ts3fixes.package`: new in this release; replace the old one. Use it together with this `ts3native` (sha256 starts `3f894ade`).
- `ts3native-ea169-v0.3.0.zip` (EA app 1.69.47, `TS3.exe`): `ts3native.asi` and `ts3native.ini`, same `ts3fixes.package` as Steam. Tested on our EA app laptop (play, save, CAS and Buy, restart and load: all passed, no crash; asi sha256 starts `b37557e6`, ini `3c5133ca`).
- **Recommended setup:** [Apex Radiance](https://github.com/loinyx/Sims3-ApexRadiance) with its RTX Remix bridge, plus this release. Plain DXVK still works but is best effort: no DXVK test run for this release.
- Old saves load, and saves made with v0.3.0 load in v0.2.12 and in the unmodded game (tested, see below).

### Changed (switched on)

- **Faster game scripts: the script compiler (`[MonoJit] Enabled=1`, Steam 1.67).** The game's busiest script methods run as compiled machine code instead of through the game's script interpreter; anything unusual (exceptions, rare instructions, other mods' changes to the same code) still goes to the game's own code. With it: `[Binder] TypeHandleDirect=1` (a common type lookup no longer goes through a slow call into scripts). The compiled code area is 8 MB, refused methods are logged per reason, and methods the game already runs as native code are not compiled. In game the compiled code gave the same results as the interpreter (verify run: 0 differences). The speed gain is modelled from offline benchmarks only, not timed in game. Set `Enabled=0` under `[MonoJit]` to switch it off.
- **A fault in compiled script code no longer has to crash the game (`[MonoJit] FaultRecover=1`, on with the compiler).** If a compiled method ever faults, that method goes back to the game's own interpreter for the rest of the session. Errors outside the compiler's code are never touched.
- **Faster enum and small-struct compares in scripts (`[EqualsFast] Enabled=1`, Steam 1.67).** `Enum.Equals` / `ValueType.Equals` on int-backed enums and structs of up to 8 integer fields are answered from a per-type plan, without the game's field walk and its global script-engine lock; every other type goes to the game's own code. Offline: 0 differences in 61,159 compare pairs over every value type of the game's scripts.
- **Faster script calls (`[MonoFast] CallPath=1`) and fused script steps (`[MintFuse] Sub=1`, Steam 1.67).** The plugin handles the script engine's most common steps (calls, virtual calls, returns) in one pass, and merges common instruction sequences inside longer stretches of script code. Offline benchmark: calls 0.4-9 ns faster, the script mix about 4-7% faster, nothing slower; not timed in game. Loading costs about 35 ms more. Both stay off by themselves if another mod changes the same game code.
- **Fewer long routing freezes on busy worlds (`[RouteAsync] JobYield=1` with `kJobYield`; by Dalexlol, PR #397).** A route plan that would wait for a background route search lets the game run on for a few ticks instead. Isla Paradiso in-load test: hitches of 300 ms or more 0.53x, 1 s or more 0.41x; Bridgeport and Sunset Valley no worse. Routes of your own Sims give the same result.
- **Background route searches for townies you can't see always stay time-limited (`[RouteAsync] KdUnseenForeignCap=2`; by Dalexlol, PR #378, #409).** A townie out of view that keeps failing to reach a spot no longer gets an unlimited search that can freeze the game for seconds (in an Isla Paradiso repeat run 27 such freezes went to 0). Your household, the selected Sim, Sims you can see and Sims of unknown scope are unchanged.
- **Route plans for Sims you play are served first, and door answers come back sooner (`[RouteAsync] PlayerFirst=1`, `TaskServe=1`, `ReadyDrain=1`; by Dalexlol, PR #468, #540).** Only the order and timing of background route work changes, not the routes.
- **Sims 3 Settings Setter 1.6.3 camera fix also on for a second copy of 1.6.3 (`[S3SSCompat]`; by Dalexlol, PR #398).**
- **Travel warms the shared caches before townies' background scoring starts (`[AutShadow] Races=7`).** After a world has loaded, the game's shared caches are filled before the second thread scores townies' actions, and checked to stay unchanged.
- **Townies you can't see get cheaper service visits, music, shows and loops (by Dalexlol, PR #540).** Service NPCs, pianists, jam sessions, shows and looping actions of Sims nobody can see are handled with less work, and a townie the game moves off screen is not placed in a tomb, a hidden room or a closed room. Every one of these skips your household, the selected Sim and Sims of unknown scope.

### Fixed

- **No route plan freezes the game forever (`[RouteAsync] KdUncutCeilMs=30000`; issue #338).** A route plan with no other time limit could run until it ended, and the game stood still while it waited (up to 38 s seen). Such a plan is now cancelled after 30 s and treated as a failed route; the Sim may show the "can't get there" balloon. This crash guard applies to every Sim, your household too; normal plans end long before 30 s.
- **Possible crash when quitting to the desktop (`[MonoThread] QuitStop=1`).** Before the script engine shuts down, the plugin stops its second script thread and gives the game back its own garbage-collector code. One player crash at quit (v0.2.12), not reproduced on our machines; quit-to-desktop runs with it on pass.
- **Isla Paradiso no longer freezes on a broken bridge height (EA bug, `[EaCrashFixes] HeightsInfLoop`, `BridgeHeightNaN`; by Dalexlol, PR #394, issue #384).** A bridge that reports a height that is not a number made a route segment endless and froze the game, sometimes during the world load. The terrain height is used there now.
- **Sim portraits no longer stall the game's portrait queue (`[ThumbStall] Enabled=1`; by Dalexlol, #371).** A portrait the game waits on forever is given up after 10 s (a travel hang, issue #40).
- **Fixed a rare crash in `mono_class_init` with background scoring on (`[AutShadow] Satb=2`).** The scorer now waits for the game to finish loading a class first. No change to what Sims do.
- **About 440 fixes for the game's own bugs in `ts3fixes.package` (most by Dalexlol: PRs #337-#368, #405, #452-#518, #524-#529, #540, #559 and his tested fix list).** Each one fixes one EA bug and was shown broken without it and fixed with it in his in-game tests. Among them:
  - Pregnant townies give birth again instead of looping to the hospital; births are no longer lost, duplicated or crashed.
  - Sims no longer stand around for minutes after some socials (Show Videos, Trivia, Interview and others), and stop waiting for partners who already refused.
  - Fewer Sims stuck at activities: bowling, the Space Simulator, band jams, statue lines, fire pits and picnic baskets, the photo booth, sent-home party guests.
  - City Hall ceremonies, weddings and graduations finish; a wedding whose partner can't reach the arch goes on as a gathering.
  - Combo rabbit holes (protests, autograph sessions, jobs, opportunity steps) point at the building, not at a hidden piece at the world origin.
  - Late Night: DJ sets, vampire hunts, hot tubs, apartment hallways, hidden rooms and tower lighting after a night-time load.
  - Services, visits and field trips finish: reset service workers get their alarms back, let-in guests are not sent home by a leaked alarm, field trips with no fit chaperone no longer hang.
  - Moods match the moodlets again (no drift until the next reload; Well Rested and Conquered the Bull no longer count twice).
  - Fewer leftovers: moodlet state shared between Sims, store objects, menus (Buy, Build, Create a Sim, the map view, the HUD), wish trees, removed Sims' listeners, and effects (VFX) left behind by many objects.
  - Many smaller fixes across the expansions: seasons and weather, elevators, phones, pets and horses, gnomes, consignment, careers and gigs, holidays, University, Into the Future and Island Paradise objects. The full list of setting names is in `docs/PLAYERS.md`.
- **"Move In With" is no longer offered for a Sim of your own household (EA bug, `minihomelot`).**
- **Menu Maven and Culinary Librarian need every recipe installed, not EA's fixed 28 (EA tuning bug, `menumaven`; by Dalexlol, PR #153).**
- **Go Here by boat: a Sim's boat trip list is cleaned up when the trip ends (`kGoHereBoatList`).** Broken without the fix and fixed with it in the repro; our save and Go Here tests passed with it on.
- **Egypt: sarcophagus mummies no longer leave a broken townie behind (`kSarcMummyNpc`).** Our Egypt save test (30 minutes, save and reload) passed with it on.
- **Walk-around footprints changed during a background route plan are replayed correctly (`[Discourage]`; by Dalexlol, PR #417, issue #408).**

### Compatibility

- **Other mods that already fix the same thing:** 24 of our fixes step aside by themselves when NRaas StoryProgression (13), NRaas GoHere (6), NRaas Consigner (3) or NRaas Woohooer (2) is installed.
- **Sims3MonoModder (S3MM):** when `Sims3MonoModder.asi` is installed, ts3native switches its script compiler, fast call path and background scoring off by itself. S3MM's profiler is **not compatible** with ts3native (it hooks the same script-engine functions and can crash depending on load order): don't use S3MM together with this release.
- **SmellyMods CC String Merge:** compatible (an offline tool that rewrites string tables while the game is closed; nothing of ours touches it). Checked statically, not run in game.
- **Apex Radiance:** tested with Apex Radiance 4.0.6 and its RTX Remix bridge (a test install that also had our pending Apex fixes). Newer Apex releases came out during release week and were not tested by us.

### Test features (off by default)

- **EXPERIMENTAL: household Sims too (`[Experimental] HouseholdToo=1`, off).** Normally the mod leaves the Sims you control on the game's own answers. With this switch your household also gets the speedups whose result looks the same (remembered answers and background scoring). Teleports, skipped or shortened routes, frozen animations, resets and save clean-ups never apply to your household, switch on or off. For testers only.
- **Sim stall sampler (`[StallWatch] Enabled=1`, off).** After 5 s without a finished simulation step, the plugin log gets the sim thread's stack, so a freeze report names where the game hung.

### Known issues

- **Faster door answers for townies' background routes are off (`[RouteSnap] DoorMemoX=-1`; by Dalexlol, PR #430).** Our test found a wrong door answer on lots with privacy doors; the fix is built and goes on in a later release once it is verified in game.
- **Apex Radiance: a rare freeze between two of Apex's own locks and the game's drawing (Apex issue #90).** Seen once in our Apex test runs (the rerun passed); Apex has a partial fix. If your game freezes with Apex, please send your `ts3native.log` and report it to Apex too.
- **Plain DXVK without Apex:** best effort. Not tested for this release; a DXVK-only problem is a known issue until someone reports it.
- **EA app:** townies you can't see are animated every frame again on the EA app (`[UnseenAnim]` off there, unlike v0.2.12 on the EA app); the next release brings it back to match Steam. If you use the RTX Remix bridge there, set `client.targetProcess = TS3.exe` in both `bridge.conf` files.

### Tested

All on this exact `ts3native.asi`, `ts3native.ini` and `ts3fixes.package` (release candidate rc-1119b), Steam 1.67, Apex Radiance with the RTX Remix bridge:

- **Release checks, 12 jobs:** Bridgeport play with S3SS and a trip, the save checks (overwrite, back to back, unpaused, in build mode, counters), the Isla Paradiso houseboat and boat-start checks, the Isla Paradiso route check for unseen townies, the stuck-Sim checks, 32 minutes of natural Isla Paradiso play, three trips with the memory give-back, the book check in a crowd, the outfit check for Sims who are gone, and the dance floor check: all passed (the trips with the memory give-back passed on a rerun the next morning; the first run missed one log line). No crash.
- **Smoke test** (Bridgeport) and the **memory churn** repro: passed.
- **Saves:** save bundles with the save-changing fixes on (Isla Paradiso and a custom-content save): passed. **Save portability:** a v0.3.0 save loads in v0.3.0, with the v0.2.12 package and in the unmodded game, and v0.2.12 and unmodded saves load in v0.3.0: all passed. Egypt sarcophagus save (30 minutes, save, reload): passed.
- **Go Here** check: passed.
- **Apex Radiance** (6 jobs: smoke, S3SS travel with memory checks, save matrix, stuck-Sim watchdog, 25 minutes of Isla Paradiso, Apex's own test town): all passed; one run was void on the Apex lock freeze above and passed on its rerun.
- Native self-test of this build: passed.
- Speed: no timing run for this release.

### Thanks

- **Dalexlol** for most of the fixes in this release and an in-game before/after test for each of them, plus the harness fixes that made our test runs more reliable.
- **loinyx** and the Apex Radiance project for the RTX Remix bridge that our tests run on, and for looking into the lock freeze.

## v0.2.12 (2026-11-13)

Fixes the rare crash on the second thread from v0.2.11, and the background thread now stops cleanly when you leave a world. Steam and the EA app 1.69.47.

### Download

- `ts3native-v0.2.12.zip` (Steam 1.67): `ts3native.asi` and `ts3native.ini`; replace both.
- `ts3fixes.package`: new in this release; replace the old one. Use it together with this `ts3native` (sha256 starts `570f8845`).
- `ts3native-ea169-v0.2.12.zip` (EA app 1.69.47, `TS3.exe`): `ts3native.asi` and `ts3native.ini`; replace both. Use the same `ts3fixes.package` as Steam. Built and tested on our EA app laptop and added to the release from there (sha256 starts `fe5b0f14`); if it is not listed yet, it follows shortly.
- The log shows `ts3native 0.36.247`.
- **Recommended setup:** [Apex Radiance](https://github.com/loinyx/Sims3-ApexRadiance) with its RTX Remix bridge, plus this release. Plain DXVK still works but is legacy: it gets one smoke test per release.

### Changed

- **The background thread stops cleanly when you leave a world.** When you travel, load another world or quit, a townie's action still being scored on the second thread now gets up to a quarter of a second to finish; if it doesn't, its result is thrown away and the game goes on. No background scoring runs again until the next world has finished loading. Before, that work could keep running while the game swapped the world out underneath it. To turn it off, set `Races=0` under `[AutShadow]` in `ts3native.ini`.
- **EA app: townies you can't see choose on the second thread there too.** On the EA app 1.69.47, v0.2.11 kept 17 kinds of townie actions on the game's main thread, because the EA app's game scripts were not in our list of checked versions. They are now (the same code as Steam's, only built differently), so in our EA test 16 of the 17 moved to the second thread, as on Steam (the last one is changed by a mod in that test setup, and Steam keeps it on the main thread too). Steam is not changed by this.

### Fixed

- **A rare crash on the second thread that scores townies' actions (issue #352, reported by Dalexlol).** When the background thread scored a townie's action that read a game date stored inside another object, it treated the date as an object and crashed reading memory that was not there (seen once in about 6 hours of a contributor's play). It now leaves such a townie to the main thread, scored exactly as in the unmodded game, and never writes to the shared date. v0.2.11 listed this crash as a known issue; if you set `Satb=0` under `[AutShadow]` as a workaround, use the new `ts3native.ini` from this release, which has `Satb=2` again.

### Known issues

- **One freeze seen once.** In one test run for v0.2.11 the game clock stopped for over a minute and the test harness closed the game. It has not happened again in later test runs, including this release's. If your game freezes, please send your `ts3native.log`.
- **Apex Radiance 3.1.1:** two crashes were seen in testing with an earlier test build. One in lot lighting is likely on Apex's side and reported to them (Apex issue #76). The other, during travel, has not come back in 6 travel runs with crash logging on this release; its cause is still open.
- **Save stays at "Saving…" after editing windows or doors** (player report, EA app): under investigation, not reproduced yet. If it happens to you, please send your `ts3native.log`.
- **EA app:** `[LauncherFix]` is not needed on the EA app: its launcher has no such wait. `[ImageGuard]` is off, as in v0.2.10 on the EA app. If you use the RTX Remix bridge, set `client.targetProcess = TS3.exe` in both `bridge.conf` files.

### Tested

All on this exact `ts3native.asi` and `ts3native.ini`, on Steam 1.67:

- 12 game test jobs with the v0.2.11 `ts3fixes.package`, 9 passed and 3 failed in the test, not in the game. Passed: Bridgeport play with S3SS and a trip, the save checks (overwrite, back to back, unpaused, in build mode, counters: 8 of 8), the Isla Paradiso houseboat check, the Isla Paradiso route check for unseen townies, the stuck-Sim check side by side (15 minutes, same answers), three trips with the memory give-back, the book check in a crowd, the outfit check for Sims who are gone, and the dance floor check. Failed: the Isla Paradiso boat check flagged a townie at the map corner (position 0,0) as stranded in the sea, a mistake in the check itself; the stuck-Sim repro tripped a test rule that is out of date (the same setup gap as in v0.2.11); and 32 minutes of natural Isla Paradiso play hit one game error the unmodded game also has (a townie getting out of a boat, `Boat.GetOutIntoWater`, the 33rd time we have seen it). No crash in any job.
- The new `ts3fixes.package` against the v0.2.11 one, 10 minutes of Bridgeport play each: both passed, the same 683 script methods checked for the second thread.
- Native self-test of this build: passed.
- Speed: no new overall speed numbers against v0.2.11; this release changes when background work stops, not how much there is.
- **Apex Radiance 3.1.1 with the RTX Remix bridge:** 6 travel runs (3 trips each) with crash logging for the travel crash: all clean, the crash logging was armed and caught nothing. That crash (seen in 1 of 4 runs on 2026-11-12) did not come back; its cause is still open. Our compatibility check against Apex 3.1.1 is unchanged (no conflict).
- **DXVK** (legacy, one smoke test per release): 10 minutes of Bridgeport play with plain DXVK, no Apex: passed, no crash. Apex Radiance with its RTX Remix bridge is the recommended setup.
- **EA app 1.69.47** (EA zip, same `ts3fixes.package`): alone (Bridgeport play, save, travel), with S3SS 1.6.3 (play and travel), with Apex Radiance 3.1.1 and the RTX Remix bridge (play and travel), and with Apex and DXVK (play): all passed, no crash, nothing turned off. The same fixes switch on as on Steam: 33 of 34 `ts3native` sections (`[LauncherFix]` is not needed on the EA app) and 71 of 75 `ts3fixes` fixes (the 4 NRaas ErrorTrap fixes stand by when ErrorTrap is not installed, as on Steam). 16 of 17 kinds of townie actions run on the second thread.

## v0.2.11 (2026-11-12)

Less work on the game's main thread, fewer crashes and fewer game errors. Steam and the EA app 1.69.47.

### Download

- `ts3native-v0.2.11.zip` (Steam 1.67): `ts3native.asi` and `ts3native.ini`; replace both.
- `ts3fixes.package`: new in this release; replace the old one. Use it together with this `ts3native`.
- `ts3native-ea169-v0.2.11.zip` (EA app 1.69.47, `TS3.exe`): `ts3native.asi` and `ts3native.ini`; replace both. Use the same `ts3fixes.package` as Steam (sha256 starts `a563cf8f`).
- The log shows `ts3native 0.36.240`.

### Changed

- **Townies you can't see choose what to do on a second thread.** Sims you don't play and can't see now get their next action from scores worked out on a second CPU thread, so the game's main thread does less: 6.4 ms less work per second in Bridgeport and 12.2 ms in Isla Paradiso, in 6 test runs per town, with no new crash or stuck Sim and no more freezes than without it. Sims in your household, the selected Sim and any Sim on screen or near your Sims still choose exactly as in the unmodded game. To turn it off, set `Unseen=0` under `[AutShadow]` in `ts3native.ini`.
- **Car and boat trips plan their next leg in the background.** When a car or boat that carries Sims needs a new route, the route search now runs on a background thread instead of making the game wait for it, and the answer is the same route the game would have found. Measured in Isla Paradiso: about 7 ms less main-thread time per second (the route search itself drops by 37.5 ms per second, but part of it comes back as waits for the background thread), with no new freezes, crashes or stuck Sims.
- **The stuck-Sim check plans its test routes in the background.** The check that finds Sims frozen in place used to plan its test route on the main thread; it now runs on the background route thread. It gives the same answers as before (checked side by side in a 15-minute test run).
- **A townie you can see waits at most 2 seconds for a route.** A route search for a Sim you don't play but can see is now cut after 2 seconds instead of 10. Sims in your household and the selected Sim keep the 10-second limit.
- **Townies you can't see skip the boat ride.** A lone townie you can't see crossing the water to another island waits the travel time and arrives, instead of planning a boat trip nobody sees; one starting on a houseboat leaves it the same way. Your household and anyone you can see still sail.
- **Visitors to your household are never cut short.** A townie you can't see who is on the way to your household (guest, date, babysitter, service Sim) plans its route in full, so your Sims don't wait on a shortcut.
- **Spring wildflowers without the freeze.** With Seasons, each spring the game tried to grow wildflowers on a lot in one go, a 0.3-1 second freeze. The tries now run one at a time over the next moments: same lots, same flowers.
- **Less memory held by old outfit textures.** The game keeps every outfit texture it ever built for a Sim until you quit, even for townies long gone from town. Now, right after each save, the textures the game's own save left out are let go: only ones no Sim in your household, no selected Sim and no other kept texture still needs, and none used in the last minute. Your saves do not change. In our tests: two long runs with saves, a reload and a vacation trip, no crash, no texture missing.
- **Memory from world loads is given back.** The game keeps the peak of its lot message memory from a world load until you quit; about 15 seconds after a load the unused part now goes back to the game (about 20-60 MB in our tests). With Apex Radiance loaded this one switches itself off, since Apex manages that memory. By Dalexlol (PR #313).
- **Crash detector for saves and travel.** One crash during a travel save was seen once in four test runs and its cause is not known yet. At each save the plugin now checks the game's outfit list before the game reads it and writes what it finds to `ts3native.log`; it only logs and changes nothing. **If the game crashes during a save or while travelling, please send your `ts3native.log`** (see "Reporting a problem" in the player guide).

### Fixed

- **Crash after travelling or changing worlds with Sims 3 Settings Setter 1.6.3 (lot streaming settings on).** S3SS 1.6.3 remembers where the camera speed threshold lives at the first world load and writes there again at every later world load, after the game has freed and reused that memory. The plugin now sends that write to the current setting instead (S3SS's setting keeps working), only for the known S3SS 1.6.3 build; any other S3SS version is left alone.
- **A rare crash on loading screens (EA bug).** When a loading screen stayed up longer than 2 seconds (travel, world load), the game read one value past the end of a small block of memory while starting the next loading picture, and crashed if that value happened to be garbage. Seen twice in test runs right after travel. The plugin now checks first, so the game gives the same answer it always did without the bad read.
- **A rare crash when the game frees a Sim's outfit (EA bug).** Seen once in a test run right after a vacation trip; an outfit kept a broken entry that the game then tried to free. The plugin now skips such an entry (a few bytes stay in memory) and writes a line to `ts3native.log`. If you see a `cell guard skipped` line there, please send us the log.
- **Your Sims' routes are no longer cut short at the start of a session.** Until ts3fixes had reported which Sims you can see, the plugin cut long route searches for every Sim, your household included, which could make a Go Here or a walk to the fridge fail. A Sim it knows nothing about yet now counts as one of yours and is never cut, and a repeated failed route of such a Sim is planned again instead of reusing the old answer.
- **Routing fallback could mix up two Sims' plans** (PR #306, by Dalexlol): while one Sim's plan was paused, its result could be applied to another Sim's plan. Each plan now keeps its own result.
- **The Steam launcher no longer stays running after you close it.** `Sims3LauncherW.exe` kept one CPU core busy after its window closed, because it waited forever for an upload of `Sims3Logs.xml` to EA's telemetry service, which no longer answers. In the launcher only, the plugin now skips that upload, so the launcher can exit. The game itself is not changed; it still writes `Sims3Logs.xml`. The launcher writes its own `ts3native.launcher.log`, so starting the launcher no longer clears the game's `ts3native.log`.
- **A book stuck in a Sim's hand (EA bug).** When reading ended at the wrong moment, the game could leave the book in the Sim's hand with nothing to put it away, and later throw an error. The book now goes to the inventory, as the game meant to do. In our test: 14 of 21 tries got stuck without the fix, 14 of 14 were fixed with it, no game errors.
- **Reading a book no longer leaks.** When a Sim stopped reading standing or sitting, the game kept the book's carry animation alive until a later memory clean-up; it is now ended at once.
- **Dance floor error (EA bug).** A Sim heading to a dance floor with a partner could throw "Collection was modified" when the list of nearby floors changed meanwhile; the game now walks a copy of that list.
- **A script error when a townie's boat is removed while they ride it (EA bug).** If a boat was deleted (for example by NRaas Overwatch's vehicle clean-up) before the game parked it at the end of a trip, the game threw an error. Parking is now skipped for a boat that no longer exists; every other park runs the game's own code. Our forced test could not make the error happen, so this fix ships on code review; it showed no new errors in the tests.
- **Leftovers of Sims who are gone.** NRaas ErrorTrap's checks, celebrity lists, ghost reactions, dream trees, Overwatch and outfit waits no longer keep or act on Sims that died or left the game. By Dalexlol (PR #324).
- **Small fixes for rare game errors.** A failed or cancelled age-up keeps the Sim's outfits. A career uniform backup no longer uncaches a new work outfit. Music buffs, buff updates, cars with no route, deferred age-ups, opportunity rewards and taxi, limo, bus and fire-truck drivers no longer throw game errors. Five of these are by Dalexlol: a Sim with no inventory yet refuses an object instead of erroring, a career skill that is not registered shows an empty name, a firework that fizzles ends cleanly, pets dropped from the adoption pools with no family are removed, and two Sims' relationship tables that came apart are joined again.

### Known issues

- **A rare crash on the second thread that scores townies' actions (issue #352).** Seen once in about 6 hours of a contributor's test runs: an access violation in the background thread that scores what townies do next. Workaround if it hits you: in `ts3native.ini`, under `[AutShadow]`, change `Satb=2` to `Satb=0` (this also gives up part of the speed-up from the first item under "Changed"). The fix is built and comes in the next release after game testing.
- **One freeze seen once.** In one test run the game clock stopped for over a minute and the test harness closed the game. It did not happen again in about 13 later runs. If your game freezes, please send your `ts3native.log`.
- **Apex Radiance 3.1.1:** one crash in lot lighting was seen in testing with a newer test build (not this release); likely on Apex's side, reported to them.
- **EA app:** `[LauncherFix]` is not needed on the EA app: its launcher has no such wait. `[AutShadow]` keeps 17 definitions on the main thread on the EA app: 11 EA 1.69 script methods differ from the checked builds, so a safety guard keeps them there. `[ImageGuard]` is off, as in v0.2.10.

### Tested

All on this exact `ts3native.asi`, `ts3native.ini` and `ts3fixes.package`, on Steam 1.67:

- 12 game test jobs, 11 passed and one failed in its own setup. Passed: Bridgeport play with S3SS and a trip, the save checks (overwrite, back to back, unpaused, in build mode, counters: 8 of 8), two Isla Paradiso boat checks, the Isla Paradiso route check for unseen townies, the stuck-Sim check side by side (15 minutes, same answers), 32 minutes of natural Isla Paradiso play, three trips with the memory give-back, the book check in a crowd, the outfit check for Sims who are gone, and the dance floor check (its first try hung while the game loaded the world, in the game's own file-lock code, and the retry passed). The failed one is the stuck-Sim repro: its test Sim was not standing when the check ran, so the check never judged him; no crash and no game error, and it fails the same way with and without Apex Radiance.
- Native self-test of this build: passed.
- Speed: the night timing runs for this build were not valid (other programs used too much CPU), so this release has no new overall speed numbers against v0.2.10; the numbers above come from each change's own test runs.
- **Apex Radiance 3.1.1:** checked by reading both mods side by side: no conflict. Apex 3.1.1 fixes the same loading-screen bug as ours; ours is installed first and Apex then turns its own copy off, so the game behaves as with ours alone. In the game with Apex 3.1.1 (with DXVK and with the RTX Remix bridge): 4 of 4 test runs passed, including three trips each.
- **EA app 1.69.47** (same `ts3native.asi` and `ts3native.ini` as the zip): alone (play and save checks, three travel checks), with S3SS 1.6.3 (smoke, travel), with Apex Radiance 3.1.1 and DXVK, with Apex, S3SS and DXVK, and with Apex and the RTX Remix bridge (`client.targetProcess = TS3.exe` in both `bridge.conf`): all passed, no crash. The Apex and DXVK loads are smoke and travel only. Native self-checks: 33 of 33 on-sections and 73 of 73 `ts3fixes` switches on. No timing numbers for the EA app.

## v0.2.10 (2026-11-07)

Hotfix on top of v0.2.9, Steam and the EA app 1.69.47. The stove and fridge bug below was ours, and this fix is Blastorix's (Discord): he reported it and his test logs found the cause.

**EA app:** `ts3native-ea169-v0.2.10.zip` (EA app 1.69.47): `ts3native.asi` and `ts3native.ini`; replace both. It has the same stove and fridge fix as the Steam build. Kitchens already blocked by v0.2.8 or v0.2.9 clear when you reload your save.

### Download

- `ts3native-v0.2.10.zip` (Steam): `ts3native.asi` and `ts3native.ini`; replace both.
- `ts3fixes.package`: the same file as v0.2.9. If you have that one, keep it.
- The log shows `ts3native 0.36.168e`.

### Fixed

- **Stoves and fridges that can no longer be used.** Since v0.2.8, an object removed or moved while a background route was running could leave an invisible blocker behind where it stood. Your Sims, and every other Sim, could then keep failing to reach the stove, oven or fridge next to it. Blockers no longer stay behind. Report and fix: Blastorix (Discord).
- **Sims walking off right after a step at the stove.** Right after finishing a step at the stove, a Sim could fail one route and walk off somewhere else, even outside, then come back. Routes now wait until the game has finished removing what that step left behind. Reported by Blastorix (Discord).
- **Kitchens that are already blocked.** Blockers left by v0.2.8 or v0.2.9 clear when you reload your save. If a stove or fridge is still blocked after a reload, please report it with your `ts3native.log`.

### Tested

- The stove, oven, fridge repro ran on the development build with the same fix: with the fix off, 29 of 40 tries left a blocker and the route failed; with it on, 0 of 40.
- The walk-off repro ran on a test build with the same fix: with the fix off, 14 of 14 tries failed; with it on, 0 of 16.
- Smoke test of this exact build: Bridgeport world, 5 minutes, no crash, no hang.
- Repeat test on this build: 50 stove cycles in a row, 47 reached the oven, no crash, no blocker left behind.
- `selftest-all`: 191 passed, 5 skipped (they need game files).

## v0.2.9 (2026-11-07)

Hotfix on top of v0.2.8, Steam and the EA app 1.69.47: same fixes, same switches.

### Download

- `ts3fixes.package`: new in this release, the same file for Steam and the EA app. Replace it together with the files below: the new routing behaviour needs both.
- `ts3native-v0.2.9.zip` (Steam): `ts3native.asi` and `ts3native.ini`; replace both.
- `ts3native-ea169-v0.2.9.zip` (EA app 1.69.47): `ts3native.asi` and `ts3native.ini`; replace both.
- Both logs show `ts3native 0.36.168c`; the EA log also shows `release: v0.2.9 EA`.

### Fixed

- **Your Sims saying they can't get there on their own lot.** To stop long routes from freezing the game, v0.2.8 gave up on a route after a fraction of a second, and that also hit the Sims you are playing or looking at. Go Here, the toilet, the fridge or leaving for work could fail on a path that exists. Sims in your household, their pets and their cars, and Sims you can see, now get all the time they need. Sims you can't see keep the short limit, so a busy town stays smooth.
- **Your Sims being reset after repeated route failures.** The game's route watchdog no longer resets anyone in your household.
- **Off-screen household Sims skipping animation updates.** They always animate at the full rate now.
- **Off-screen household animation fix now works in the default setup.** It no longer needs an extra setting to be switched on.
- **Crash after the game ran out of memory on a long play session.** The game's script memory could keep growing while large free blocks sat unused, until nothing was left. It now reuses those blocks first.

### Changed

- **A very long route by a Sim you can see can pause the game for a moment.** That is the price of the fix above, and it is how the unmodded game behaves. A route that runs for 10 seconds is stopped, so a broken route can't hang the game. Both limits are in `ts3native.ini`: `KdExemptSeen` and `KdSeenCeilMs`.
- **Better logs for route problems.** `ts3native.log` now says which route failed and why, so a bug report needs only the log. The lines stay small and limited in number.

### Tested

- Steam smoke test: 3 of 3 passed (Base Game, Island Paradise and Sunset Valley worlds, about 7 minutes each, no crash; log shows `ts3native 0.36.168c`).
- The household route-cut and animation-hold proofs ran on the development build with the same fixes, in repro runs: 0 route cuts on household or visible Sims with the fix on, and the held-animation table works.
- EA app smoke test: 3 of 3 passed, no crash. No timing numbers for the EA app.
- `selftest-all`: 196 passed.

### Known issues

- A stove placed behind a wall can leave a Sim with no path to it. One player report; the cause is not found yet, we are investigating.

## v0.2.8 (2026-11-06)

One release for Steam and the EA app 1.69.47: same source, same fixes, same switches. It is bigger than a hotfix: besides the crash fixes it turns on newer routing changes on both versions. They were tested for stability, not for speed. Thanks to Dalexlol (GitHub `alexvixell35-stack`) for PRs #212 and #271 and the other fixes imported in #272.

### Download

- `ts3fixes.package`: unchanged from v0.2.6, the same file for Steam and the EA app (sha256 starts `302c33cf`).
- `ts3native-v0.2.8.zip` (Steam): `ts3native.asi` and `ts3native.ini`; replace both.
- `ts3native-ea169-v0.2.8.zip` (EA app 1.69.47): `ts3native.asi` and `ts3native.ini`; replace both.
- Both logs show `ts3native 0.36.168b`; the EA log also shows `release: v0.2.8 EA`.

### Fixed

- **Error 12 on every save of an Isla Paradiso world.** A lot with no world grid point at its centre (a lot made in Edit Town, or a save started on another version of the world) never finished its routing setup, and that made every save of the world fail. Such a lot now finishes its setup the way the game does for a lot with nothing to connect. Thanks to Dalexlol.
- **Sim thumbnail render reading past the end of a pose.** When a Sim's thumbnail was drawn with a pose that had fewer bones than the Sim, the game read memory past the pose. That pose is now skipped, as the game already does for a model with no pose. This is aimed at one crash seen in old saves; that it stops that crash is not proven yet. Thanks to Dalexlol.
- **Sim thumbnail render reading a released pose, and custom-content meshes that name a bone that doesn't exist.** Two more fixes for crashes in the game's own code. Thanks to Dalexlol.
- **Crash when a Sim's texture can't be created.** The game used a texture that was never made. That Sim's combined texture is now skipped instead of crashing.

### Changed

- **Newer routing changes are on.** Many of the game's checks, such as steering, footsteps, doors and placing objects, now read a safe copy of the routing data instead of waiting on route work.
- **Threads the game starts itself reserve less address space.**

### Tested

- Steam: tested 11-06 on one machine: 10 minute runs on Isla Paradiso (twice), Bridgeport and Sunset Valley, and three saves on Isla Paradiso. No crash, no hang.
- EA app: tested 11-06 on the EA app 1.69.47, on one machine with an Intel integrated GPU and a small mod set: the texture crash repro with the fix off and on, a 10 minute run with a save and a clean quit, and 10 minutes with a patched Apex Radiance 2.17.1.

### Known

- This release was checked for crashes, not timed. Hitches were not measured.
- The texture crash fix was run against its crash repro on the EA app only.
- When a Sim's texture can't be created, how that Sim looks hasn't been checked.
- Script fixes that came after v0.2.6 are not in this release, because `ts3fixes.package` is unchanged.
- EA: tested on one machine with a small mod set, not a big custom content folder. Not tested with the public Apex Radiance 2.18.x.
- EA: each session may log one harmless handled error in EA launcher memory (+0x67CC2).
- EA: with Apex Radiance the log shows handled errors inside Apex. Apex confirmed one and plans a fix.
- EA: the log can show two handled errors at exit. The game quits normally.
- EA: one change for Sims you can't see, cheaper walking steps, stays off until it has been run on the EA version.

## v0.2.7 (2026-11-05)

The **EA app 1.69.47** version is now available. The Steam files are unchanged from v0.2.6.

### Download

- `ts3fixes.package`: unchanged from v0.2.6.
- `ts3native-v0.2.7.zip` (Steam): `ts3native.asi` and `ts3native.ini`, unchanged from v0.2.6.
- `ts3native-ea169-v0.2.7.zip` (EA app 1.69.47): `ts3native.asi` and `ts3native.ini`; replace both. Install steps: docs/PLAYERS.md, section "EA app version (1.69.47)".

### EA app build

- Made from the ea169-port branch at 703cd87, tested 11-03 on one machine, not retested with the v0.2.6 `ts3fixes.package`.
- Tested: 18 of 18 runs passed on the EA app 1.69.47 (8 start-up checks + 10 full play-test jobs), plus a 10-job vanilla harness baseline.
- Known issues (EA): MemDiag self-test fails (Light off); FootprintIndex 4 unmatched (off); WorldImage off (unmapped); benign handled AV in EA launcher memory (+0x67CC2); tested on one machine (Intel Xe iGPU, slim Mods), heavy CC only on Steam; ImageGuard off.

## v0.2.6 (2026-11-05)

Hotfix: **the game froze and crashed on the fifth Power Cell** (Into the Future), and objects were destroyed without their own cleanup (v0.2.0 to v0.2.5, everyone). This release is a static fix: it comes from reading the game's code and has not been run in the game yet. Thanks to u/IntelligentMight1124, whose report and logs found it.

### Download

- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` and replace the old one.
- `ts3native.asi` and `ts3native.ini` are unchanged from v0.2.5; you only need the zip if you don't have v0.2.5 yet.

### Fixed

- **No more freeze and crash on the fifth Power Cell.** A hook of ours, which only collected memory statistics, turned off a step of the game's object cleanup. The game's Power Cell loop then never ended, used up memory and crashed. The hook is gone.
- **Objects get their full cleanup again.** The same hook affected every object the game destroys: an object's own cleanup was skipped, such as leaving an inventory, destroying what it holds, or a Sim's own cleanup. This can have caused leftover references in saves played on v0.2.0 to v0.2.5. Tools like NRaas ErrorTrap may report and clean up some of these once.
- **Three smaller hooks removed for the same reason**, each of which skipped the game's special versions of a method:
  - Rabbit hole doors: Into the Future buildings, hideouts and a few others now animate their own doors again. This takes back the v0.2.5 fix for a door that can't open (issue #167) until it is rebuilt, so a Sim can again fail to go in on such a door.
  - Service Sims: the Grim Reaper, the time traveler and resort staff are picked by their own rules again.
  - Returning from a trip: saved progress of opportunity counters is restored in full again.

## v0.2.5 (2026-11-05)

The speed changes in this release are not timed as a set. What was checked on the release build: a back-to-back run on Bridgeport against v0.2.4 showed no regression (+1.9% iterations per second, inside the 4.4% spread between repeat runs; the machine was not quiet enough for this to count as formal timing evidence), and short smoke runs on Sunset Valley and Isla Paradiso passed.

### Download

- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` and replace the old one.
- `ts3native-v0.2.5.zip` (Steam) or `ts3native-ea169-v0.2.5.zip` (EA app): `ts3native.asi` and `ts3native.ini`; replace both.

### Faster

- **Sims you can't see cost less to animate.** For a Sim the camera cannot see, the game now updates its body pose every few frames instead of every frame, with the skipped time added in, so nothing is lost. Sims you can see, Sims near them and Sims near your household always update every frame. On by default (`[UnseenAnim] Enabled=1`, `CapPasses=4`; objects stay as before).
- **Cheaper held-action check** (PR #245, by Dalexlol): the check for held actions walked every object in the world every few ticks; it now walks only the list of Sims, which the reporter measured at about 5% of the main thread on a 14,500-object save (issue #156; their number, not ours). On by default.
- **One "can the player see it?" answer per object per frame.** Several of our speed-ups ask whether you can see a Sim or object; they now share one answer per frame instead of each asking the game again. On by default (`[UnseenTable] Enabled=1`). The speed-up above builds on it.

### Fixed

- **Rare memory runaway at game start.** The game's script memory manager avoids placing big blocks on memory pages that look in use, and how picky it is grows with the heap size. With our larger start heap it could refuse one big start-up file again and again and keep asking Windows for more memory instead of cleaning up, until the 32-bit game ran out of address space and crashed (seen on the EA app 1.69 version in about 4 of 24 launches; never seen on Steam, but the same code is there). Now it is lenient at start-up, at the main menu and on every loading screen, and goes back to the game's own rule once your world is loaded, so long play sessions are unchanged. `[GC] BlackListCapKB=1024` in `ts3native.ini` (0 = off). Tested on Steam: start-ups, 6 save/reload cycles with and without it, travel and normal play, all passed. Found and fixed on the EA app port (PR #238).
- **No more crash from custom-content meshes without a material** (issue #80): a hair or clothing mesh made from a morph mesh crashed the game while it built a Sim. That part is now left out at that distance instead. On by default (`[EaCrashFixes] GeomNoMaterial=1`).
- **Isla Paradiso routing crash** (issues #132, #136): on by default (`[EaCrashFixes] WorldAStarRefs=1`, `PortalFlagRefs=1`).

- **Paired socials no longer fail with "cannot go there"** (Show Off Badges and other two-Sim socials that set up a spot first): with async routing the partner Sim could plan its walk before the spot existed. Plans now stay synchronous while that spot is being set up (switch `asyncjigsync`, on by default). On v0.2.4, set `Enabled=0` under `[RouteAsync]` in `ts3native.ini` as a workaround.
- **Rabbit hole doors no longer block Sims** (issue #167): a rabbit hole door the animation can't open no longer stops the Sim from going in. Found by Dalexlol. On by default (switch `rabbitholedoor`).
- **Saves with a removed service no longer break services** (issue #164): when a save holds a service whose mod or pack is gone, the maid, mail carrier, repairman and other services kept failing. The broken entry is now skipped. Found by Dalexlol. On by default (switch `nullservice`).

### Test features (off, opt-in)

- **Walking Sims re-check (test feature, off).** The game re-checks every animated object several times per frame for walking Sims; with `Enabled=1` under `[UnseenRootMotion]` in `ts3native.ini` (`Mode=1`, `Shortlist=1` are preset) it re-checks only the ones that are actually walking, same calls in the same order. Off in this release until we have a clean measurement.
- **Smaller save files (SaveSlim, test feature, keep backups).** Every time a Sim leaves a lot, the game stores a new copy of that Sim's outfits in your save and never throws the old copy away, so long-played saves keep growing. With `Enabled=1` under `[SaveSlim]` in `ts3native.ini` (needs `[SaveWrite] Enabled=1`), after each normal save a background job rewrites the save's outfit store without the wasted space and, in `Mode=2` (the default), without outfit copies that nothing in the save uses any more. It checks the new file byte for byte before it replaces the old one; if anything goes wrong, your save stays exactly as the game wrote it. The file from before each rewrite is kept in `Documents\Electronic Arts\The Sims 3\SaveSlimBackup\<save name>.preslim\` (only the newest one), so an outfit that was dropped by mistake can be restored. `Mode=0` only measures and writes nothing. Tested: 12 of 12 runs passed over 4 saves (Bridgeport, Bridgeport with lots of custom content, a 2+ year NRaas save, Moonlight Falls), in Mode 0, Mode 2 and save-then-reload runs. By Dalexlol (PR #122). It changes your save files: copy your saves before you try it.

### Known issues

- **Tiny UI Fix is not supported yet in this release:** with it installed, the Mono speed-up (AutShadow) may switch itself off. The game still works; you just don't get that speed-up. Found by Dalexlol.

## v0.2.4 (2026-10-29)

Hotfix: **the Play arrow in the family picker grayed out and the family never loaded** (v0.2.0 to v0.2.3, for anyone who starts a family from the picker).

### Download

- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` and replace the old one.
- `ts3native-v0.2.4.zip`: the same `ts3native.asi` and `ts3native.ini` as v0.2.0; you only need it if you don't have v0.2.x yet.

### Fixed

- **Play loads your family again.** The game only runs Play when no other interface work is pending, and it counted our mod's background tasks as pending interface work, so Play waited forever. Our tasks no longer count. The same applies to Play after importing a family or returning from university, and to placing a moved lot in Edit Town.
- If Play ever does nothing for 10 seconds, the mod starts the family itself and turns the buttons back on (safety net).
- `ts3native.log` names what holds Play back, if anything ever does again (`play:` lines).

## v0.2.3 (2026-10-29)

Diagnostics hotfix: better problem reports for starting a family. No gameplay changes from v0.2.2.

### Download

- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` and replace the old one.
- `ts3native-v0.2.3.zip`: the same `ts3native.asi` and `ts3native.ini` as v0.2.0; you only need it if you don't have v0.2.x yet.

### What's new

- **`ts3native.log` now records what you do and when the family starts:** each switch between the family picker, live mode, Build, Buy, Create a Sim and Edit Town, the active family, and, when you press Play, whether the family started (checked every 5 seconds for a minute, naming any Sim that is still busy). If a family ever fails to load, send us that file and we can see exactly where it stopped.
- Logging only: a few short lines per mode change, nothing per frame.

## v0.2.2 (2026-10-29)

Hotfix: **families could not be loaded** with v0.2.0 / v0.2.1 on some setups (the Play arrow grays out and nothing happens).

### Download

- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` and replace the old one.
- `ts3native-v0.2.2.zip`: the same `ts3native.asi` and `ts3native.ini` as v0.2.0; you only need it if you don't have v0.2.0 yet.

### Fixed

- **Loading a family works again.** Our off-screen hitch guard could keep a Sim waiting while the game was paused (for example in the family picker), and the game then waited for that Sim forever. The guard now notices right away when the game is paused or the family is being started.
- Includes the v0.2.1 fix for simler90's nightly jobs.

## v0.2.1 (2026-10-29)

Hotfix for players with **simler90's Gameplay Systems Core Mod**.

### Download

- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` and replace the old one.
- `ts3native-v0.2.1.zip`: the same `ts3native.asi` and `ts3native.ini` as v0.2.0; you only need it if you don't have v0.2.0 yet.

### Fixed

- **simler90's nightly jobs run again.** simler90's core mod adds its own jobs to the game's 3 AM cleanup (aging up homeless pets and young townies, restoring missing household members, turning off noisy electronics, sending young Sims home). v0.2.0 split that cleanup into small steps but skipped simler90's jobs. v0.2.1 runs them again, inside the split-up cleanup. Tested with simler90 UPDATE242.
- Nothing changes for players without simler90.

## v0.2.0 (2026-10-28)

Routing release: fewer of the long "everyone stops" freezes when Sims plan their walks. Technical notes: [v0.2.0 developer notes](https://github.com/rodneypantonial/sims3-modernization/blob/v0.2.0/docs/release-notes/v0.2.0-dev.md).

### Download

- `ts3native-v0.2.0.zip`: put `ts3native.asi` and `ts3native.ini` in `The Sims 3\Game\Bin\` and replace the old ones. You still need an ASI loader, as before (see "How to install" below).
- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` and replace the old one. Both files must come from this release.

### What's new

- **Time limits on route planning.** A Sim looking for a path that does not exist no longer holds up the whole game for seconds: plans that run too long end early with the game's own "can't get there" answer.
- **Hitch guard for Sims you can't see.** When an off-screen Sim's route goes wrong, the game no longer freezes waiting for it; the Sim gets a short cut or is moved along.
- **Nightly chores in small steps.** The game's 3 AM venue cleanup, the pet adoption pool and midnight relationship decay now run over many frames instead of one frozen frame. NRaas Overwatch's nightly stuck-Sim check is split up too.
- **Crash fix.** A rare crash where the game's script engine cleared more memory than it should.

### Results (our test saves, autopilot play, 10-15 minute loads)

Cells: no fixes -> v0.1.5 -> **v0.2.0**.

| | Bridgeport | Sunset Valley | Isla Paradiso |
|---|---|---|---|
| freezes of 300 ms or longer, per 10 minutes | 4.8 -> 5.0 -> **0.0** | 13.7 -> 4.3 -> **5.8** | 93.9 -> 20.0 -> **13.1** |
| sim iterations per second | 59.3 -> 56.9 -> n/a | 91.3 -> 73.2 -> **87.7** | 63.2 -> 65.8 -> **73.0** |
| p99 sim step | 79 -> 79 -> **84 ms** | 59 -> 67 -> **57 ms** | 168 -> 105 -> **107 ms** |

v0.2.0 numbers are the mean of several loads (Isla Paradiso 9, Sunset Valley 4, Bridgeport 1); v0.1.5 and no-fixes are one load each, so small differences are within noise. The Bridgeport v0.2.0 load ran with our profiler's samplers on, which slow the game, so its speed is left out.

### Good to know

- Your saves are not changed by installing or removing this release. As always, back up your saves first.
- Upgrading: replace both files; use the new `ts3native.ini` (the new features are switched on there).
- The guard's part for Build/Buy edge cases ships switched off and comes in v0.2.1.

## v0.1.6 (2026-10-25)

Hotfix: `ts3native.log` now tells us what we need to help you. No gameplay changes: same fixes, same settings as v0.1.5.

**You don't need to change any settings.** Install the two files below and play. Technical notes: [v0.1.6 developer notes](https://github.com/rodneypantonial/sims3-modernization/blob/v0.1.6/docs/release-notes/v0.1.6-dev.md).

### Download

- `ts3native-v0.1.6.zip`: put `ts3native.asi` and `ts3native.ini` in `The Sims 3\Game\Bin\` and replace the old ones. You still need an ASI loader, as before (see "How to install" below).
- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` and replace the old one. Both files must come from this release.

### What's new

- **Better problem reports.** If something goes wrong (a save that never finishes, a freeze, a slowdown), close the game and send us `Game\Bin\ts3native.log` (GitHub issue or Discord) before you start the game again: every start writes a new one. The log now shows:
  - which version you run and how the game is installed, which other plugins sit next to the game (for example DXVK or other ASI mods), your graphics card, and how many mods and script mods you have (file names only);
  - how big your world is when it loads (lots, households, Sims, objects) and which of our settings are on;
  - for every save, each step of the save as it happens, what it waits for, and a line every 5 seconds while a save is still running. A save that gets stuck now shows where.
- **Privacy.** The log holds file names, never the folders they sit in, your Windows user name or your PC's name. Nothing is sent anywhere: you decide whether to send the file. Open it in Notepad to check before you send it.
- **Logging only.** It writes a few lines at start, when a world loads and when you save; nothing per frame. To switch it off, set `Enabled=0` under `[UserDiag]` in `ts3native.ini`.
- **Memory line (on).** Every 5 minutes of play the log gets one short line of memory numbers (`[MemDiag] Light=1`), so an Error 12 report already shows how the memory filled up. Logging only.
- **Error 12 report (test feature, off).** If you get Error 12 often, set `AllocSites=1` under `[MemDiag]` in `ts3native.ini`, play until it happens, and send us the log with `node report-crash.ts --memory` (it removes paths, names and emails and replaces your package file names with ids unless you add `--names`, shows you everything and asks first). It shows what filled the memory and whether our mod had a part in it. Its cost is still being measured: switch it off again after you sent the report. Off by itself when Apex Radiance is installed. See "Error 12 report" in the player notes.

### Good to know

- Your saves are not changed by installing or removing this release. As always, back up your saves first.
- Upgrading from v0.1.5: replace both files. The new `ts3native.ini` has the same settings as v0.1.5 plus the `[UserDiag]` section; a v0.1.5 `ts3native.ini` also works (the new log lines are then on by default).

### Tested

On the final build, because the new log lines sit on the save path: saving in many situations and reloading the saves in Bridgeport and Isla Paradiso (10 of 10 save tests passed; one earlier Isla Paradiso run failed its reload check on a game script error in a wedding clean-up that our mods do not touch, and the rerun passed); one save in an Isla Paradiso game 13 days in (passed); a trip to France and back with saves on the way (passed); saving twice, reloading and saving again with Apex Radiance v2.15.5 installed (passed, all saves finished in about 8 seconds); short play in Isla Paradiso (passed); the new log lines checked for content and privacy (passed). 8 of 9 test runs passed, no crashes.

Not tested: autosaves with NRaas Saver. Our test could not make Saver autosave during the run, so this case says nothing either way; the fix of the test is in progress. v0.1.6 changes nothing in how saving works, only what the log writes about it.

## v0.1.5 (2026-10-24)

Fewer freezes in the situations that caused the worst ones: Sims getting off boats, crowds, the game's 3 AM stuck-Sim check, NRaas Overwatch's nightly clean-up and NRaas ErrorTrap right after loading. Plus a crash fix. In everyday play it feels about the same as v0.1.4, which already had far fewer hitches than the unmodded game (in Isla Paradiso about 20 instead of about 94 freezes of a third of a second or longer per 10 minutes).

**You don't need to change any settings.** Install the two files below and play. The `ts3native.ini` file comes set up; its settings are for testers and developers only (technical notes: [v0.1.5 developer notes](https://github.com/rodneypantonial/sims3-modernization/blob/HEAD/docs/release-notes/v0.1.5-dev.md)).

### Download

- `ts3native-v0.1.5.zip`: put `ts3native.asi` and `ts3native.ini` in `The Sims 3\Game\Bin\` and replace the old ones. **Use the new `ts3native.ini`**: the old one keeps the new fixes off. You still need an ASI loader, as before (see "How to install" below).
- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` and replace the old one. Both files must come from this release.

### What's better

- **No more 8-second freeze when Sims get off boats in Isla Paradiso.** When a Sim or an object moved while the game was planning a route in the background, the game sometimes stood still until the plan was done. In our boat test that was one freeze of 8.3 seconds; now there is none.
- **Fewer short freezes in crowds.** When many Sims look around them while a route is being planned, the game waits less.
- **The 3 AM stuck-Sim check no longer freezes the game.** Every night the game checks which Sims are stuck and plans new routes for them, all at once. That now happens one Sim at a time. In our test the worst freeze went from 1.2 seconds to under 0.15 seconds.
- **NRaas Overwatch: the nightly clean-up freeze is gone.** If you use Overwatch, its nightly clean-up now runs its jobs one after another instead of all in the same moment. In our test the worst freeze went from 0.3 seconds to 0.1 seconds.
- **NRaas ErrorTrap: no hitch right after loading a save.** If you use ErrorTrap, the check it runs a moment after every load is spread out (worst freeze 0.28 seconds down to 0.06 in our test).

### Fixed

- **A rare crash near water.** With background route planning on, the game could crash when it looked for a spot on the shore (for example a Sim getting off a boat in Isla Paradiso) at the same moment a route was being planned. Fixed and checked in two long test runs without a crash.

### Good to know

- The game does slightly fewer simulation steps per second than without mods, the same as v0.1.4. You won't see this: the clock runs at the speed you pick, and what you see is fewer and shorter hitches.
- Your saves are not changed by installing or removing this release. As always, back up your saves first.

### Tested

On the final build: play in Bridgeport, Isla Paradiso and Sunset Valley; saving in many situations and reloading the saves; a trip to France and back; each new fix forced on in its test scenario; all fixes off versus on in the same scenarios; water and boat scenarios; and two 45-minute play sessions. 27 of 27 tests passed, no crashes.

Still to do: in Sunset Valley the game can still freeze for a second or more now and then (in our 45-minute test: 4 times, the longest 3.6 seconds). v0.1.4 does the same; it comes from route plans the game still makes on its main loop for one Sim on behalf of another. That is the main target of the next release.

## v0.1.4 (2026-10-20)

Background route planning: Sims plan their walks and drives on a second CPU core while the game keeps running.

### Download

- `ts3native-v0.1.4.zip`: put `ts3native.asi` and `ts3native.ini` in `The Sims 3\Game\Bin\` (replace the v0.1.3 files; **use the new `ts3native.ini`**, the old one keeps background routing off). Needs an ASI loader, as before. Built as ts3native 0.36.0.
- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` (replace the v0.1.3 file). Background routing needs this package: it is what hands a Sim's route plan to `ts3native`. Its settings are the same as v0.1.3 (no default changed).

### New in `ts3native` (on by default)

- **Route planning in the background (`[RouteAsync]`, with `[RouteGate]` `Sites=1` `Enforce=1` and `[Discourage]`).** When a Sim plans a route from its own task, the game's own planner now runs on a worker thread while the simulation goes on; the Sim waits tick by tick for its answer. Routing locks keep the main thread off the routing data while a plan runs (`[RouteGate]`), and discourage-area changes made during a plan are applied in order right after it (`[Discourage]`, design D with the D-X destroy and dead-object fixes). Measured on Bridgeport, same build, seeded 10-minute runs, async on vs off: simulation time spent on routing **119 -> 50 ms/s**, **+10-12% simulation iterations/s**, **-17% hitches**; the worst hitches (p99) unchanged within noise (PLAN.md "Async routing (H6) state"; runs: `docs/data/results/2026-10-16-queue-h6-m1.md`, `docs/data/results/2026-10-17-queue-h6-m1.md`; realistic test environment env-off/env-on pairs for Bridgeport and Isla Paradiso: `docs/data/results/2026-10-17-queue-clean-night.md`, build 50bb1d4, jobs `bp-env-off`, `bp-env-on`, `ip-env-on`, `ip-env-off`, all PASS). Replans (`[RouteAsync] Kinds`) stay on the main thread. To turn it off: `[RouteAsync] Enabled=0`.
- **Already on since earlier builds, now listed:** `[LotRemoveGuard]` (flushes a lot's deferred footprint removals before the game walks them; prevents a crash at `0x63576A`) and `[OptsInit]` (the route planner's search options start at 0 instead of stale stack values; fixes an uninitialised read in the game).

### Shipped but off (switches for testers)

- **Routing snapshot (`[RouteSnap]`, P3/P4 copy, P5 / P5b / P5c answers).** The code is in the build; `ts3native.ini` keeps `Enabled=0`, `Mode=0`, `Lots=none`. It is not part of the measured gains above and has not passed the release checks; turn it on only to help test, with backups.
- Every other experimental section stays off as in v0.1.3 and the list below: `[ThreadStack]`, `[AutShadow]`, `[MonoThread]`, `[WorldImage]`, `[SteerRO]`, `[SlotEnabledRO]`, `[LotFrontDoorRO]`, `[ObstructedRO]`, `[RouteCache]`, `[RouteWorker]`, `[RouteBudget]`, `[Alloc]` and the rest.

### Tests (release validation, `tools/harness/queues/release-validate.json`)

Results: `docs/data/results/2026-10-20-queue-release-validate.md`. All jobs on the release build (sha256 in `docs/RELEASE.md`) with the release `ts3native.ini`, no per-job overrides; the save matrix runs the fixes as shipped (`--fixes shipped`).

| Group | Jobs | Cases | Result |
|---|---|---|---|
| Play, crash-free (12 min seeded) | 3 | Bridgeport, Isla Paradiso, Sunset Valley | 3/3 PASS (BP 16,608 background plans, 0 watchdogs, 0 stuck Sims) |
| Saves | 3 | Bridgeport, Sunset Valley, Isla Paradiso: 15 saves each with background routing on | 45/45 saves written (result 0); 3/3 reloads PASS (one save per world made unpaused with background routing on, loaded and played 3 min: `docs/data/results/2026-10-20-queue-release-reload.md`). No save code changed since v0.1.3, so the full save matrix was not rerun |
| Travel round trips + travel save | 6 | France, China, Egypt, University, Future (queued and direct start) | 4/6 PASS; Future: both trips arrived without a crash, the harness could not queue the trip home (known harness gap, not a game fault) |
| Rare routing scenarios (docs/117) | 21 | winter pond, thunderstorm, full moon werewolf, route bits, ghost walk, occult walks, death walk, big crowd, IP water, world walk (University, France), owned vehicles, stroller, horse ride, zombies, broom flight | 20/21 PASS, 0 crashes; stroller: the harness could not create a stroller object (setup step, not a game fault) |

33 jobs run: 27 PASS, 0 crashes. Failures are harness-side only (Future trip home x2, stroller setup) plus the 3 earlier save-matrix jobs that could not switch experimental save fixes (replaced by the saves row).

### Recommended setting (optional)

- **NRaas Overwatch: turn off "Clean up Inventory".** Once per game day Overwatch's nightly cleanup looks up the name of every inventory item and the game freezes for about half a second (docs/96). In game: City Hall > NRaas > Overwatch > Settings > Clean up Inventory = off. For new saves the installer entry `overwatch-no-invcleanup` sets it. Trade-off: broken or orphaned inventory items are no longer removed. Not yet measured; see queue job `bp-overwatch-cleanup-ab`.

### New in `ts3fixes` (experimental, off by default)

- **SafeSpot placement reuse (`kSafeSpotReuse`, switch `safespotreuse`).** A townie placed by a trip shortcut at a spot already verified on that lot no longer runs another native placement search (`FindGoodLocation`, up to five per child at the Isla Paradiso school run); it gets the spot and facing stored from the first search while the spot's cached routability verdict holds. Experimental: off in the tuning; not tested in a live game yet and no gain is claimed (queue job `ip-safespot-ab`).
- **Spring wildflowers without the hitch (`kWildflowerTask`, switch `wildflowertask`).** With Seasons, each spring the game grows wildflowers on up to ~32 lots, one lot per sim hour, and tries up to 20 spots per lot inside one alarm call: 0.3-1 s freezes (docs/110). With this on the tries run one per sim tick in their own task: same lots, flowers, try limit and outcome; a flower may appear a fraction of a second later. A save while a try is pending drops that one flower. A measure mode (`wildflowerprobe`) logs tries and times per fire without changing anything. Experimental: off in the tuning; not tested in a live game yet and no gain is claimed (queue `wildflower.json`).
- **Door lock table for background routing (`kDoorMirror`, switch `doormirror`).** Groundwork for answering door locks without asking the game's scripts during a route search (docs/105 §10.5): ts3fixes keeps a per-lot table of every door's lock settings and marks a lot out of date when a door's lock is imported (placing a lot from the library or bin). At each route plan, the start and goal lots' tables are sent to ts3native's routing snapshot when its copy is out of date. ts3native does not use them in route searches yet, so this changes nothing in play. Off by default.

### New in `ts3native` (experimental, off by default)

- **Routing snapshot shadow, part A (`[RouteSnap] Mode=1`, test builds only).** Step P4 of the planned routing snapshot (docs/94 §18): after a background route job finishes, the route thread can plan the same request again on a private copy of the routing data and compare the two answers; the game's own answer is always the one used. Since 0.29.0 the copy is the routing snapshot lot copy below (`Lots=replay`), brought to the moment each background plan starts (docs/94 §21); since the private pools build below the copy no longer shares the game's memory pools. Off in `ts3native.ini` (`Mode=0`).
- **Private memory pools for the routing snapshot (`[RouteSnap] Lots=replay`, test builds only).** The game's routing quadtree and map memory pools have no lock, and many game paths use them outside the routing lock (docs/94 §16.6). The routing snapshot lot copy and the shadow plans on it now take their quadtree, map, A\*, goal and cell nodes from pools of their own, so they can no longer corrupt the game's pools or keep using memory the game frees when it resets its route planner (docs/94 §16.7). The same build fixes the order of lots in the copy's lot table after a lot is re-copied. Earlier `Lots=replay` and `Mode=1` test builds should not be run any more. Since 0.31.5 a shadow plan that frees a node of the game's pools, or a thread that frees a node of the copy's A\* pools without owning it, leaks that node instead of returning it to a pool another thread uses at the same moment (docs/67 §8). Off in `ts3native.ini`.
- **Background route plans that check line of sight stay on the main simulation thread (`[RouteAsync]`).** Plans that ask for physics-based line of sight change which floor of a lot is shown while they run; with background routing on, that could leave the wrong floor showing after a floor change. Those plans are no longer moved to the background (docs/94 §17.9).
- **Routing snapshot lot copy (`[RouteSnap] Lots=replay`, test builds only).** 0.29.0: no longer fails on one kind of object footprint (the copy used to be rebuilt and fail every quarter second), leaves a lot out instead of giving up when it meets an unknown footprint kind, and copies the snapshot's terrain cost maps in larger pieces again (cheaper). Step P3-B of the planned routing snapshot (docs/94 §16): keeps a private copy of every lot's routing footprints and quadtrees up to date by replaying the game's own changes in order on a background thread, and checks it against the game's data; optional `Prebuild=1` builds every lot's routing graph on the loading screen. Nothing reads the copy yet and it is off in `ts3native.ini`. The same build fixes three findings of the world-image test: the tuning value set by the game during play, a full key table that made Isla Paradiso's cost-map updates expensive, and smaller cost-map tiles.
- **Routing snapshot world images (`[RouteSnap] Enabled`, test builds only).** Step P3 of the planned routing snapshot (docs/94 §14): keeps an up-to-date copy of the game's world-level routing data (waypoint graph, water and cost grids, footprint grid, terrain mask, tuning) and checks it against the game's own data. Nothing reads the copy yet, so play does not change. Off in `ts3native.ini` (`Enabled=0`).
- **Routing change counters (`[RouteSnap] Count`, test builds only).** A measurement switch for the planned routing snapshot (docs/94 phase P1): it counts every write to the game's routing data and what caused it, and changes nothing in play. Off in `ts3native.ini` (`Count=0`); only test runs turn it on. The same switch now also names the remaining causes (furniture placement, platforms, trees, terrain lookups, deferred updates) and measures how many changes per second the planned snapshot would have to copy and what that would cost (docs/94 §15).
- **Read-only steering (`[SteerRO]`).** While a background route job holds the routing lock, walking Sims can check their steering against a read-only copy instead of waiting for the job. Experimental: switched off in `ts3native.ini` (`Enabled=0`); no speed gain is claimed yet, and the first live test was correct but slower.
- **Background replans (`[RouteAsync] Kinds`).** Sims' route replans (Replan, PlanFromPoint, ReplanFromPoint) can be planned on the background route thread like their first plans, while the game keeps running. Experimental: switched off in `ts3native.ini` (`Kinds=0`), needs the matching ts3fixes; not tested in a live game yet and no gain is claimed.
- **Read-only lot front door (`[LotFrontDoorRO]`).** The lookup of a lot's front door can be answered without waiting for a background route job. Experimental: switched off in `ts3native.ini` (`Enabled=0`); not tested in a live game yet and no gain is claimed.
- **Read-only "is a Sim standing here" check (`[ObstructedRO]`).** After a route, the check for Sims standing on the goal can be answered without waiting for a background route job. Experimental: switched off in `ts3native.ini` (`Enabled=0`); not tested in a live game yet and no gain is claimed.
- **Read-only slot position (`[SlotEnabledRO]`).** When a Sim asks for a routing slot's position while a background route job runs, the lookup runs under a shared lock instead of waiting for the job. Experimental: switched off in `ts3native.ini` (`Enabled=0`); not tested in a live game yet and no gain is claimed.

## v0.1.3 (2026-10-16)

Hotfix: the v0.1.2 speed-ups were shipped switched off.

### Download

- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` (replace the v0.1.2 file). **Please update if you installed v0.1.2.**
- `ts3native-v0.1.3.zip`: same as v0.1.2 (no changes); keep your v0.1.2 files or replace them.

### Fixed

- **Faster saving and the lighter Sim panel are now really on.** In v0.1.2 the package's settings file still listed these four fixes as off, and the game uses that file over the built-in defaults, so the v0.1.2 package ran with them off. v0.1.3 ships the settings file with `kFastRefTable`, `kMotiveBarImageCache`, `kBuffGridInPlace` and `kSimNameCache` on. Nothing else changed; the tests listed under v0.1.2 apply.

## v0.1.2 (2026-10-16)

Faster saves and a lighter Sim panel.

### Download

- `ts3fixes.package`: put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` (replace the v0.1.1 file).
- `ts3native-v0.1.2.zip`: put `ts3native.asi` and `ts3native.ini` in `The Sims 3\Game\Bin\` (replace the v0.1.1 files). Needs an ASI loader, as before. The new native save options below are off unless you switch them on in `ts3native.ini`.

### New in `ts3fixes.package` (on by default)

- **Lighter Sim panel.** The needs bars, the moodlet grid and Sim names in the panel no longer rebuild from scratch every time a need changes: the bars keep their pictures while the moodlet is the same, the moodlet grid updates its cells in place, and names come from a small cache. Only the panel changes; nothing in the game itself or in your save. Tested in one load per town with the fixes switching on and off every 3 minutes: Bridgeport PASS (30.2 vs 27.5 game updates per second and 4.1 vs 5.1 hitches per second with the fixes on vs off; one run, so treat it as a hint, not a measurement). Isla Paradiso PASS (44.0 vs 43.0 updates per second, 2.5 hitches per second either way).
- **Faster saving.** The game keeps a list of every object it has already written into the save, and in big towns that list got slow past about 16,000 objects. It now stays fast. The save file comes out the same (script data byte-identical with the fix on or off). Saves: Bridgeport 12.7 -> 10.3 s (-19%); Sunset Valley -17% to -24% over 3 paired saves (11.5 -> 8.7 s, 11.3 -> 9.3 s, 10.7 -> 8.8 s); Isla Paradiso -14% and -23% over 2 pairs (11.8 -> 10.1 s, 12.8 -> 9.8 s). One Isla Paradiso all-off vs all-on pair came out equal (11.0 vs 11.1 s): single saves there vary by up to 2 s, so treat the per-world numbers as ranges. It passed every save test below.

### New in `ts3native` (off, opt-in)

- **Faster lot footprint lookup when saving (`[FootprintIndex]`, off).** Saving a lot no longer scans every footprint in the town to find its owner. Same save result (checked with the built-in verify: 330 levels, 82 lots, 0 fallbacks). Reason for off: the gain (about 0.4 s, estimated) does not show above normal save-to-save variation, so it is not worth a new default yet.
- **Save writes to disk later (`[SaveFlush]`, needs `[SaveWrite]`, off).** The game waits less for the disk at the end of a save. Fixed during testing: a flush could fail on `Meta.data` when another program held the file for a moment (error 32); it now retries. Reason for off: no gain on an NVMe SSD; it should help slow or spinning disks (not measured), so it is for players who want to try it.
- **`[SaveCompress]` (stays off).** Measurement only: it reports compression time per save (0.85-0.9 s in Bridgeport) and changes nothing. Compressing in parallel is not possible without changing the save layout.

All four on together: Bridgeport save 13.1 -> 10.1 s (-23%).

### Save tests

Each world: one paused load, the fixes switched at runtime, every save compared resource by resource with the fixes off (`tools/harness/save-matrix.ts`). Cases: control, identical (all off vs all on), per-fix, overwrite, back-to-back, unpaused, build mode, verify counters, reload.

| World / case | Date | Result |
|---|---|---|
| Bridgeport, 9 cases | 2026-10-14 | 8/9 PASS (build mode: the game refuses to save there, so nothing to compare; reload: off and on saves both load with 0 script errors). Verify counters failed on a wrong check in the test tool, fixed since and passed in the worlds below |
| Sunset Valley, 9 cases | 2026-10-15 | 9/9 PASS (after the `Meta.data` retry fix; the run before it had 1 flush fail per save) |
| Isla Paradiso, 9 cases | 2026-10-15 | 9/9 PASS (one per-fix run failed because the town changed between saves while paused, with the off save differing too; rerun PASS) |
| Vacation travel (Isla Paradiso -> France -> home) | 2026-10-15 | PASS |
| University and future travel | 2026-10-16 | **Open.** Our test tool could not start these trips yet (the Sim dropped the queued trip before leaving), so no save ran; the save code was never reached. Vacation travel uses the same travel save and passed. A direct-trip test is in progress for v0.1.3. |

28 cases run: 27 PASS, 1 test-tool fail (fixed). University and future travel open (see above).

## v0.1.1 (2026-10-14)

Two more `ts3native` fixes switched on after in-game testing. `ts3fixes.package` is unchanged from v0.1.0.

### Download

- `ts3native-v0.1.1.zip`: put `ts3native.asi` and `ts3native.ini` in `The Sims 3\Game\Bin\` (replace the v0.1.0 files). Needs an ASI loader, as before.
- `ts3fixes.package`: same as v0.1.0; keep yours or replace it.

### New in `ts3native` (on by default)

- **Faster unpacking of game files.** The game unpacks compressed textures, objects and other data all the time while loading and playing. A faster unpacker gives exactly the same results (checked against the game's own unpacker on every file of a full Bridgeport load: 0 differences; about 144,000 files unpacked over 4 test sessions without a problem). The gain is small: less work on load screens and when new items stream in.
- **Saving freezes the game a little less.** When you save over an existing save, the game first makes a backup copy of the old one. That copy now happens in the background while the game writes the new save, instead of the game stopping to do it. Saves and backups come out the same and load normally.

### Tested in game, no change needed

- The swimming and houseboat leftover fix from v0.1.0: confirmed working (with the fix, leftover route data is cleaned up; without it, it piles up).
- The smoother NRaas Overwatch nightly check from v0.1.0: confirmed working.

### Still being tested (off, not part of this release)

Faster Create-a-Sim hair lists, a faster memory allocator, a route cache and a few smaller caches. They did not show a clear win yet, so they stay off.

### Where these fixes come from

Same as v0.1.0: all code in this release is our own, nothing copied from other mods, no EA files. S3SS also speeds up the same unpacking step with its own decoder; ours is separate code and leaves S3SS's patch in place.

## v0.1.0 (2026-10-14)

First release: our two fixes for The Sims 3 (Steam 1.67, all expansions). Less stutter, more game time per real second, fewer stuck Sims.

### Download

- `ts3fixes.package`: the script mod with the stutter fixes. Put it in `Documents\Electronic Arts\The Sims 3\Mods\Packages\` (needs the usual `Mods\Resource.cfg`; script mods enabled in the game options).
- `ts3native-v0.1.0.zip`: the native plugin. Put `ts3native.asi` and `ts3native.ini` in `The Sims 3\Game\Bin\`. Needs an ASI loader (for example Ultimate ASI Loader as `wininet.dll`).

Close the game before installing. To undo, delete the files again.

### What you will notice

Measured over 10 minutes at speed 3 on the same saves, with and without `ts3fixes`:

| World | Game time per real second | Stutters (frames of 50 ms or more) |
|---|---|---|
| Bridgeport | +61% | -39% |
| Sunset Valley | +85% | -47% |
| Isla Paradiso | +133% | -51% |

### Fixes in `ts3fixes.package` (on by default)

- **Townies you can't see skip the walk.** A townie going home, to work, to school, to a shop or to a park, far from the camera and from your Sims, arrives without walking or driving the whole way. The game still runs the last few steps and the arrival, so what the Sim does next is unchanged. Your household and anyone you can see always walk.
- **No pointless route retries.** An unseen townie whose route failed waits 30 sim-minutes before trying the same trip again, skips the route-fail animation nobody sees, and keeps its planned route instead of re-rolling for a subway or hover train detour.
- **Homeless townies leave quietly.** Unseen townies leaving town fade out straight away instead of first walking to a random lot.
- **Stuck Sims get unstuck.** A Sim frozen in place, blocked in a doorway, trapped on a spot it can't walk off, in a hidden room, or failing its routes over and over gets the game's own reset or is sent home. At most once or twice per Sim per day.
- **Smoother nights with NRaas Overwatch.** Overwatch's nightly stuck check is spread over several moments instead of one ~300 ms freeze.
- **No more leftovers from swimming and houseboats.** A Sim swimming out to sea or boarding a houseboat no longer leaves dead route data behind, which piled up in Isla Paradiso saves.
- **Cheaper background work.** Music, fires and smells far from the camera check for nearby Sims less often, and walk styles are looked up faster.

This release contains only these stable fixes. Features still in testing stay switched off.

### Fixes in `ts3native` (on by default)

- **Fewer memory clean-up pauses.** The game's script memory starts bigger and grows in larger steps, so it pauses to clean up far less often (128 forced clean-ups down to 1 in 6 minutes in Bridgeport).
- **Faster boat and swimming routes.** Route searches over water use a faster version of the game's own search: about 4x faster in an offline test, with exactly the same results (5.4 million in-game searches in Isla Paradiso compared with the game's own code: 0 differences).

Only these two are switched on in the shipped `ts3native.ini`; everything else in it stays off until it is verified in game.

### Where these fixes come from

- **All code in this release is our own.** It was written from scratch in this repo. No code from another mod was copied, ported or repackaged, and no EA game files or decompiled EA code are included.
- **Other mods are not part of this release.** Community fixes (DXVK, Sims 3 Settings Setter, NRaas, the Smooth Patch, and others) stay with their authors: get them from their own pages. The repo's installer sets them up only so developers and testers get the same test setup we measure with. `docs/01-existing-fixes-comparison.md` lists them with credits.
- **New, as far as we know:** the unseen-townie shortcuts, route retry backoff, the houseboat and swimming leak fix, the background-work throttles, and the water route speed-up. We know of no other mod that does these.
- **Our own version of a known idea:** the stuck-Sim checks do a job NRaas Overwatch's Stuck Check also does (we studied what it does and wrote our own code), and the memory setting builds on a known Boehm GC heap tweak. These are credited, not claimed as new.
