# 12752. Draws that do not look at who gets the thing (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-21a). Source `mods/ts3fixes/src/PromTastes.cs`, checks `PromTastesChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `garlicpick` | on | 124930-124932: vampires who got garlic (off) / another draw (on) / errors |
| `promfree` | on | 124940-124942: unfit teens who were on the list of callers (off) / left off it (on) / errors |
| `moochfood` | on | 124950-124952: snacks this Sim cannot eat (off) / exchanged (on) / errors |
| `butlertaste` | on | 124960-124962: meals with meat while a vegetarian was hungry (off) / exchanged (on) / errors |

## What happens

- **`garlicpick`**: at a public fire pit the game draws one to three foods out of seven (`FirePitCommunity.RoastCommunityLot.Run`), and garlic is one of them. A vampire who roasts there is nauseous or knocked out about one time in four, and the order does not say what will be roasted. At a coffee bar (University) the game draws the drink when a Sim gets one by himself (`ConfigureInteraction` of `MakeDrink`, `BuyDrink` and `BuyDrinkFromBar`); one of 34 is the garlic energy drink, which knocks a vampire out. The draw is written into an order definition that all Sims share and read only after the wait and the walk (`MakeDrink.Run`, `BuyDrinkFromBar.Run`), so the drink of the Sim who orders next can become his.
- **`promfree`**: while a prom is planned, other teens call and ask yours for a date (`Phone.FindCallParticipants`). The game tests that neither has a date yet and that they are not related. It does not ask whether the caller has a partner or a romance with somebody else, or could fancy your teen. No costs liking, yes uses up the date. The game's own draw of couples for the same prom (`PromSituation.GetDateOrRandomRomanticInterestForSim`) asks all of this.
- **`moochfood`**: a Sim with the Mooch trait who asks for food gets any snack (`Recipe.CreateRandomSnackAndPutInInventory`), with all packs also plasma, a brain freeze or the drink for adults only. Plasma makes an ordinary Sim nauseous, a teen cannot drink the last one at all. The fridge has these rules.
- **`butlertaste`**: `Food.ChooseRecipeRandomly` leaves out meat only when the one Sim it is given is a vegetarian. A butler or babysitter mostly gives himself. A hungry vegetarian does not touch the meal. The normal case is the butler, who always gets the cooking skill (`Butler.UpdateCreatedSim`). A babysitter gets none from her service, and without it the game lets her make only snacks on her own (`Food.GetAvailableRecipes`); she cooks meat only if she happens to have the skill, which the game gives some townspeople at random.

## The fix

- `garlicpick`: the list of foods is looked at before the roast begins; for a vampire garlic is changed for another draw. At the bar the game's own draw runs again. Every order there for which the game draws the drink, for any Sim, first gets its own copy of the definition, so nobody gets the drink of the next Sim. What the player picks by name is never changed: garlic for a fire pit at home, or the garlic drink from the menu, stays.
- `promfree`: while the game looks for a prom caller, teens who do not fit are left off its list of callers: no partner and no romance but with the teen who is called, `CanHaveRomanceWith` and `CheckAutonomousGenderPreference`. The called teen's own partner or love is not asked the last one: he may always call. simler90's core already has the preference test in its `FindCallParticipants` (there also for her own love, which this switch does not change), so with that core `promfree` adds the partner and romance part. That a teen with a partner does not ask is taken from the game's own draw of couples. Other calls are as before. If nobody fits, the game goes on to an ordinary call. The list is also the one `promrelated` (docs/3601) asks, so both work; `promfree` is installed after it.
- `moochfood`: a snack this Sim cannot eat goes, and one of the others is drawn: plasma only for vampires, brain freeze only for zombies, nothing for adults only to teens, children and pregnant Sims.
- `butlertaste`: when the pick of a butler, a babysitter or Bonehilda has meat and a vegetarian of the household on the lot is hungry, one of the dishes without meat is drawn that the cook can make here and now. If he can make none, the game's pick stays. `mealforall` (docs/9601) is for family cooks and leaves service Sims out; `butlercookpath` only decides when the butler cooks.

Not covered: a vampire with the Mooch trait still gets ordinary snacks, which he does not eat by himself. Hot dogs at the public fire pit for a vegetarian. A butler or babysitter who finds only snacks is left alone.

## Test

`garlicpick-force`, `promfree-force`, `moochfood-force` and `butlertaste-force` make their own Sims, run the game's own draws many times and count. The draws are in the log line "<switch> draws".

- `garlicpick`: 60 draws at a public fire pit for a vampire and for another Sim. The order has no fire pit, so it stops right after the draw. Then 80 draws for each of the three orders at a coffee bar whose list is cut down to the garlic drink, one more and the hot drinks. Last the shared definitions themselves: the vampire orders, then another Sim orders until he draws garlic, and the vampire's order is read again.
- `promfree`: seven teens. For 150 draws within one step there is a bare prom record, the clock stands at 16:00 and the played family is the called girl alone; all is put back in the same step. Her own love has a taste that does not fit. Because simler90's core asks for the preference itself, he is judged by the list of callers and not by the draw; the log line has all five.
- `moochfood`: 100 snacks each for a grown Sim, a teen, a pregnant Sim (a bare record for the step) and a vampire.
- `butlertaste`: a test cook with all recipes in a home with a fridge. For one step a family member there is a hungry vegetarian and the clock stands at 18:30. 30 orders each as babysitter (her cooking skill is simulated) and as butler, and two counter checks: nobody hungry, and a cook who is no service Sim.

## Result (2027-01-02, run multi-21a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `garlicpick` | A vampire gets garlic at a public fire pit, in all three kinds of coffee bar orders, and from the next Sim's order | Never. Another Sim can still get it, and garlic picked by name stays |
| `promfree` | A teen with a partner and one in love with somebody else ask for the prom | Neither asks. The free one does, and her own love may |
| `moochfood` | A grown Sim, a teen and a pregnant Sim each get something they cannot eat | None of them does. A vampire still gets plasma |
| `butlertaste` | A butler and a babysitter cook meat while a vegetarian is hungry | No meat from either. As before when nobody is hungry, and for other cooks |

Forced: many draws in a row with the game's own steps, 30 to 150 for each case. The babysitter was given the cooking skill. Not shown: a real phone call, a real meal from start to end.
