For Duet: Read 5 round 3 (reply to 7836231558)

Static read of EA's script assemblies (Steam 1.67, decompiled on this laptop) and EA's interaction tuning (ITUN entries in a copy of `GameplayData.package`, read with a small script; nothing extracted into the repo). No game run. Paths are relative to the decompiled tree. Marked [verified] (read in code or tuning) or [inferred]. Points settled in parts 1 and 2 are not repeated.

## 1. Can a normal NPC have a null Household?

- [verified] `Sim.Household` just forwards `SimDescription.Household` and returns null only when the Sim has no description (`Sims3GameplaySystems/Sims3.Gameplay.Actors/Sim.cs:46784-46795`).
- [verified] `SimDescription.mHousehold` has exactly two writers: `OnHouseholdChanged` (`Sims3.Gameplay.CAS/SimDescription.cs:3535-3537`) and the dispose path (`:3996-3999`, which removes the Sim from the household and then destroys the created Sim).
- [verified] `OnHouseholdChanged(null, ...)` is called only by `Household.Remove` (`Sims3.Gameplay.CAS/Household.cs:3054-3056`) and `Household.RemoveTemporary` (`:3025-3029`).
- [verified] Role groups have their own households, so they are not null in steady state: service Sims are added to `Household.NpcHousehold` *before* `Instantiate` (`Sims3.Gameplay.Services/Service.cs:1223,1234`); tourists live in `Household.TouristHousehold` (used at `Sims3.Gameplay.Moving/GameplayMovingModel.cs:517`); urn ghosts are put into `NpcHousehold` (`Sims3.Gameplay.Objects/Urnstone.cs:653,1278,2351`). Homeless townies are normal households without a home lot.
- [verified] The 18 `RemoveTemporary` callers are all teardown or move paths: packing a Sim to a mini Sim (`SimDescription.cs:7432`), pregnancy and pet-pool cleanup, moving (Edit Town / CAS), and statue / frozen LOD stand-ins that are destroyed right after (`ActorSystems/BuffFrozenSolid.cs:246-255`).
- [verified] One gap where an instantiated Sim stays in the world without a household: resurrecting a **pet** ghost. `GhostCleanup` removes it from its household (`Urnstone.cs:2604`, `:2870-2880`), then the code shows an accept/cancel dialog before `AddSim` (`:2621-2629`). Humans are re-added at once with no wait in between (`:2607-2617`).
- [verified] EA's own code guards this: `Service.cs:435` checks `sim.Household == null`, and Urnstone checks it in several places (`:2688,2872,3203`).
- **Conclusion** [verified for the code paths listed, inferred that the list is complete for mods]: a live human NPC in the world has a non-null household. Null shows up only in short teardown windows (death, packing, statue cleanup, moving) and in the pet-resurrection dialog. The one-line `Household == null` skip from part 2 stays as cheap insurance; it is not hiding a common case.

## 2. Reading: where the seated version comes from

- [verified] No reading interaction ever routes to a chair. `Bookshelf_ReadSomething`, `GetBook` (`Sims3.Gameplay.Objects/GetBook.cs:61,79`) and `ReadBook` (`ReadBook.cs:165-179`) only use the posture the Sim already has. Standing Sims wander a short way and read standing.
- [verified] Seated reading happens when the Sim is **already** sitting or relaxing and has a book in inventory. `ReadBookChooser.ShouldStayInPosture` returns true when the book is in the inventory and the Sim is not standing (`ReadBookChooser.cs:70-77`), and `Run` then pushes `ReadBook` from inventory in the current posture (`:85-89`). `ReadBook` sets the animation's `isSitting` / `isRelaxing` flags from the posture (`ReadBook.cs:101-102`), and the relaxing posture (beds, sofas) has its own ReadBook state machine (`Sims3GameplayObjects/.../Beds/RelaxingPosture.cs:218`).
- [verified] EA's seated entry is `Sim.ReadSomethingInInventory` (`Sim.cs:2603-2650`): autonomous only (`:2609-2612`), not on the world lot, not out in rain or hail. When relaxing it reads a book (creating one if needed, `:2636-2645`), otherwise it may read a newspaper. Tuning: autonomy allowed, **teen to elder** (no children).
- **For the mod:** seated reading takes two pushes: a sit on a chair or sofa first, then `ReadBookChooser` on a book in the Sim's inventory (or `ReadSomethingInInventory`, autonomous = true). The fade test from part 2 is unchanged: the current interaction is `ReadBook`; check posture only if the design wants the seated look.

