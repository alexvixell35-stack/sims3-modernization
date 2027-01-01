# 12689. The cook's quest that never starts, and two things quests leave behind (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2404a and solo-2404c). Sources `mods/ts3fixes/src/CookQuest.cs` and `CookQuestChecks.cs`. No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `groupservings` | on | 122590-122593: accepts that stop with an error (off) / accepted (on) / errors / imported with their recipe |
| `questflagleft` | on | 122600-122603: flags left behind (off) / taken off (on) / errors / kept, another quest needs them |
| `refusedgoods` | on | 122610-122613: given before the answer (off) / given on acceptance (on) / errors / held back |

## What happens

- **Group servings of a recipe** (`CulinaryCareer_MakeGroupServings`, offered by the Culinary career at levels 3 to 6). This is the only quest whose target is a recipe. `OpportunityManager.AcceptOpportunity` asks every target that is not a body for its Sim id, so it stops with an error. By then the listeners are set, but the quest is not in the history, not in the list of running quests and not in the panel. Every accept fails.
- **The protection flag** (`MiniSimDescription.ProtectionFlag.FullFromOpportunities`). Accepting a quest puts one on the target. It keeps the town's own story from moving that household away. When the target's body leaves the world, the quest is put on hold and the game keeps only the Sim's description. `Opportunity.RemoveProtection` looks for a body only, so a quest that ends while on hold leaves its flag there, and it is saved.
- **Goods of a refused quest** (`OpportunityManager.SetupObjectsPreAcceptance`). It runs before the window asks. After a "no" the game takes back one object, `SetupObject`. Ingredients, elixirs and the unlocked kind of book are not that object. Four culinary quests (for example three excellent onions) and two political ones (memoirs, life story) are of this kind.

## The fix

- `groupservings`: the game's method runs once, from start to end, while the recipe is out of its way. The panel is refreshed inside that method and counts the group dishes the Sim carries, which needs the recipe, so until the recipe is back the count answers with the last number. Then the recipe is put back, and the name and the description in the history are written again with it. So every listener is set once. The quest window before it was right.
- `questflagleft`: for a quest on hold one flag is taken off the Sim. It stays when the Sim does not have more flags than the other quests of the family need, counted from their history. Quests that end in the same update are not counted, although the game takes them off the list only after the last one has ended. So when a townsperson with two quests dies, both flags go.
- `refusedgoods`: these goods are held back while the window is open and given when the quest is accepted, before the listeners are set, which is the game's order. Quests that start without a window go the same way. When the Sim already has a quest of that kind, nothing starts and nothing is given.

## Where else a recipe as target matters

| Place | Found |
|---|---|
| Name, description, hint, panel, turn-in test | right, they know a recipe |
| Finish, failure, cancel | right |
| Save and load | right, the recipe is saved with the quest |
| Import after a trip or an early departure (`AddOpportunityFromTravel`) | repaired: the game drew a new recipe and then refused the quest, because such a target belongs to no world. Now it goes on with the recipe of the stored name |

## Not covered

- Flags that an old save already has stay. Nothing tells them from those of a running quest of another household.
- A quest giver whose body is gone.
- A quest that waits for another world and is cancelled there from the panel. It exists only in the history then, and the game's cancel does not touch flags, so its flag stays. The family members who stayed at home are not seen from there, so it is not known whether one of their quests needs the flag.
- A quest that was imported after a trip while its target had no body. The game does not remember the Sim on such a quest, so its flag stays too.
- The import does not find the recipe when the language was changed during the trip. Then the quest stays on hold, as before.
- The game draws from all recipes the Sim knows. Whether each of them can be made for a group was not checked.

`oppcategoryprotect` (the same accept method) and `questsimsafe` (docs/12396) go on working: the first is called before or after this one, the second does not read the flag.

## Test

`groupservings-force` and `refusedgoods-force` run in one step on a played Sim with room for a career quest and put everything back. For `groupservings-force` the Sim is selected and carries a group dish, as the panel looks at it during the accept. `questflagleft-force` makes a test Sim in a set-up step, gives two quests for her and takes her out of the world. The step after it ends one quest after the other. Then the same is set up again, and the game's own update ends both quests at once because she died. The window itself is not opened: for "no" the test makes the same calls as the game.

## Result (2027-01-01, runs solo-2404a and solo-2404c)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `groupservings` | The quest is accepted by a Sim who carries a group dish | Stops with an error, no quest | Runs, with its recipe in the text |
| `groupservings` | The quest is stored and read back as on a trip | (no quest) | The same recipe |
| `questflagleft` | Two quests for a Sim out of the world end one after the other | Both marks stay | One mark goes with each quest |
| `questflagleft` | That Sim dies and both quests end in one update | Both marks stay | Both marks are gone |
| `refusedgoods` | The quests are refused | 3 onions kept, the kind of book unlocked | Nothing kept, nothing unlocked |
| `refusedgoods` | The quests are accepted | 3 onions, the kind of book unlocked | The same |
| `refusedgoods` | A quest starts without a window | The kind of book is unlocked | The same |

Forced: the game's own ways to give, refuse and end a quest. Not seen in a natural run.
