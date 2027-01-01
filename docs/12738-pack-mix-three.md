# 12738. Outfits, curfew and case lots where packs meet (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-14a). Source `mods/ts3fixes/src/PackMix3.cs`, check `PackMix3Checks.cs`. No tuning file changes, nothing new in a save. Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `mascotspot` | on | 124340-124342: special outfits moved to the front (off) / left at their place (on) / errors |
| `skatecoat` | on | 124350-124352: skaters who changed on the way and are not noticed (off) / skating clothes made again (on) / errors |
| `resortcurfew` | on | 124360-124363: questions in which a guest counted as out (off) / as at home (on) / errors / of these: children left alone |
| `caselots` | on | 124370-124373: cases with a lot nobody can go to (off) / cases drawn from good lots (on) / errors / lots left out in all |

## What happens

**Two outfits swap their names** (University Life with Island Paradise, World Adventures or another pack with special outfits). A household with a mascot's uniform can put it on at a dresser. After that `Sim.MarkUserDirectedClothingChange` moves the picked outfit to the first place of its category, so that it is the one worn from then on. The special outfits (tail, diving gear, beekeeping suit, mascot) are all in one category and are looked up by place in a table, and that table is not moved along. With one other special outfit the two names are exchanged for good: a mermaid swims in the llama costume, "take off costume" is not offered, and the next time the costume is made the real tail is deleted. Needs a household in which a service mascot has come to live.

**The coat is gone after skating** (Seasons). `SkatingRink.Skate.ApproachRink` copies the clothes for the skates, and notes what to put on afterwards, before the walk to the rink. A Sim sent from inside the house in the cold changes into the coat during that walk. She then skates in her house clothes, and puts those on again afterwards, in the snow. Who is already outside in a coat is not affected.

**Curfew for resort guests** (Island Paradise). `Sim.IsSupervised` and `Sim.EnforceChildCurfew` know the home, a sleepover and a grown family member nearby, but no resort. A teen who is checked in and has no grown family member on the lot counts as out: moodlet, sent home, or fetched by the police. A child is taken out of bed to follow a parent more than 25 m away, or sent home, and the player cannot cancel it. The game's own trip home (`GoHome`) does leave guests of a resort alone, so the curfew looks forgotten; no line says so.

**Private eye cases on places nobody can go to** (Ambitions with Island Paradise). Three cases (the stolen flamingo, the missing book, the spa) mark two more lots to snoop on besides the right one. `OpportunityManager.FindValidTargets` draws them from every lot of the world that is not a home: dive sites, ports and islands nobody has discovered yet among them. The trip is wasted, and a hidden island is given away.

The same four methods in simler90's core: `ApproachRink`, `IsSupervised`, `EnforceChildCurfew` and `FindValidTargets` are the same as the game's. `MarkUserDirectedClothingChange` has another rule for work clothes there, which stays; for special outfits it is the same.

## The fix

- `mascotspot`: an outfit of the special category stays at its place. That the player picked it is noted as before. **A save whose names are mixed up already is not repaired.**
- `skatecoat`: when the clothes changed between the start and the rink, the skating clothes are made again from what the Sim wears now, and that is what comes back afterwards. Who took on another shape on the way (werewolf, ghost) is left to the game.
- `resortcurfew`: a teen or child on the guest list of the resort he is on counts as at home: for teens the moodlet, the way home and the police, for children the order to follow a parent or go home, and for both the warning an hour before. It asks the guest list itself, not the game's `Lot.IsCheckedInResort`, which also says yes to the owner of the resort. Trips home that the player ordered go on. After the check-out everything is as before. `secondhomecurfew` uses the same question for a second home; each passes on a yes of the other, so the order does not matter.
- `caselots`: for cases that ask for lots only, the other lots are drawn from places one can go to: no dive sites, ports, undiscovered islands, houseboats, hidden tombs or base camps. Schools, police stations and offices stay in: a detective can go there. Places that are open at this hour come first, then those open at another hour. If too few are left, the game's own draw fills the rest. The right lot is always among them. In a town without such places the game's own draw runs unchanged. Cases that are running already keep their lots.

Not covered: `LotManager.ChooseNewTeenHangout` also draws from all community lots. Skating on a frozen pond uses other code.

## Test

`mascotspot-force`, `skatecoat-force`, `resortcurfew-force` and `caselots-force`, all four in one world: Sunset Valley with Seasons, University Life and Ambitions installed. Each makes its own Sims on an ordinary community lot and takes them away. Real dive sites, ports and islands are not met there. Stand-ins: a resort manager on an ordinary lot and a home for the test family (`resortcurfew`), the kind of some lots (`caselots`), all for the length of one step. In `skatecoat` the coat is put on by the check as soon as the walk begins, because the game does that only in the cold; the rest is the real skating order on a rink the check makes and puts on the first community lot with room for it. The police themselves are not run.

## Result (2027-01-01, run multi-14a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `mascotspot` | Two special outfits, the second is picked at the dresser: the two names are exchanged. When the picked one is taken away, the other one is gone | Each name keeps its own outfit, and the other one is still there. The choice of the player is noted in both cases |
| `skatecoat` | A Sim who puts on a coat on the way to the rink skates in the house clothes and stands there in them afterwards | She skates with the coat and has it on afterwards |
| `resortcurfew` | A teen and a child who are guests of the resort count as out, and the child is sent away | Both are in order as long as they are checked in. Before and after that the curfew counts as always |
| `caselots` | Out of 40 cases some get a lot nobody can go to | None of 40, always three lots with the right one first. With no other lot left the game still finds three |

Forced: the coat was put on by the test, because the town was not cold; the resort was a stand-in on an ordinary lot; ordinary lots stood in for a port, a dive site and a hidden tomb. Not shown: the police at the door, and a whole case played in an island world.
