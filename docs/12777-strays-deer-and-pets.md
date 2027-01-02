# 12777. Strays, deer and pets that end up in the wrong place (2027-01-02)

Status: `gnomeclock`, `petbackhome` and `poolrefill` PROVEN in game on 2 January 2027 (run multi-28b, Sunset Valley), each in both arms. `wildstart` and `deerherd` PROVEN the same day with repaired checks (run multi-28c). Sources `mods/ts3fixes/src/WildPets.cs` and `WildPetsChecks.cs`. No tuning value changes.
Five bugs of the game, all with Pets. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `gnomeclock` | on | 125610-125612: visits not noted (off) / noted (on) / errors |
| `wildstart` | on | 125620-125623: animals made somewhere else (off) / beside their lot (on) / errors / lot in view or unfit, left to the game |
| `deerherd` | on | 125630-125632: new lots drawn although the herd has one (off) / sent to the herd (on) / errors |
| `petbackhome` | on | 125640-125642: revived pets in the wrong place (off) / put right (on) / errors |
| `poolrefill` | on | 125650-125653: dead animals still counted, or a dead lead horse found at load (off) / taken out (on) / errors / dead lead horse forgotten at load (on) |

## What happens

- **Gnomes** (`StrayGoToLot.OnGoToLotSuccess`): in the branch of the gnome that forbids strays the method returns before it notes the visit (`sLastActiveHouseholdVisit`). The hourly look sends a stray to the played home when the last noted visit is more than 96 hours ago. With a cat gnome and a dog gnome that both forbid strays it is never noted, so a stray comes every hour, and no other home gets one. With one gnome there are one or two extra visits.
- **Start of deer and raccoons** (`Role.StartRole`, `NPCAnimal.StartRole`): the animal is made at a random lot and then sent on foot to another random lot. In three long runs deer were on a trip in 13 of 16 looks. Strays and wild horses are made at the lot they visit.
- **Two or three deer** (`Deer.SimulateRole`): a deer that is not on the herd's lot loses its own, and a new lot is drawn from the whole town. That becomes the goal of all deer, so the grazing one leaves as well. `NPCAnimal.OnShooed` draws a new lot without telling the herd, so a shooed deer leaves that lot at the next look.
- **Pet brought back to life** (`Urnstone.GhostToSim`): when the played home has room, the game asks. After a No the pet becomes a stray or wild horse, even when its own family lives in town. When that group is full, `PetPool.AddPet` refuses, nobody looks at the answer, and the pet belongs to nobody.
- **Dead animals** (`KillSim.KillSimExecute`): the animal leaves the household of the strays, but its number stays in the list of its group. So the group counts as full until the next load, where the game cleans it itself. The number of a dead lead horse (`WildHorsePool.mLeadHorseId`) is not cleaned at load either and is saved.

## The fix

- `gnomeclock`: after the method, when the lot is the played home and the visit was not noted at this moment, it is noted. The visit every four days and the reaction to the gnome stay.
- `wildstart`: the lot is drawn first, with the game's own draw, and the animal is made on the street beside it with the game's own way. That looks for a place on the street within 30 m of the entry, then within 200 m, then just outside the lot. It walks the rest. Only the lot and its entry are checked for the distance to the camera and the played Sims; a place further along the street is kept out of view by the game's own search alone. A lot the animal could not get to a while ago (`wildlotskip`) is drawn again, six times at most; after that the start is left to the game. Only when the animal has no body yet, and only when the lot and its entry are far from the camera and the played Sims and not in view (the rules of `petlonghome`, docs/656). The played home, houseboats, apartments, resorts and diving lots keep the game's way. No animal is moved. It does not need `petlonghome` and does not change it.
- `deerherd`: such a deer goes to the herd's lot, unless it was shooed away there, a gnome forbids it, or it could not get there a while ago (`wildlotskip`). A new lot is drawn when the stay is over, when no other deer is out, and after a shoo. The new lot is then the herd's.
- `petbackhome`: the pet goes to its own family when that is not the played one and has room. When the family is the played one, the No counts and the pet stays a stray. The order to go home is given a moment after the call, because the wish of a genie cancels all orders of the pet right after it. When the group is full, numbers of dead animals go first, then one animal that is not in the world, has no role and is unknown to the played family gives its place. Only when there is no such animal, the group has one too many until one leaves it; the game makes no new one meanwhile.
- `poolrefill`: the number leaves the list right after the death, with any other number of an animal that is gone, as at the next load. When the lead horse of the herd died, its number is forgotten too (`WildHorsePool.mLeadHorseId`): the game only picks a new lead when there is none, and with the old number it found nobody, so the herd no longer moved and new horses were grown mares only. `petbackhome` does the same when it makes room in a full herd. A herd that lost its lead horse before the fix was there is put right too: one minute of game time after each load a lead number that belongs to no living wild horse is forgotten. A living lead stays. Then the game's own alarm for new animals is set if it is not running. The limits are the game's. `petpoolghost` (docs/588) cleans only before a random removal and stays as it is.

