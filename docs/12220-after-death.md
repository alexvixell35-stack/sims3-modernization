# 12220. After a death in the family (2026-12-22)

Status: built from code, NOT RUN in game. Sources in `mods/ts3fixes/src`: `MournGhost.cs`, `PetSaveOrphan.cs`, each with its `*Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Numbers and conditions are EA's own. A Sim counts as dead or alive by the same test EA uses in the same place.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `mournghosthome` | on | 112400 / 112401 / 112402 | a ghost keeps its household when somebody mourns at its grave, so it can go back |
| `ghosthomeback` | off | 112403 / 112404 / 112405 | after a load, a ghost who lost its household this way gets it back and returns to its grave five hours later |
| `petsaveorphan` | on | 112406 / 112407 / 112408 | when Death's own step of a pet's rescue fails, the social worker comes for the children |


## mournghosthome

- Cause: the end of every mourning takes the dead Sim out of the household of the townspeople. That undoes what the hologram of a future stone adds, but a ghost who haunts is in the same household. Without a household, "Return to grave" ends in an error in its first line, and its alarm rings only once.
- When: A ghost haunts at night, and a family member mourns at the grave, by order or by himself in the days after the death. The ghost then stays in the world for good and counts against the fifteen that may be out.
- Fix: when the dead Sim is out as an ordinary ghost, the end of the mourning leaves its household alone. For the hologram of a future stone EA's removal runs as before. The rest of EA's clean-up runs in both cases.

## ghosthomeback

- Cause: a ghost stranded before this fix stays stranded: EA's load does not look at its household.
- When: Any save in which a Sim has mourned while the ghost was out.
- Fix: one minute after a load, a ghost with a grave of its own, not playable, not in the hands of Death and without any household is put back into the household of the townspeople, where its spawn had put it, and EA's own alarm sends it home after five hours. A ghost has no household in no other state. Off until the save test has passed.

## petsaveorphan

- Cause: while a pet tries to save its owner, the call for the social worker is held back. It is made up at the end of the rescue, but for the household of the Sim whose step ended. When the pet's step fails that is the pet, of the same family. When Death's own step fails it is Death, who has no children, so nobody is called.
- When: The last grown-up of a family dies, the pet growls at Death, and the ghost cannot be brought back (fifteen ghosts are out, or the dead Sim is not gone after an hour). The children stay alone.
- Fix: at the end of the rescue, the check is made for the household of the dead Sim, with EA's own method for abandoned children, when he is still dead, no grown-up is left and EA would ask for another household.

## Overlap

- simler90's core mod replaces `ReturnToGrave.Run`, `DestroyGhost` and the return alarm, but not the mourning; his ghosts lose their household the same way. He also replaces `CheckForAbandonedChildren` and the social worker's schedule, not `ClearHarassData`; the fix calls the first one, so his rules apply there.
- `servicework1222` changes who is called inside `CheckForAbandonedChildren`; `petsavechess` and `ghostlife` touch other steps of the same rescue (chess and pet at once, fifteen ghosts). Merge in any order.

## Looked at and left alone

- When a friend plays chess for the last grown-up's life, the social worker is called at once and can take the children while the game goes on. Open.
- `gravefadelost`: in a world without a mausoleum the grave of a neighbour stays invisible. Open.
- Two story progression deaths (`StoryProgression.KillSim`, `KillRoommate`) can return before a grave is made. Open.
- `mausoleumcomfort`: laying an urn in a mausoleum by "Manage the dead" gives no comfort; only placing it on a graveyard does. Open.
- `savedschool`: a child brought back by ambrosia or a genie has no school until the next load. Open.
- The other eight calls that take a Sim out of the household of the townspeople (bot maker, sarcophagus, Simbot, PlantSim) belong to Sims that were put there by the same action; judged by name only.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
