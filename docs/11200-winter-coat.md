# 11200. Winter clothes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WinterCoat.cs`, checks in `WinterCoatChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

Shipped values [verified, tuning XML]:

- `kTemperatureToSwitchToOuterwear` 32: "The world weather temperature below which sims will switch to outerwear".
- `kTemperatureToSwitchToddlerToOuterwear` 40: "The world weather temperature below which the ChangeToddlerClothes will start testing true if a toddler is outside".
- `kClothingChangeHoursPlayerChoiceIsSticky` 0, so EA's own test for the player's choice never holds. That is why the fix compares the times itself.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `coatinside` | on | 99000 / 99001 / 99002 | a Sim who still wears his coat inside takes it off before his next walk through the house |
| `coatback` | on | 99003 / 99004 / 99005 | a Sim who wore a special outfit under his coat gets that one back, not the first special outfit he ever had |
| `costumecoat` | on | 99006 / 99007 / 99008 | a trick-or-treat costume also stays on when the Sim gets cold or steps onto a porch or terrace |
| `toddlercoat` | on | 99009 / 99010 / 99011 | a toddler's snowsuit comes off inside when the Sim who carries him wears no coat, and when he crawls in by himself |
| `touristcoat` | on | 99012 / 99013 / 99014 | tourists on duty may put on a coat, as paparazzi may |

99015-99019 are spare.

## coatinside

- Cause: EA takes the coat off only at the end of a walk that began outside, ended inside and succeeded. A new order, a cancel or a blocked last step ends it without success, and the next walk begins inside.
- When: Every winter day: the family comes home and gets the next order just inside the door. The coat stays on until the next trip out. The own choice to take it off does not help: it is scored by the cold a Sim feels, and that is nothing in a warm house.
- Fix: before a walk that begins and ends inside, a Sim who still wears a coat takes it off with EA's own method and one spin, as EA does for pyjamas at the same place. He does it once per way in, and keeps the coat when

  - the player chose it. EA notes the time of the player's last choice; the Sim is left alone until he was seen in other clothes after it;
  - he works there (service, role on duty) or something forbids other clothes;
  - he is in an emergency (anything above a player order);
  - he goes to a hallway of an apartment house: EA puts coats on there.

  An order of the player is carried out as given; the spin comes first.

## coatback

- Cause: when a coat goes on, EA stores only the category of the clothes under it. For special outfits it then goes back to number 0, the first one the Sim ever got.
- When: A Sim who has been a mermaid, a singer or a skater wears another special outfit in the cold: after the coat he stands there in the old one.
- Fix: when the coat goes on, the fix remembers which special outfit is under it, by EA's own key, because the numbers move when outfits come and go. When the coat comes off he gets that one. After a load the note is gone: with one special outfit he gets that one, with several he gets everyday clothes. Other clothes need no change: the player's pick is always number 0 there.
- Repaired: the note stayed after the coat was off. When the player later picked a coat in Change Outfit, over everyday clothes, the Sim came in and stood there in the old special outfit. The note is for the coat EA put on: it is dropped when EA next asks about a Sim who was seen without it, and it does not count once the player has chosen clothes after it was made. EA's own stored "special" can outlive its coat in the same way (the coat came off for a bath, or the player picked everyday clothes, and EA clears it only when it takes a coat off itself; a coat put on for cold does not renew it). Then he gets everyday clothes too. Limit: a player who changes clothes while EA's coat is on also ends the note, so he then gets everyday clothes and not the special outfit. (1 Jan 2027, proven in game, run solo-1843r)
- Also repaired: when he leaves for work, school or a place with other clothes while the coat is on, EA stores the new clothes, and the note follows that. What EA stored for an older coat (it is not cleared when that coat came off in another way, and a coat against the cold stores nothing) does not count: he gets everyday clothes. These two cases have no check of their own.

## costumecoat

- Cause: EA keeps the costume on when its wearer goes out or leaves the lot, but forgot the two other reasons for a coat: he gets cold, or he steps from a room onto a porch or terrace.
- When: Spooky Day evening at 32 F or below: the child waits on the porch or walks to the next house and swaps the costume for a coat.
- Fix: EA's own costume test also answers for these two reasons, on the days EA allows trick or treat. The own choice "change into outerwear" is not offered to him meanwhile, because it would do nothing.

## toddlercoat

- Cause: toddlers get a snowsuit at 40 F and below, adults a coat at 32 F and below. EA undresses the toddler only together with a carrier who takes off his own coat, and its test for walkers asks for children and older.
- When: Late fall to early spring: at 33 to 40 F the parent wears no coat, brings the toddler in, and the snowsuit stays on all day. The same for a toddler who comes in by himself.
- Fix: at the end of a walk inside, whether the Sim arrived or not:

  - a Sim without a coat who carries a toddler in a snowsuit does EA's own spin for that and the toddler gets his indoor clothes;
  - a toddler who came in by himself changes without a spin.

  A snowsuit the player chose stays on.

## touristcoat

- Cause: EA lets nobody with an active role put on a coat, except paparazzi. The shipped role table keeps merchants, bouncers and other people on duty from getting cold, but not tourists.
- When: Winter in Starlight Shores and Moonlight Falls: tourists are out from 14:00 to 3:00 without a coat and can freeze solid.
- Fix: when EA's test says no to a tourist on duty in the cold, it is asked again with the role at rest. Every other condition stays, also those of a mod.

## Overlap

- simler90's core mod replaces three methods here. All five hooks run its version and add to it:
  - `Sim.CanSwitchToOuterwear`: it refuses a coat to performers on stage, to firefighters on a call and at a wedding. `touristcoat` asks its version, so those refusals stay.
  - `Sim.GetCategoryAndIndexToUse`: it repairs a wrong number for work clothes. `coatback` changes only the number of special outfits, after it.
  - `RoutingComponent.DoRoute`: a null check. Not hooked here; `toddlercoat` uses `UpdateDynamicFootprint`, which it leaves alone.
  - Players with that mod see the same five repairs. None has to stand down.
- `outfitofflotstale` (#1546) and `bathpjpick` (#1547) hook `GetOutfitForClothingChange` for other reasons, `transformbakeonce` hooks `GetCategoryAndIndexToUse`. All call the original; any order works.
- `swimindoors` (#1791) hooks the same walk check for swimwear. It acts on Sims outside, this one on Sims inside.
- `outerwearrestore` stores what a cold Sim wore. Its correction (branch `fix/swimcoat1222`) keeps swimwear out. `coatback` does not depend on it.

## Looked at and left alone

- A Sim who ends his walk just inside the door and gets no new order keeps the coat until he walks again. EA has no moment to ask there.
- EA stores swimwear too when a Sim in swimwear walks from a room into the cold garden. He gets it back when he comes in, as EA has it.
- Tourists still do not go inside by themselves when they are cold: EA refuses that to every role.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
