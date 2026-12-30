# v0.3.5 lane B: CHANGELOG and PLAYERS drafts (not merged into CHANGELOG.md / docs/PLAYERS.md on purpose: lane A edits the same sections)

Paste into the v0.3.5 "New, on by default" list of CHANGELOG.md and the ts3fixes list of docs/PLAYERS.md. Switch defaults as in the import branch after 2026-12-12.

## CHANGELOG bullets (new, on by default)

- **Upper bunk beds (PR #1059).** "Make Bed" on the upper bunk now walks to the bed and finishes instead of never starting. EA bug fix, for every Sim including your household. (`kBunkMakeBed`, `kBunkMakeBedHousehold`)
- **Buffs held by inventory items (PR #1057).** A buff that EA keeps paused while an inventory item is carried is released when the item is gone; this runs for NPCs. Your household is left to the game. (`kInventoryBuffSweep`)
- **Wishes (PR #1013).** Ten EA wish bugs fixed, each with an in-game check (off broken, on fixed): empty-liking wishes, trait roots, the nurturing tree, photo sales, the full-moon listener, the school gate, promise decay, the geyser rift wish, learn-skill zero checks and wish-list nodes. They repair wish state the game already gets wrong; household Sims get the repair, nothing is skipped, capped or faked. (`kWishLikingEmpty`, `kWishTraitRootHh`, `kWishNurturingHh`, `kWishPhotoSaleHh`, `kWishFullMoonHh`, `kWishSchoolGateHh`, `kWishPromiseDecayHh`, `kWishGeyserRiftHh`, `kWishLearnSkillHh`, `kWishNoListHh`)
- **Reach: cheer, scare, come and see, dance, play (PRs #997, #1003, #1004).** An NPC whose walk to a ring round a Sim is closed by objects (birthday cheer, scare), to come and see something, or to a stereo, jukebox, speaker, DJ booth or karaoke while dancing, now gets as close as the game allows after a short grace, through the shared reach step. Your household and selected Sim are never moved. (`kReachMore`, `kReachProp`, `kReachPlay`)
- **Doors (PR #1007).** An NPC walking to a door, arch or gate no longer stops dead for every Sim in the way. Your household keeps the game's own behaviour. (`kDoorStop`)
- **Social jigs (PR #1022).** An NPC whose route is blocked only by another pair's social jig walks through the jig after the grace. Your household is left to the game. (`kSocialJigClip`)
- **Door greetings (PR #1039).** The front-door greeting step runs in the pre-planned callback too, so an NPC visitor is not left ungreeted at the door (forced repros s2870 and preplancbgreet1211). Wording to check against docs/185 §5.2 before release. (`kPrePlanCallbackGreet`)
- **Visible plans no longer wait on a finished route job (PR #1040).** With `jobyieldready`, a plan whose own route job is already done is collected at once instead of waiting for another Sim's job; only the collect tick moves, the route is the same. Native part: needs CI / in-game confirmation before release. (`kReadyOwnDone`, `ts3native`)

### Still off (lane B)

- The household variants `kReachMoreHousehold`, `kReachPropHousehold`, `kReachPlayHousehold`, `kReachDoorHousehold`, `kDoorStopHh`, `kSocialJigClipHousehold`, `kInventoryBuffSweepHh` (new walks or a buff release for your household; unproven).
- `kReachDoor` (door openings in the older reach fixes): the fire doorway path is unproven. Note: PR #1003 sends the fire put-out reach (`fireclip`) through the shared reach step whatever this switch says.
- `kWishDateRootHh` and `kWishPetGateHh`: they rewrite saved wish state of household Sims at load; no save matrix yet.
- Seven wish fixes with no in-game result yet: `kWishFortuneBranch`, `kWishFightWinner`, `kWishCanineLittle`, `kWishFashionAdvice`, `kWishGolfRange`, `kWishLifetimeLoad`, `kWishMealSubject`.
- `kDoorSeatOpen`, `kFrontRoomOnce`, `kFrontRoomOnceHh` (no real case found).
- PR #1021 (reach memo): waits for lane A's #1019, all off.

## PLAYERS.md bullets (ts3fixes list)

- **Bunk beds.** Making the upper bunk bed works again. EA bug, fixed for everyone.
- **Wishes.** Ten wishes that EA's own code left empty, never completing or never listed are repaired (including for your household, since the game's wish list is wrong there too). Nothing in your save file is added by us.
- **Doors, cheering, dancing.** NPCs walking to a door, a birthday cheer, a scare, a come-and-see or a dance spot stop getting stuck on objects and Sims in the way. Your household and the Sim you control are never moved.
- **Social jigs and greetings.** NPCs blocked only by another pair's social jig walk through it after a short wait; NPC visitors are greeted at the front door.
- **Buffs from inventory items.** NPCs no longer keep a buff for an item they no longer carry. Your household is left alone.
- **Smoother plans for visible Sims.** A Sim you can see no longer waits a tick for a route that is already computed (`ts3native`).
