# 12746. Guests at the second home, a doctor at a show, alien repairs, graduation after a trip, and a fright without a bladder (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-18a). Source `mods/ts3fixes/src/GuestDoor.cs`, checks in `GuestDoorChecks.cs`. No tuning file changes.
Five bugs of the game. Mutation run: skipped.

**Save relevant:** `tripgraduate` writes the day count of the Sim's age, and keeps the old high school until the graduation. The game saves both anyway, and without this mod such a save loads as usual. `guestsecondhome` adds the house to the guest household's list of greeted homes, as every visit does. Nothing else reaches a save.

| Switch | Default | Counters |
|---|---|---|
| `guestsecondhome` | on | 124630-124632: guests not greeted or sent the wrong way (off) / put right (on) / errors |
| `doctorinside` | on | 124640-124642: doctors inside who were counted (off) / left out (on) / errors |
| `alienrepair` | on | 124650-124652: alien repairs told only as such (off) / told as a repair too (on) / errors |
| `tripgraduate` | on | 124660-124662: teens who came home grown up and would never graduate (off) / will graduate (on) / errors |
| `frightbladder` | on | 124670-124672: accidents without a bladder need (off) / prevented (on) / errors |

## What happens

- **Second home** (`Phone.CallInviteOver`, `GroupingSituation`, `Sim.LotChanged`): a visit needs a household that lives on the lot, and a second home has none. Only a visit offers "Invite In" and greets the guest, and the front doors are closed to a Sim who was not greeted. So the friend you phoned over stays outside. Only a visit puts "Ask to stay over" and "Ask everyone to leave" into the menu, and both ask whether the host is at the first home. Only a visit keeps the leave to stay over, which a guest needs to go to bed there. The step after "stay over" sends the guest to the first home. "Goodbye" finds no visit, so the guest only steps aside.
- **Doctor** (`Medical.OnTriggerEmergency`): the game means to leave out a doctor who is inside a building. It tests for one general kind of order, and the orders written for one building (a game at the stadium, a show, a concert, the hospital) are not of that kind. The doctor must break off the show or loses 7 points of job performance.
- **Alien repair** (`RepairableComponent.OnRepaired`): the repair of an alien is told as an alien repair only. Repair opportunities and the wishes to repair something wait for the ordinary message, and the object is whole by then.
- **Graduation** (`SimDescription.MergeTravelInformation`, `AgingManager.CommonDayPassedUpdates`): graduation comes on the first midnight of being a young adult. A teen whose birthday is on a trip brings the age home, but not the days in it. At home the count goes on from the teen days, so that day never comes.
- **Fright** (`BuffTerrified`, the haunted house): a terrified Sim may wet himself, and the bladder is not asked. Mummies and PlantSims have that need switched off. The game's tuning leaves out Plumbots only.

## The fix

- `guestsecondhome`: a guest who was phoned over, or who is in the group of a family Sim, is greeted on arrival by the game's own call. The home must belong to the played family and nobody else may live there. The two orders are put into the menu for a guest at the second home, and the game's own tests decide as for every other order there. Those tests and the stay-over step are asked again with the second home in the place of the first one, for the length of that call. A guest who accepted may stay until the game's own hour in the morning (6:00): she goes to bed there when she is tired, is not sent home for having nothing to do or by the curfew, and does not leave a group because she is tired; when she leaves a group for another reason, she stays at the house. This is read from the time of the question, which the game saves in the relationship of the two. A date with the host ends when the guest stays, as at home. Goodbye sends a guest home who was let in; somebody from the street steps aside as before. "Ask everyone to leave" goes over the guests at the second home. Locks, doors with permissions and the player's orders are not touched.
- `doctorinside`: a doctor in the game's own "inside a building" state finds no patient, and is not listed among those who could have helped.
- `alienrepair`: the ordinary message follows the alien one, once.
- `tripgraduate`: the day count starts at 0, as on a birthday at home, and the old high school is kept for its name and the grade. All the rest is the game's own next midnight, also its answer for a town without a school. This counts for teens made in Create-a-Sim too, as it does at home. A Sim who has graduated, and one who was a young adult before the trip, is left alone.
- `frightbladder`: an accident that was not the need's own is refused when the need is missing or switched off.

Not covered: Sims who came home as young adults before this fix. "Invite In" is still not offered at a second home, because the guest is let in already. A guest who was greeted there stays greeted after the house is sold, as in the game elsewhere. "Ask to leave" and "Shoo" for one guest are not offered there; "Goodbye" sends the guest home. A guest may stay the night only while the family that owns the house is the one you play. A guest who was asked at the first home on the same evening may also sleep at the second one.

With the accident rule for a Sim who has been to the toilet since (docs/9902, another pull request) this one works in either order: that one lets every terrified Sim through, this one looks only at the need.

The widely used core mod has the same rules in all five places. It also takes over the graduation state from the trip; "no school" from a world without one is set back, so that the home town decides.

## Test

`guestsecondhome-force`, `doctorinside-force`, `alienrepair-force`, `tripgraduate-force` and `frightbladder-force`, all in Sunset Valley with its usual family. Each makes its own Sims and takes them away again. The stand-ins are named in each entry.

## Result (2027-01-01, run multi-18a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `guestsecondhome` | At the second home the phoned guest and the one in the group are not greeted, neither order is in the menu, and a guest who may stay over cannot sleep there. Goodbye sends nobody home | Both are greeted, both orders are in the menu, the guest may sleep after the question and not before, and goodbye sends the guest home. At a house the family does not own nothing changes |
| `doctorinside` | An emergency for the doctor inside a building, and a second doctor inside is listed | No emergency, and the second one is not listed. With the doctor outside it comes as before |
| `alienrepair` | The alien repair is told only as an alien repair | It is told once as each. An ordinary repair is told once, as before |
| `tripgraduate` | A teen of 9 days comes home as a young adult and graduates 0 times in three midnights | Graduates once, with the old school kept. A graduate, a town without a school and an older young adult: 0 |
| `frightbladder` | A frightened mummy and PlantSim wet themselves | They do not. A plain Sim still does |

Forced: the phone call, the walk to the house, the emergency's alarm and the trip are stand-ins; the three midnights run on the Sim's data only. Not shown: a guest who walks through the door, the graduation ceremony.
