# 10501. Buy mode, build mode and the sell window (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BuildBuyShop.cs`, checks in `BuildBuyShopChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

What was measured: nothing yet, the game has not been run. The repro of `fundslistenonce` counts the listeners after buy, build, buy (expected 3 without the switch, 1 with it); it does not measure time. The repro of `sellcountonce` counts how often one real hand tool sale reaches the seller.

`sellallkeep` is about save data, so its repro uses a real save and a real load: urn with a dead Sim, phone and food go into the family inventory, the button's own task runs in buy mode and its question is answered with yes, the game is saved under a name of its own and that save is loaded. Urns, dead Sims still valid in them and things the game does not sell are counted before the sale and again in the loaded save; one missing is `BROKEN`. The repro stops when the food was not sold and paid, or when no other world was loaded.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `sellallkeep` | on | 92030 / 92031 / 92032 | "Sell All" leaves urns and everything the game does not sell in the family inventory |
| `sellcountonce` | off | 92033 / 92034 / 92035 | a sale in buy mode counts once, and a purchase that is cancelled is no sale |
| `sandjigfoot` | on | 92036 / 92037 / 92038 | a sand-play spot no longer blocks the way after a switch between buy and build |
| `fundslistenonce` | on | 92039 / 92040 / 92041 | the catalogue listens to the family funds once, not once more for every switch between buy and build |
| `shiftstack` | on | 92042 / 92043 / 92044 | Shift + click (or double click) puts the whole stack on the sell or consign list |

92045-92059 are spare.

## sellallkeep

- Cause: the button first takes every stack out of the family inventory and only then asks what can be sold. What cannot be sold is in no inventory any more and is lost. An urn has no such rule at all: it is sold, and its end deletes the dead Sim.
- When: A family has moved with "pack furniture", so urns, lamps, diplomas or trophies lie in the family inventory, and the player presses "Sell All". The question on screen does not mention graves.
- Fix: while the button's own task runs, a stack that holds an urn, or something EA's own `CanBeSold` refuses, is not taken out; EA's loop then goes on with the next one. A chest or other container with such a thing inside stays too. Everything stays where it was, nothing is moved. What can be sold is sold and paid as today. If a stack holds both kinds, the whole stack stays. The single-item way was checked and asks first already.

## sellcountonce

- Cause: a sale is reported when the hand tool sells the object. The sold object is destroyed when the undo list is emptied, at the latest when buy mode ends, and in that mode the end of every object is reported as a sale again.
- When: Painters, sculptors, photographers, anglers, gardeners and nectar makers get the earned money of a sale and the experience for it twice. An object that was picked in the catalogue and put back is reported as sold too, which is what the wishes "Sell ..." listen to. Not proven yet: that the game calls its hand tool report for an ordinary sale. That decides whether it is twice.
- Fix: a sale the hand tool has reported is not reported to the seller again when the object goes; the other Sims of the household, who only hear of it then, still do. An object that is destroyed while it is still a new purchase of this visit, and that nobody sold, is not reported at all. "Sell All" counts once today and stays as it is. If a sale is undone, EA keeps the credit; the game gives no signal for that, so it stays.

## sandjigfoot

- Cause: the spot stores whether its footprint was on when buy or build mode starts, and puts that back at the end. Going from buy to build starts a mode again without an end in between, so the second time it stores the state of the mode itself.
- When: A sandcastle lies on the lot and the player goes from buy to build mode and back to live. Sims then walk around the spot.
- Fix: the value is stored only the first time; the next start without an end in between is skipped. At the end the footprint goes back to what it was.

## fundslistenonce

- Cause: buy and build mode each add a listener for the family funds when they start; the exit removes one. Blueprint mode removes the old one first.
- When: The player switches between buy and build mode a few times. After 20 switches every purchase colours the whole catalogue 20 times, and the listeners stay until the game is closed.
- Fix: before buy or build mode adds its listener, the one that is still there is taken away, as blueprint mode does. The funds text and the colours of the catalogue are refreshed as before, once.

## shiftstack

- Cause: every click on "Add to list", and every double click, adds one item.
- When: A gardener sells 60 tomatoes: 60 clicks, or typing the number in the list.
- Fix: in the sell and consign tab only: with Shift held, a click on the button or a double click on a row adds all that is left of the stack. A plain click stays as it is. EA's limit of 999 of one kind (shipped `kMaxIndividualSellCount`) holds. Nothing is sold before the player accepts the list.

## Overlap

- `fix/renopurchaseflush` (docs/4902) already clears the list of new purchases at the end of every build/buy visit, also in Edit Town. The lead "things bought in Edit Town count for the household later" is therefore not built again.
- `fix/nectarcredit`, `fix/salecredit`, `fix/photosold` hook the versions of the sale methods that take a seller and a price; `sellcountonce` only hooks the ones without. They work together: with `sellcountonce` on their code runs once per sale.
- `fix/bcastdispose` hooks the public `Dispose()`, `sellcountonce` the inner one.
- simler90's core mod does not change any of these methods.

## Looked at and left alone

- "A failed purchase empties the shopping cart": wrong. The game never reports a failed purchase, the result is only ever set to success, and the window closes.
- Money and skill experience of a sale that is undone: see above.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, do, live, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

The catalogue plays no part: it is empty (0 items) until a category is chosen, also when all is well. `do open` and `do sellall` open buy mode themselves and ask only for its window and the family inventory. `sellall` starts the button's own task in the same tick, so nothing can close buy mode in between, and keeps the autopilot from answering the question. In the first run buy mode was open for at least 2 seconds and then live mode was back, without a buy_close; what closed it is not known. A failed step now names what is missing and lists every change of the mode with the window on top and the last agent job.

Each step inside buy, build or shop mode checks its own mode and is waited for. `live` closes an open question or shop, puts a held object down and goes back to live mode; it runs before every undo and first in the cleanup, so a failed run does not leave the game in buy mode. `sellallkeep-force` ends in the save it loaded (SellAllKeep-Repro): run it alone, last in a load.
