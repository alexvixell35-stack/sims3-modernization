# 12745. Second homes, moves and admirers (2027-01-01)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MoveHome.cs`, check `MoveHomeChecks.cs`. No tuning file changes, nothing new in a save. Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `burglarhome` | on | 124580-124582: burglars safe from a fight (once each), arrests and looks for the police missed (off) / put right (on) / errors |
| `botmovein` | on | 124590-124592: windows with other role Plumbots, shared households about to be removed (off) / put right (on) / errors |
| `roommatepets` | on | 124600-124602: yes of a Sim whose pets would stay alone (off) / turned to no (on) / errors |
| `admirerwait` | on | 124610-124612: alarms that end an admirer who is only waiting (off) / set for the next day (on) / errors |

## What happens

**The second home** (Island Paradise, real estate). `Burglar.CheckForBurglarSpawn` sends burglars to every home the family owns. Three later places ask for the family's first home only: the test of "Fight!" (`SocialTest.TestFight`), the arrest after a won fight (`SocialCallback.AfterFight`) and the burglar's look for the police every half hour (`BurglarSituation.WaitToBeFought.DoLotCheck`). In the second home a brave Sim and the officer are both refused, and the burglar leaves with the goods. If police are at the first home for another reason, the burglar waits for an officer nobody sent, and after a lost fight the officer of the first home is given the arrest in the other house.

**The move window for a Plumbot** (Into the Future). All role Plumbots of Oasis Landing live in one shared household. When one is asked to move in, or marries, the window lists all others as its family, under the internal name "ServobotHousehold", and they can be taken along. With more than eight others the window refuses the move. For the alien and mermaid households the game leaves the list empty and uses the Sim's own name.

**The last of a shared household.** When the only alien of the town moves in with a family, `Household.HandleLastSimsDeath` removes the alien household with its alarms. The game goes on using it, so alien visits and abductions stop until the save is loaded again. The mermaid and Plumbot households have the same lines.

**A roommate with pets** (University Life, Pets). `RoommateManager.CanBeRoommate` looks at the Sim alone. A friend who lives alone with a dog says yes, moves in without it, and the dog stays in a house without people. The move window refuses the same split.

**Admirers** (Seasons). A Sim attracted to yours has three daily alarms: a date call, a gift, a love letter. When your Sim cannot be played at that moment, because you play another family or the Sim is on a holiday without a body in town, each of them ends the admirer. The game never makes a new one for these two.

## The fix

- `burglarhome`: all three places ask for the lot of the burglary, also while police are at the first home: an officer there has no say in the second home and is left alone. Without an officer of its own the burglar leaves, as in the first home. During the end of such a fight `Service.GetSimsAssignedToLot` answers for the burgled home. The other rules of the fight stay. Works with `parentfight`, `topdogloser` and `burglarwaitcop`.
- `botmovein`: before the window opens, and after its button to start again, the list is emptied and the Plumbot's own name is used. The shared alien, mermaid and Plumbot households stay when their last member leaves. No household limit is raised.
- `roommatepets`: no, when a pet would stay and no living person of teen age or older does. No pet is moved. Children left alone are the matter of `roommateparent` (docs/12368, an open pull request), which counts people only. Both work alone and together.
- `admirerwait`: the alarm that rang is set for the next day and nothing else happens: no call, no gift, no extra chance. Dead or removed Sims, two Sims of one home and every other case keep the game's own answer. An admirer has never more than three alarms.

Not covered: admirers already lost in a save, and those lost on a trip, where the game takes all of them down with the town. After the move the game gives the shared household the name from the window, as it does for aliens.

## Test

`burglarhome-force`, `botmovein-force`, `roommatepets-force` and `admirerwait-force`, all in Sunset Valley with test Sims that are taken away again. Stand-ins: a neighbour's house is the second home, since none of the three places asks who owns it. Test families take the place of the shared households for one step. The move window is kept shut by the game's own mark for a video being taken, so its list is read without a dialog. The two admirers are Sims without a body, neither of them in the played family.