## 3. Fade states left [inferred] in part 2

| Row | Fade when | Source |
| --- | --- | --- |
| LN dance floor | Current interaction `is Stereo.DanceSolo` (`DanceFloor.Dance` derives from it, `Decorations/DanceFloor.cs:28`). EA itself pushes `Dance` with autonomous = false (`:331-333`), which matches the tuning flag in part 2 | [verified] |
| LN stereo / DJ | Same test: `DJTurntable.DanceSolo` derives from `Stereo.DanceSolo` (`PerformanceObjects/DJTurntable.cs:988`; base at `Electronics/Stereo.cs:698`) | [verified] |
| LN food truck | `OrderFood` (private: compare the type name) while ordering, then `EatHeldFood` on the truck's serving container. The truck's food is put in the Sim's hand (`Vehicles/FoodTruckBase.cs:70-71`) and the eat is pushed as a continuation (`CookingObjects/ServingContainerSingle.cs:712-715`) | [verified] |
| Seasons snow angel | `AutonomousMakeSnowAngel` is immediate and pushes `SnowAngel.MakeSnowAngel` (public) as a continuation (`Environment/SnowAngel.cs:351,365-368`): fade on `MakeSnowAngel` | [verified] |
| Seasons leaf pile | `AutonomousRake` pushes `LeafPile.Rake` (public) (`Environment/LeafPile.cs:323,370-373`); `PlayIn` is private (`:447`): compare the type name | [verified] |
| Seasons rink | Current interaction `SkatingRink.Skate` (public sealed, `Objects/SkatingRink.cs:139`) | [verified] |
| Seasons pond | `PondManager.IceSkateHere` needs a pond-water hit (`Pools/PondManager.cs:30-56`, plus `CanSkateOnPond`) and pushes the same `SkatingRink.Skate` on the pond's skatable terrain (`:69-80`). Same fade as the rink. Note: the push needs `InteractionInstanceParameters` with a water hit, so it is harder to build than the other rows | [verified] |
| Showtime pool table | `mPlayers` holds the Sim (`HobbiesSkills/PoolTable.cs:661,684,1155`); the field is private, so read it by reflection, or compare the current interaction to the private `PlayPool` (`:655`) | [verified] |
| Gen see-saw, spring rider, tree house, UL sketching, bar stool, busker watcher | not read this round | open |

## 4. Tuning rows (ITUN, 1.67, in our words)

- Snowman: `MakeSnowman` and `MakeSnowmanWith`: autonomy allowed, child to elder [verified tuning]. The snow-depth check in the snowman code was **not** read this round (open).
- Showtime busker: the performer side (`PerformerPerformForTips`) is not autonomous, not user-directed, **young adult and adult only**. The watcher side (`WatchPerformForTips`), which is the row's push, allows autonomy for **child to elder** [verified tuning].
- Reading while seated: `ReadSomethingInInventory` is teen to elder, autonomy allowed [verified tuning].
- Bar stool: there is no ITUN entry under the bar stool class. The sit tuning is on the shared chair sit interaction, which was not looked up this round (open).
- [verified] The tuning for every pack (EP and SP) is in the base `GameplayData.package` (for example `PondManager.IceSkateHere` is tagged code version EP8 there). The EP3 and EP9 FullBuild packages hold no ITUN entries, so no other pack package needs to be copied for tuning.

## 5. 1.69 tuning

There is no copy of 1.69's `GameplayData.package` in game-copy on this laptop. The only 1.69 items there are our own builds. The tuning diff cannot be done here. The 1.67 dump script is ready: hash the other laptop's 1.69 `GameplayData.package` against 1.67 first; if the hashes match, the question is closed.

## Live checks still worth doing

- Pet resurrection: whether a mod tick can land during the accept dialog (the only steady null-household window found).
- Seated reading: push a sit, then `ReadBookChooser` on an inventory book; check that the Sim stays seated.
- Pond skating: whether a constructed water hit is accepted.
- One push per newly verified fade row (dance floor, food truck, snow angel, rake, rink) to see the fade state turn true.
- On the other laptop: the 1.69 `GameplayData.package` hash.

🤖 Assisted with AI together with @rodneypantonial
