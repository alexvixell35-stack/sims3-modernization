# 12384. Graves and the family tree after a move or a merge (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/UrnFamily.cs`. The swaps always go in; the switches are read at each call. No tuning value changes and no number of our own. All code claims are [verified, decompiled] unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `urnfamilylink` | on | 119061 / 119062 / 119063 | graves in the family inventory keep their relatives after a move |
| `mergeurnlink` | on | 119064 / 119065 / 119066 | graves that come with a merged household keep their relatives |

119067-119090 are spare. A counter counts graves, not calls.

**Hold: the save test must pass before this is merged.** After a move or a merge the save holds family links that EA would have dropped. They are EA's own objects, written by EA's own linking step, so with the mod removed the game reads them as any other link. No value of our own is saved.

## urnfamilylink

- Cause: a household that is placed (a move to another town, or from the library) is linked by a list of old and new ids. `BinCommon.UpdateImportedUrnstones` puts the dead on it whose graves are in a pocket or on the new lot. It never looks into the family inventory. Such a dead Sim is not linked: he has no parents, children, siblings or spouse of his own, and when the living got new ids they don't know him either.
- Fix: after EA's method the same two steps for the graves in the family inventory (id made unique, old id noted), also for graves in a container lying there. As in a pocket, a playable ghost's own grave gets the ghost; it is looked for in the whole household, because a family inventory has no carrier.
- **A second gap in EA's list, also closed.** EA notes a living Sim only when his id changed. The dead are linked by that list alone, so a dead Sim loses every child who kept its id; the child still knows the parent, so the tree is one-sided. This also concerns graves in a pocket and on the lot. The dead on the list are therefore linked with a list that also knows the members who kept their id. It is EA's own step (`Genealogy.PostHouseholdImportFixup`); its later call finds them done.
- Ids: no living Sim's id changes. A dead Sim gets a new id only when EA's own test says his is taken.

- **Both sides.** After EA has linked the living, each relation a dead Sim has from the file is also entered at the living relative in the household when it is missing there (parent, child, sibling, spouse). Needed for a living Sim who kept his id: EA lets him look for the OLD id of the dead, which is gone or belongs to somebody else. The run of 12-23 showed such a one-sided link in a merge (grave in the pocket: the parent knew the child, the child not the parent). Why EA's list missed him there is **not known**; the test now prints the ids.

## mergeurnlink

- Cause: `MergeHouseholdFromExportBin` links the family first and makes the pockets afterwards. No grave of the household that comes in is there yet.
- Fix: inside a merge the pockets are made just before the family is linked, with EA's own method, then the steps above run for the graves of the household that comes in (pockets and its family inventory). That is EA's own order when a household is placed. EA's later call is skipped, because the pockets are full already. If something fails before the end, EA's later call runs as usual.
- The residents' own graves are not touched.

## Not healed, not changed

- Links lost in an earlier move or merge are gone.
- Relatives who stay behind in the old town are dropped, as EA does.
- A living Sim keeps two parents at most; a wrong link to a stranger who has the dead Sim's old id is replaced, any other is kept.

## Overlap

- #1385 (`libmergeurns`, docs/2756) hooks the merge and the making of the pockets too, and repairs the ids. Either order works: its step then runs on our early call, before the family is linked, and finds nothing to do the second time.
- #2052 works on the same family step at a wedding; the hooks are stacked. #1818, #1861, #1909 and `CloudedIdentityUrn.cs` change other steps.

## How often

- "Pack furniture" takes only things with a buy category, or things that ask for it (`PackForMovingOverride`); graves don't ask for it. That they have no buy category is **inferred, not read from the object files**. If so, it leaves graves in the old town, and one is in the family inventory only when the player put it there.
- `mergeurnlink`: every merge of a household that carries graves.

## Repros

Queue `urnfamily-1223`. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. A test household (one living child, one dead parent in the family inventory, one in the child's pocket) is exported by EA's own code, placed or merged by EA's own code and taken away; the library file is deleted in the same call.

- `urnfamilylink-force`: placed in an empty home. Control: the dead from the pocket knows the child in both arms. (With the switch off the child can still miss him: EA links that one on one side only, see "Both sides".)
- `mergeurnlink-force`: merged into a test household. Control: both graves arrive exactly once in both arms. (A grave in the pocket is lost too in the off arm, so it can't be the control here.)
- `urnfamily-save` (alone and last): placed, saved as `Repro-urf1223`, loaded, read again. The clean-up deletes that save, also after a failure.
- Not shown: a real move to another town with its loading screen, the family tree on the screen, living Sims who keep their id (the test original stays in town, so all get new ones), a ghost's own grave, graves in a chest, the merge from Edit Town's own buttons.
