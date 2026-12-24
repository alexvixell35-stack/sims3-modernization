# 12332: the price shown and checked: party venue, a round for everyone, toy oven, bribe, boarding school

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/PriceCheck.cs`, checks `PriceCheckChecks.cs`
(`PriceCheck run`, `PriceCheck result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForcePriceCheckHandlers.cs`. No price and no tuning value changes.
All hooks are always installed (`Fixes.Apply`) and read the switch per call. "would" counts only with the switch off, "fixed" only with it on. A menu row is tested often, so these counters count tests and not orders.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `venuerentprice` | on | 117304 would / 117305 fixed / 117306 errors / 117307 free lot with a dead button (off) / 117308 button back (on) | the map for a party venue shows and checks the price that is taken |
| `roundfunds` | **off** | 117309 would / 117310 refused / 117311 errors / 117312 enough for the Sims served, though not for all on the lot | "Buy A Round" at a show venue needs the money |
| `toyovenfunds` | on | 117313 would / 117314 refused / 117315 errors | a plate from the toy oven needs the money its row shows |
| `bribeexact` | on | 117316 would / 117317 offered / 117318 errors | a private eye can bribe with exactly the money |
| `boardingfunds` | on | 117319 asked without the money (off) / 117320 text shown (on) / 117321 errors | "Yes" to the boarding school's call for money, without the money, is told that the money is missing |

Slots 117304-117340 are reserved for this doc (`kCounterSlots` 117341). 117322-117339 are spare; 117340 stays unused, the repros read it.

**`toyovenfunds` and `roundfunds` take away something that poor families got for free or too cheap by a bug.** To have it back: set `kToyOvenFunds` (or `kRoundFunds`) to `False` in the ts3fixes tuning. `roundfunds` is off unless somebody turns it on.

## venuerentprice

- Cause: the tick box "exclusive" stays ticked when another venue is picked. EA then writes and checks the plain fee. The renting takes the fee times 1.6 (shipped tuning) without a check.
- What the player sees: 400 on the map, 640 taken. With money between the two, everything the family has is taken.
- Fix: after a new venue is picked with the box ticked, EA's own handler of the tick box runs again. It writes the exclusive price and switches the confirm button. The fee stays as it is.
- Beside it: EA sets the confirm button only for lots with a fee. A free lot (the own home) picked after a venue too dear could not be confirmed. With this fix a venue is too dear more often, so a free lot gets its button back under the same switch.
- Only the party call shows fees in this map; its other users are not touched.
- Downside: a family without the money for "exclusive" can no longer rent it for less than its price by this way. It can untick the box.

## roundfunds (Showtime)

- Cause: the two sibling orders ("Order Juice", "Order Juice for Sim") ask for the price of a glass. "Buy A Round" asks for nothing; each glass is paid when it is served and the money stops at zero.
- **Why it is off:** the code passes a price to the row, but the shipped English text is only "Buy A Round". The player is never told what it costs, so a refusal would come as a surprise.
- Fix: the row is greyed out with the text of the siblings ("Insufficient Funds") when the family has less than the price of the Sims who can be served: those EA's delivery takes, so not the keeper, not Sims on stage, not Passport visitors. Babies and toddlers are left out too (our own choice: we do not know that they take a glass).
- As in the siblings, every Sim is tested and not only the played family.
- Downside: a family that can pay for some of the guests is refused. Guests who do not come for their glass are not paid, and nobody knows that before; so a family may be refused although the bill would have been smaller in the end.

## toyovenfunds

- Cause: "Bake Plate Of..." shows the price in the row (muffins 5, cookies 8, brownies 10, cupcakes 12) and never asks for it. The money stops at zero.
- Fix: the row is greyed out with EA's text for recipes, "You can't afford this recipe.".
- We looked for a sign that EA wants it free for poor families and found none: EA refuses a meal at the fridge the same way, and where a cook shops without money the sum goes to the unpaid bills. A single portion stays free.
- Not asked where the row shows no price: "Continue" with a plate in the oven (costs nothing), and the one recipe of a beginner without Ambitions.
- Downside: a poor child cannot bake a plate, only a portion.

## bribeexact (Ambitions)

- Cause: the bribe asks for more than its amount, so it is missing with exactly that amount.
- Fix: with exactly the amount EA's test runs once more as if the bribe were one less; every other condition stays EA's. The amount is put back at once, and the full sum is taken.
- For frugal Sims EA shows and takes the whole number (22 of 22.5); that number is used.
- Downside: none known.

## boardingfunds (Generations)

- Cause: a student at boarding school asks for money by phone (`PhoneCallBoardingSchoolNeedMoney.OnAnswered`). EA takes it only when the family has enough. "Yes" without enough money runs on as "No": the relationship drops and the player is told nothing.
- Fix: the same, plus EA's own text "Your Sim cannot afford this." (`Gameplay/Interactions/InteractionInstance:CantAfford`, used at the hospital). The enrolment's text is wrong here, it speaks of the tuition.
- The loss of relationship stays (shipped tuning: 5, before traits). EA has no sibling that spares it: the homesick call refused also costs relationship.
- How: neither the sum nor the answer can be seen from outside EA's method. So only a family with less than the most the school can ask is asked by our method, with EA's question, sum and consequences. All others stay with EA's.
- Counter 117319 counts such calls and not the answers: with the switch off nobody can see whether "Yes" or "No" was clicked.
- `boardingschoolmoney` (`Batch582eLogic.cs`, already in main) corrects the range of the sum. It hooks nothing here, and both ranges work. #2018 (docs/12331) does not touch the boarding school.
- Downside: none known.

## Tests

| Repro | Queue | Off | On | Control |
|---|---|---|---|---|
| `venuerentprice-force` | `force-venuerentprice-1223` | plain price shown, exclusive taken: BROKEN | shown = taken, confirm off: FIXED | without the tick: shown = taken |
| `roundfunds-force` | `force-roundfunds-1223` | one less than the bill: offered: BROKEN | refused with EA's text: FIXED | exactly the bill, counted from EA's own list of customers: offered |
| `toyovenfunds-force` | `force-toyovenfunds-1223` | one less than the price: baked, money 0: BROKEN | refused with EA's text: FIXED | exactly the price: baked and paid in full |
| `bribeexact-force` | `force-bribeexact-1223` | exactly the amount: missing: BROKEN | offered: FIXED | one more: offered; one less: missing; every size of the menu, usual and frugal. SIMULATED: EA's own test of the row is called with an opportunity made for the test |
| `boardingfunds-force` | `force-boardingfunds-1223` | yes without the money: no text: BROKEN | EA's text once, same loss: FIXED | yes with the money: paid; no: loss without a text |

Not covered: a round that is served and paid, a bribe that is paid (the fix does not touch the payments), a real phone call for the venue, a boarding school call that rings by itself, a played child at the toy oven, NPCs who buy a round on their own.
Numbers of our own, only in the tests: plain fee plus 1 as money, 100000 for the renting that is measured, the rent date in 7 days, objects well inside the lot.

## Neighbours

- Gumball machine refill with exactly the price: already `gumballexact` in open PR #2005.
