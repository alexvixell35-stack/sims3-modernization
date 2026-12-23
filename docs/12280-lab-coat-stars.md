# 12280. Chemistry table, telescope and guests in the yard (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LabStars.cs`, checks in `LabStarsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes and no number of our own. All code claims are [verified, decompiled],
unless marked otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `labcoatkeep` | on | 116033 / 116034 / 116035 | the lab coat, audition or recital costume one use added leaves the career outfits after that use |
| `starlist` | on | 116036 / 116037 / 116038 | stars named before a load are still known, those of another save are not |
| `ghostlook` | on | 116039 / 116040 / 116041 | a ghost in the telescope gets a reaction from every Sim |
| `potionagain` | on | 116042 / 116043 / 116044 | "Continue" for a potion that is finished already is dropped |
| `yardhost` | on | 116045 / 116046 / 116047 | a guest talks only to a host outside who can let him in |

116048-116062 are spare.

## labcoatkeep

- Cause: for the chemistry table `CreateOutfitForSim(..., Career, ..., addOutfit: true)` appends the coat to the Sim's career outfits. Afterwards EA calls `Outfits.Remove(key of the coat)`. That table is keyed by outfit category, so nothing is removed. Each "Make potion" and "Discover" leaves one more entry, saved with the Sim. `SchoolRabbitHole.AttendAudition` and `AttendRecital` do the same with the costume of a child in ballet or scouts.
- What the player sees: a Sim without work clothes (no job yet, self-employed) has the coat as his first career outfit, and wears it whenever the game asks for career clothes.
- Fix: after EA's `Cleanup` of the order the very entry this order added (the same object, not one that only looks the same) is taken out, with EA's `RemoveOutfit`. So an outfit of the player or of a job stays, also when it looks exactly like the coat, when the Sim gets a new job meanwhile, or when two coats were added. If the order's entry is gone already, nothing is taken out. If it is the last of its kind and he still wears it, it stays.
- Limits: a Sim who leaves the world in the middle of an order keeps the coat, as today. So does one whose outfits were rebuilt meanwhile (the entry is then another object). Whether the entry is still the same object after a save and load in the middle of an order was not checked; if not, the coat stays, nothing else can go.
- `Cleanup` runs at every end of an order: finished, cancelled, fire at the table.
- simler90's core mod replaces both `Run`s of the table and `MakePotionBase.Cleanup` and takes the coat out itself. The count of entries has then gone down during `Cleanup`, and this fix does nothing. It has no replacement for the school, so the fix works there.
- Coats already in a save stay. A player's own career outfit and an old coat cannot be told apart for certain.
- By hand: "Plan Outfit" at a dresser or mirror opens the clothing screen, which has a career category with a delete button for each outfit [read in the UI code, not tried in game]. Whether the button is offered for the last remaining outfit was not checked.
- Save-relevant: the save holds fewer outfits. Save test: `labcoatkeep-save`.
- Not built: the store's massage table appends a towel each time. Its other exits were not read.

## starlist

- The data is in the save: each Sim's Logic skill keeps his finds (`LogicSkill.mDiscoveredObjects`, with name, finder and value). Only the telescope's common list `Telescope.DiscoveredObjects` is a plain static, empty after a start of the game and never cleared when another save is loaded.
- What the player sees: after a load no Sim comes across the stars the family named before. After loading a second save in the same session the notice can name a star and a Sim of the first one.
- Fix: the list is cleared at each world load, and filled before the first look at the galaxy from the finds saved with all Sims of the world, the dead with a grave too. Nothing is added to the save.
- What the player loses: with an empty list EA makes the first find after each load a new one for certain, with its money. With a filled list the shipped chance (0.75) counts from the start, so in one of four cases he first comes across a known star and goes on searching. In EA's code the certain find belongs to "nothing has been found yet" (there is nothing to come across again), and within one session it happens only once. That it came back with every load follows from the lost list; we read it as a side effect, not as a gift EA meant. A family without finds keeps it.
- Finds that came with a family from the library belong to its Sims and are in the list too.
- After a trip the same happens: the travelling family's finds come with their skills.
- Save test: `starlist-save` (reads only what EA saves).

## ghostlook

- Cause: `Telescope.PickSim` chooses a reaction to a ghost only for Mean Spirited, Childish, Loner, Neurotic and Coward. Every other Sim shows nothing, but the method says that something was shown, so EA does not show a star instead.
- Fix: such a Sim gets one of the three reactions EA draws by day for a Sim he does not know (surprised, laugh, wonderment), with the ghost's picture in a neutral balloon. EA's code gives no reaction for these Sims at night; taking the one from the day is our choice.
- Sims with one of the five traits keep EA's reaction. How often a ghost is seen stays.

## potionagain

- Cause: "Continue" is fixed when the menu opens. Clicked twice, both orders wait in the queue (`InteractionQueue.Add` does not look for doubles). The first one finishes the potion, the progress goes to 0. The queue asks the test again before the second one starts (`InteractionQueue.RunTest`), and that test only asks whether he knows the potion. `Run` takes no money from a continued order, so it makes a whole new potion for nothing.
- Fix: the test says no to an order of the player to continue while no potion is under way. One potion, one payment. If the first order is cancelled half way, the second one goes on, as today.
- Two different potions ordered one after the other are both made: neither is a "Continue" order, and only those are ever refused. The same goes for the same new potion ordered twice.
- Orders Sims give themselves are left to `potionorder` in #1741.
- Not built: a new potion ordered while another one runs takes over its progress when that one is cancelled. Both are paid; what the player wants there is open.

## yardhost

- Cause: `Lot.CheckForHostWhenVisiting` takes the first Sim of the household who is at home and outside. A baby or toddler, or somebody asleep, is taken too. "Chat" and "Ask to Go Inside" need a child or older on both sides in the shipped social data, so with a toddler the talk is refused. EA's way back to the doorbell is only for a failed walk, so the guest stays in the state "host outside".
- Fix: babies, toddlers and sleepers are passed over. Is somebody else of the household outside, he is the host; if not, the guest goes on to the door or the call box exactly as EA has it with nobody outside, and leaves by EA's rules if nobody answers. EA's own call box also passes over sleepers. Children stay hosts: the social data allows it. EA's own choice of a host for a guest who was let in leaves out toddlers and younger only (`FindMostFriendlyHost`).
- The same method is used when a descendant from the future comes to stay; he gains too.

## Proof status

Not run in game yet. Forced repros `<switch>-force` with queues `force-<switch>-1223`; save tests `labcoatkeep-save` and `starlist-save` with queues `<switch>-save-1223`.

| Repro | What it does | Not covered |
|---|---|---|
| `labcoatkeep-force` | an NPC puts the coat on with EA's own code, the order ends as a broken-off one | a whole potion; the school |
| `starlist-force` | a named star, an empty list as after a load, one look at the galaxy | |
| `ghostlook-force` | an NPC marked as a ghost, one look at night through EA's own callback | a real ghost |
| `potionagain-force` | asks the test of the queue for one order with a half-done and with a finished potion | two real clicks |
| `yardhost-force` | Sims in the yard at home are marked as asleep, the lot is asked for the host | a toddler, a real visit |
