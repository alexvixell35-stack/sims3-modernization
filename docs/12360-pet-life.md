# 12360: everyday life of pets, five small gaps

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/PetLife.cs`, one line in `FacilityPlan.cs`,
repro steps `mods/ts3agent/src/plugin/Handlers/ForcePetLifeHandlers.cs`. No tuning file changes and no number of our own.
Counters are would (switch off) / fixed (switch on) / errors. All ON by default: EA bug fixes. Nothing of ours is saved.

### `catfishpresent` (118301-118303)

- **Player sees:** a Sim tells the cat to go and catch a fish. The cat fishes and keeps the fish. Birds, beetles and lizards it lays at his feet, with the reactions and the friendship of a present.
- **Cause:** for every other prey EA passes the Sim's id on to the hunt and then to `PresentTo`. The fishing order gets only the place; nothing in it knows who asked. EA's faster learning for a Cat Person's cat is missing for the same reason.
- **Fix:** the fix remembers who sent the cat. When the fish is in the cat's inventory it gives EA's own `PresentTo` order for that Sim, and the cat learns with EA's Cat Person factor during the trip.
- **Only when the Sim is near:** EA picks the pond at random from the home lot and all community lots. The cat brings the fish only to a Sim whom EA's own "Present to" list would offer at that moment (same lot, or within 10 m, and acquainted). Otherwise it keeps the fish, as today.
- A cat with hunger at EA's limit still eats the fish at the water: that is EA's written rule for fishing.
- An order that was saved before the cat got to the water does not remember the Sim after the load; the cat then keeps the fish.

### `alphafish` (118304-118306)

- **Player sees:** the lifetime reward Alpha Pet ("results from hunting are greatly improved") does nothing for a cat that fishes.
- **Cause:** the cat's other hunting rolls multiply the chance by EA's factor for the reward. The fishing roll reads the raw numbers.
- **Fix:** the same factor on that one roll. EA's roll method is hooked, but it acts only inside a running fishing order of a cat with the reward.

### `loyaldog` (118307-118309)

- **Player sees:** a Loyal dog is no quicker to become a best friend than any other, a Friendly one is.
- **Cause:** EA's number is named and commented "friendly or loyal pet", but only Friendly is asked. **From the name and the comment, not from a text in the game.**
- **Fix:** a Loyal pet gets the same step. A pet with both traits gets it once. EA's roll and all other conditions stay.

### `catfishmeal` (118310-118312)

- **Player sees:** a hungry cat eats its catch at the water and is less hungry, but gets no moodlet. A cat that eats a fish from its inventory gets one.
- **Fix:** EA's moodlet for an eaten fish (`Tasty`, "from eating fish") when the cat has eaten its catch.
- **EA's intent is likely, not proven:** nothing says that the moodlet was meant here. Which moodlet fits is our choice: it is the one EA gives for eating a fish it already had.

### `petsingmore` (118313-118315)

- **Player sees:** "Howl along", "Yowl along" and "Tap hoof" are missing at a party in a fairy house.
- **Cause:** the fairy house says yes to pets singing along while a party runs, but the order is never added to it. Stereo, jukebox, karaoke machine, piano and band instruments add it.
- **Fix:** the order is added when the house starts up. It shows only while a party runs, by EA's own test. A changed switch counts from the next load.
- **Not done: the wall speaker.** It has the same gap, but the order walks the pet to between 0.5 and 4 m of the object, and code alone does not show whether that works for one on a wall.

**Downside:** `catfishpresent`: the cat no longer has the fish afterwards, it lies on the ground, and a present can also be taken badly, as with every other prey. `alphafish`: more fish for such cats. `loyaldog`: a pet has one best friend, so a Loyal dog can settle on somebody sooner. `petsingmore`: pets near a fairy house party can start to sing on their own.

## With `felinefisher` (#1915)

That switch changes which fish is caught (`GetCaughtFishType`). This branch does not touch that method and hooks the whole trip, the roll before it and the order; both work together in either merge order. Neither branch builds on the other. The usual shared lines (counter size, switch lists) can still conflict. Read from code, not built together.

## Repros

- `catfishpresent-force`: SIMULATED, needs no pond (the place in the order is marked as sea, EA's test refuses the order anywhere else; nobody goes there). EA's step after the talk is called directly and gives a cat made for the test the fishing order. A fish is put into its inventory, and the steps of the fix around EA's `Run` are called with that order: for itself, for a Sim on another lot (controls) and for a Sim on the same lot. Read at once: the order to bring the fish, and the learning per hour. The talk, the way to the water, the catch and the walk to the Sim are not measured.
- `alphafish-force`: a real fishing trip with the chance set to 1 in 100 and the reward's factor to 100, so that one trip decides. The control, a cat without the reward, fails by chance once in 100 runs.
- `loyaldog-force`: EA's check is called directly with the chance set to 1. Controls: neither trait, Friendly, Loyal below and above both limits. It does not show how long it takes in play.
- `catfishmeal-force`: a real trip with a hungry cat. Control: a cat that is not hungry keeps the fish and gets no moodlet.
- `petsingmore-force`: a fairy house from the catalog with a stand-in party; with the switch on a dog has to walk there and start to sing. It does not show that pets do it on their own.

Save (2026-12-26): while the cat fishes, the hook holds only EA's own objects and finds its note again by the task, so a save made meanwhile can write the action. After a load the note is gone and the order ends as in EA.
