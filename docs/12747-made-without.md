# 12747. Sims who are made without something they need (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-18a, multi-18b). Source `mods/ts3fixes/src/MadeWithout.cs`, check `MadeWithoutChecks.cs`. No tuning file changes. Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `robotstylist` | on | 124680-124682: shifts of a robot stylist without the right to work (off) / with it (on) / errors |
| `mermaidtraits` | on | 124690-124692: mermaids of the shared household found without traits (off) / given them (on) / errors; 124693: draws taken back because a trait is not meant for mermaids |
| `straytraits` | on | 124700-124702: strays found without traits (off) / given them (on) / errors |
| `robotbutler` | on | 124710-124712: robot butlers without one of the two chips (off) / given them (on) / errors |
| `botnausea` | on | 124720-124722: Plumbots who throw up at the exit (off) / shiver (on) / errors |

## What happens

**A robot stylist gives no makeover** (Ambitions with Into the Future, a salon in Oasis Landing). The game fills the stylist's role there with a robot. The tuning of "Give Makeover" and of waiting at the station bars robots (`ExcludingTrait` RobotHiddenTrait), and for a Plumbot `Autonomy.CheckAvailability` looks at that for ordered actions too. So the stylist's half of the makeover is refused, and the customer's order ends without a word.

**Mermaids without traits** (Island Paradise). `NPCMermaidManager.RefreshMermaidHousehold` makes a Sim, adds the tail and a name, and stops. Roommates and other townspeople made the same way get traits. These mermaids are met at the dive sites and can marry or move in, still without a single trait.

**Strays without traits** (Pets). The makers of shelter cats and dogs, of horses and of unicorns each give traits. `StrayCatCreator` and `StrayDogCreator` do not, and the adoption does not either. An adopted stray stays without traits for life.

**Robot butlers who cannot clean** (Late Night with Into the Future, a house the family owns in Oasis Landing). About 50 cleaning orders ask a robot for the Cleaner chip, and as many orders with babies for the Robo-Nanny chip. They count as the maid's or the babysitter's work, not the butler's. `Service.AddRobotTraitChips` gives Ability to Learn and two to four others by chance, so most butlers lack one of the two.

**A Plumbot throws up** (Seasons with Into the Future). At the exit of the haunted house the game draws one of four reactions, one of which is throwing up. Nothing asks whether the visitor is a Plumbot.

## The fix

- `robotstylist`: a robot on duty as a stylist gets the work motive of that role, the way services do it for their workers. The game's own rule then lets through the orders of that work, which are just these two. It is taken away at the end of the shift or when the role is lost. A robot without the job is refused as before.
- `mermaidtraits`: after the daily refill, and at the load of a world, members of the shared mermaid household without a visible trait get traits with the game's own draw for roommates (`Genetics.AssignRandomTraits`). That draw does not ask whether a trait suits the kind of Sim. The shipped table bars one trait for mermaids, Hydrophobic (fear of water). If it is drawn, it is taken out again and another one is drawn. `TraitManager.AddRandomTrait` does ask, but it makes all needs of a Sim in the world anew, so it is not used here.
- `straytraits`: a new stray gets as many traits as a shelter pet (`kPetTraitNum`, 1 to 3). The same for strays in the pool at the load of a world, and at the latest when one is adopted. Deer and raccoons cannot be adopted and stay as they are.
- `robotbutler`: both chips are put into free places when the butler service sets up a robot, and at the load of a world for those in its pool. The other chips stay.
- `botnausea`: the queued order is taken out again before the walk away from the door, and the shiver, which is one of the four reactions, is played where the game plays it.

`mermaidrefill` (#1676) adds mermaids of its own in the same method: the traits are looked at once more when the call is over, so the order of the two does not matter. `robotfire` (#2485) gives robot firefighters their trait and touches neither the butler nor the chips. `newpetname` uses the same end of an adoption; they work together in either order.

Not covered: mermaids and strays who already live in a family. Traits and chips that were given stay in the save when a switch is turned off.

## Test

`robotstylist-force`, `mermaidtraits-force`, `straytraits-force`, `robotbutler-force` and `botnausea-force`, all in Sunset Valley with Sims of their own that are taken away again. The stylist's shift and the makeover are real, with the home lot in place of a salon. For a robot's waiting at the station the game's own test is asked before it goes there by itself; that it walks there and stands is not watched. The mermaid household is replaced by an empty one for the calls. 250 more draws and one planted fear of water prove that no mermaid keeps a trait not meant for her. The town counts as Oasis Landing only while a butler is made. The haunted house stands in a park for the test, and what is drawn at its exit is set for each visit. Not tested: the load of a real older save.

## Result (2027-01-02, run multi-18a and multi-18b)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `robotstylist` | A robot on duty refuses the makeover and may not wait at the station | It finishes a real makeover, as a human stylist does in the same test, and may wait there. Before and after the shift it is refused |
| `mermaidtraits` | A mermaid the game makes has no traits | She has them, and so has one of an older save. Never fear of water in 250 more draws. One in a family is left alone |
| `straytraits` | 0 of 6 strays have traits | 6 of 6 have one to three. A stray already in the pool gets them at adoption |
| `robotbutler` | New robot butlers lack a chip, may not clean the toilet or look after babies | Both chips, and both are allowed. One of an older save gets them too |
| `botnausea` | A Plumbot throws up at the exit of the haunted house | It shivers. A human still throws up |

Forced: the home lot stands for the salon, and the draw at the exit is set by the test. Not shown: a real salon or butler in Oasis Landing, a robot that walks to its station by itself.
