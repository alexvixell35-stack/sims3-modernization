# 12351: traits at places EA forgot (Suave Seller, Born Salesman, Natural Cook, Born To Cook, Perfectionist)

2026-12-23, built, NOT RUN in the game. `mods/ts3fixes/src/TraitPlaces.cs`, all four switches ON, read per call. Slots 118021-118050: would / fixed / errors. Queue `traitplaces-1223`.

| Switch | Slots | Player effect | Downside |
|---|---|---|---|
| `suavesellershops` | 118021-118023 | a Suave Seller gets 15 % more for books, comics, relics, gems, metals and nectar at their merchants, as for groceries | more money; our limit below |
| `botsellertraits` | 118024-118026 | Suave Seller (x 1.15) and Born Salesman count for a Plumbot sold on the pedestal, as at the bot shop register | more money for a bot; our limit below |
| `storeoventraits` | 118027-118029 | a Natural Cook burns nothing in the Store wood fire oven and on the teppanyaki grill, as on the stove | none found |
| `storeovenquality` | 118030-118032 | Natural Cook, Born To Cook and Perfectionist cook better food there | one trait is worth a whole quality step (below) |

## suavesellershops

- Factor and rounding are EA's (`Grocery.ProcessObjects`, `kSuaveSellerSellMultiplierStore`, shipped 1.15). The selling list is built anew each time the window opens and `SellItem` pays the price of its entry: shown = paid, one entry per thing, nothing stays raised for the next Sim.
- Shipped numbers: price at the register: books and nectar x 1, comics x 1.25, relics, gems and metals x 1.15 of the list value; a Haggler pays 15 % less. A new book, comic or bottle loses 15 % (`kInitialStoreDepreciation`). EA pays 1.1 x value for books and comics, 1 x value for the rest.
- So a book or comic just bought sells back at 0.935 of its price (0.85 x 1.1): a loss. With the plain bonus it would be 1.075: a profit. The grocery has this profit already (EA's own).
- **Our limit, not EA's:** the bonus never makes such a sale pay. A thing EA buys back below the price paid for it brings at most that price. An unanalysed relic, an uncut gem or an unsmelted metal of a kind the relic merchant sells brings at most what he asks that Sim for the kind, and never less than EA's price. With Haggler too, plain relics get no bonus, because he asks less than EA pays.
- Full bonus: own books, own nectar, cut gems, bars, analysed relics. EA's 1.1 at the bookstore is not changed; a book that was not bought sells at 1.265 x value.
- A celebrity's discount (30 to 50 %) made reselling pay before; the limit does not know the discount.

## botsellertraits

`ServoBotPedestal.GetServoBotValue(Sim)` has one caller, the sell order: the same number is asked and paid. The seller is the Sim of the bot's household on the pedestal's use list. Both factors multiply, as in `BotShopRegister.GetValueOfSale`. Honored Roboticist and Bot Builder come on top afterwards, as before. Buying a bot uses another method and is unchanged.

**Our limit, not EA's:** with these traits a seller never gets more for a bot than the pedestal asks a buyer for it, EA's own price (value x 1.5, shipped). EA pays a Bot Builder 35 % more and a Sim with the moodlet Honored Roboticist 10 % more; with a seller trait on top that would be 1.55 to 2.05 of the value, and buying and reselling a bot would pay. The hook counts both extras beforehand. EA's own amount without the two traits is never lowered. Without the extras the limit is not reached (at most 1.38). `hagglerpedestal` (fix/bonuspacks1223, docs/12353) has the matching floor on the buyer's side.

## storeoventraits, storeovenquality

- `CheckBurn` rolls and tells the animation; for a Natural Cook a "burn" is taken back before anything plays. `Food.CheckForRandomFailure` spares him on the stove.
- `GetRecipeFood`: +15 points per trait (EA's tuning). Natural Cook only from Cooking 4 and in 20 % of the meals, EA's rule. Then EA's `CookingProcess.UpdateQuality`, the way of "Kick Up a Notch".
- Openly: a group meal in the kitchen is multiplied by 0.75, so a trait is worth 11 points there and 15 here. One trait is one step; from Outstanding (75 points) to Perfect (100) it takes two.
- Food below Neutral or burnt gets nothing; Neutral does.
- `fix/storewishes1223` (#2035) hooks `WoodFireOven.GetRecipeFood` too. Both merged locally (2026-12-23): text conflicts only, it builds. By code the hooks stack (`Patch` gives the later hook the earlier one's body): this one goes in first, so the cooked-meal event comes after the better quality. Not yet run together in the game: run `storeovenquality-force` and `storecookwish-force` on a build with both.
- Left out: the Perfectionist's happy reaction, the deep fryer.

## Repros (`<switch>-force`, off then on in one session)

Agent file `ForceTraitPlaces1223Handlers.cs`; each command is `<switch>_force`. Every run ends in BROKEN (off) or FIXED (on), or stops with an error; "setup:" is no verdict.

| Repro | Shows | Controls |
|---|---|---|
| `suavesellershops-force` | EA's selling lists for an own and a bought book, a comic (if the game has one), nectar, a cut and an uncut gem; one book sold: paid = listed. Second case, our limit: the bought book brings its price at most, the uncut gem what the merchant asks | before the trait; a second Sim without it; after the trait is gone |
| `botsellertraits-force` | EA's value of the bot for a Suave Seller, then with Born Salesman too. Second case, our limit: a seller with 35 % extra gets what the pedestal asks at most | no trait; a Suave Seller of another family |
| `storeoventraits-force` | EA's roll (chance 100 for the call), burn step and finished dish at the oven and the grill | no trait: burnt; Natural Cook with chance 0 |
| `storeovenquality-force` | the finished dish with one, two and three traits: one, two, three steps better | no traits, both places; a burnt meal |

Not shown:

- **A full cook order at the Store oven or grill.** The test machine has no Store content: EA's classes stand on the body of a toy xylophone, and the Store's animations can't run there. EA's methods are called one after the other instead. The burn roll gets a base game state machine, so that the animation then shows no burn is not shown.
- Natural Cook's own limits (Cooking 4, 20 % of the meals): set aside for the run.
- The question to the player and the payment when a bot is sold; a family member stands for the bot. No Bot Builder sells: the Honored Roboticist moodlet stands for the job, its factor set to 35 % for the call.
- The selling window itself; relics (same list and rule as the gems).
- The relic merchant's goods get a slightly cheaper ruby until undo, so that the limit has something to do.