## In a save

Nothing of our own is written. `gnomeclock` changes a time that the game saves itself. `wildstart` and `deerherd` change the lot an animal's role is at, which the game saves too; the herd's goal is not in a save. `petbackhome` changes the household of a pet and the list of its group, `poolrefill` only that list and the number of the herd's lead horse, which the game saves as well. Without the mod such a save loads as any other. A game saved in the moment an animal is being made has a step of ours on its stack, as with every fix of this kind.

In a save from before: the herd gets a lead horse again after the first load, and the game itself cleans the lists of dead animals at each load. Not healed: pets that were revived earlier stay what they became then, a stray, a wild horse or an animal without a home; grown mares the game made while the herd had no lead stay as they are. Where a deer is, or when the last stray came, rights itself with the next trip or visit.

Not covered: the later trips of a deer or raccoon on the same day, which stay walks. The other death step of story progression, `RemovePet`, takes pets of families only, so it needs nothing.

## Test

`gnomeclock-force`, `wildstart-force`, `deerherd-force`, `petbackhome-force` and `poolrefill-force`, all in Sunset Valley. Each makes animals of its own and calls the game's step. Stand-ins: no walk to the gnome, no genie, no old age; the question of the game gets a No because its windows are off for that call; where a full group is needed, the group holds the test animal only and its limit is one or two for the length of the call. For `poolrefill` a herd of two test horses loses its lead horse. The check reads the stored number, not the game's answer, because `herdleadgender` (docs/2623) repairs a dead number when the game asks, also with `poolrefill` off; so the result is the same with and without that switch. Only when the number is gone the game is asked for the new lead. Then a dead number is put in, as an old save has it, and the step that runs after a load is called; that the load itself starts this step is not shown. That a new animal really comes after a death is not shown, only that the group has room and the game's alarm runs. That the revived pet gets its order to go home is written to the log and is not part of the verdict.

### First run, 2 January 2027 (run multi-28b, Sunset Valley)

- `gnomeclock`, passed: after a cat that the gnome sent away the last visit was still 100 hours ago without the fix, and 0 hours with it.
- `petbackhome`, passed: without the fix the neighbour's dog became a stray and the dog without a family belonged to nobody; with it the first was back in its family and the second with the strays. The log line about the order to go home said False without the fix and True with it.
- `poolrefill`, passed: without the fix the group of strays still counted as full after the death, and the herd kept the number of its dead lead horse; with it the group had room, the other horse led, and a dead number from an old save was cleared.
- `wildstart`, failed: without the fix 3 of 3 deer were made elsewhere in town (150, 205 and 663 m from the entry of their lot). With it two were made beside their lot (30 and 32 m) and one 202 m from the entry of Crystal Springs. The check gave no reason for that one. It did not count as left to the game. What fits is the second search of the game's own way, within 200 m, which it takes when no place on the street out of view lies within 30 m; in logs of earlier runs wild horses set out for the same lot from 202 m as well. So this is taken as the known limit described above, and the fix is unchanged. The check now asks that first search itself and names the reason. It judges only the other deer, needs at least one of them, and a deer far away without a reason still fails it.
- `deerherd`, no verdict: the deer did not stand still. By the code, the walk to their first lot was still waiting in the queue when the check first looked, so it took them for resting. It now takes their orders back until both stand with an empty queue on their lots, and when they do not, it says what each is doing. The test animals of both checks also no longer begin or end their role by the clock.

### Second run (2 January 2027, run multi-28c, Sunset Valley)

| check | off | on |
|---|---|---|
| `wildstart` | 3 of 3 deer began elsewhere in town: BROKEN | 9 deer made; 3 of 3 judged ones began beside their lot, 6 not judged because there was no hidden street place near the entry: FIXED |
| `deerherd` | in 10 looks the deer away from the herd never went to it, the grazing one never stayed; a lot given after a shoo was kept at the next look 2 times of 10: BROKEN | 10 of 10, 10 of 10, 10 of 10: FIXED |
