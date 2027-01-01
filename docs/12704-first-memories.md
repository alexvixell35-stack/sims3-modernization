# 12704. Memories that never come, and one about the wrong parent (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-01b and multi-01c). Source `mods/ts3fixes/src/FirstMemories.cs` (checks: `FirstMemoriesChecks.cs`). No tuning file changes, nothing new in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `firstmemories` | on | 123120-123123: pages not written (off) / written (on) / errors / held back |
| `foalmemory` | on | 123130-123133: pages not written (off) / written (on) / errors / held back (the father, a clone, a mare of another household) |
| `littermother` | on | 123140-123142: wrong pages about the father (off) / left out (on) / errors |

## What happens

A memory and a wish share one row in the data. Before the game writes the memory it asks the wish's question, "can this still be wished for?" (`DreamsAndPromisesManager.RunFeedbackFunction`). For some rows the answer is always no at the moment of the event. The data has a flag that leaves the question out, `LifeEventIgnoreCheckFunction`. It is set for 59 memories, but not for these.

- **First WooHoo ever** (3969503335): the Sim is marked as "has had it" before the event is sent. First kiss is done in the other order, and its memory works.
- **She is pregnant by him** (3180334476): the same, the news is marked as known before the event.
- **All recipes** (2323819027): the question is "not all learned yet", the memory needs "all learned". The game counts 28 recipes as all.
- **A trip of five days or more** (3096066470): the event is sent while still in China, Egypt or France, and the question refuses there. Trips to university and to the future pass.
- **The mare had a foal** (191068925): the memory is for the people of the family, the wish is for horses only, so the question refuses every human. The same memory for cats and dogs works.
- **A rider's first jump** (191068966, 191068967): the same. The game sends the jump for the rider too, but only the horse gets the memory.
- **A litter** (191068924): the birth is sent for both parents. The family gets "just gave birth" about the father as well.

## The fix

The main hook is on `LifeEventManager.ShouldAddLifeEvent`, which decides about each page. The game answers first. Only when it says no for one of the seven rows, and the row's own condition is met, the game's flag is set for one more call and taken back. So the tables stay as loaded, a table built anew is right too, and a row whose flag a mod has set is left alone.

A page is written hidden, and the game shows it from a queue, one page per step. On the way home the household is copied about two steps after the event of the trip. With two or more travellers the later pages are still hidden in that copy, and nothing shows them afterwards. So the page of the long trip gets its visible mark at once (a second hook, on `LifeEventManager.AddLifeEventToQueue`, for this row only). The game's queue still adds the picture, the notice and the count when it has the time; otherwise the page has the default picture, and the game counts the visible pages anew at home. The limit of pages stays.

Held back:

- a first WooHoo of a Sim who had one before: the game sends no event then.
- all recipes, unless this recipe was the one that completed them. The question goes to the game's own test, so it also fits `menumaven` (docs/501), which wants every recipe of the install instead of 28 (1 Jan 2027, not yet run in game: before, the two fixes together never gave the page). Otherwise a Sim who knew more for years would get the page with the next one.
- a second page for one trip (less than 12 hours after the last one). A Sim who travels alone and goes home by his own order gets the event twice.
- a foal page about the father.
- a foal page about a horse that was cloned at the science lab. The game sends the event of a birth for it, with the cloned horse in the place of the mother.
- a foal page about a mare of another household. The game's own test leaves the household out as soon as the page is about a certain pet, so a neighbour's mare would count.

The two jump pages come once in a Sim's life, both at the first jump: every kind of jump is first of all a "horse jump", and these pages never repeat. So they don't flood.

With `littermother` the father keeps his own memory "had a litter". When only he belongs to the family, the family has a page only if it knows the mother, and then it is about her: the game gives this page for known pets of other households too, and that stays.

## Together with other fixes

`memoryfirst` and `memoryfirstmore` shorten the lists of five events (talk, change of lot, rabbit hole, seeing a Sim, the hourly look). None of these rows hangs on one of them, so their lists stay whole. `lostmemories` changes who a memory is about, before this decision, and for other rows. `lifeeventidfirst` only skips events without any memory. The order of loading does not matter.

## Rows with the same cause that are left alone

| Row | Why |
|---|---|
| 781830075 Father read pregnancy book | The condition does not ask if the reader is the father, and the page would go to the mother. The flag alone would write wrong pages |
| 2414108093 Get Married | At a private wedding it would stand against "exchange rings" in one group and lose. A wedding already has a page |
| 2253952817 Breakup, asked to by somebody else | The memory is about the wrong Sim. Another fault, and very rare |
| 2057372640 Return home from trip | Refused after university and the future. It is not clear that it was meant for them |
| 1877159311 Vomit | The memory names all kinds, the wish only pets. It is not clear that people should get it |
| 202586919 Best friends, pets | No Sim can get it, but people have their own row for it |
| 2393916713 and other lifetime wishes | They answer "done", which writes the page. They work |

## Not covered

What already happened in a save gets no page later. That the page of a long trip is in the book at home is read in the code; the test only shows that it is written and visible before the copy is made. One real trip of two Sims has to be looked at. The game's own page "returned home" has the same gap for the later travellers and is not changed here. A Sim with the lifetime wish to know all recipes gets that page and this one.

## Test

`firstmemories-force`, `foalmemory-force` and `littermother-force`. Test Sims and test pets get the game's own calls and events, and the pages in their books are counted before and after. A moment later the visible pages of all four memories are counted once more.

## Result (2027-01-01, run multi-01b and multi-01c)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `firstmemories` | No page for a first WooHoo ever, a first pregnancy by him, a long trip or all recipes. A first kiss gives its page | Each gives its page once. None for a WooHoo known from before, a pregnancy by another man, a trip of 3 days or one recipe short of all |
| `littermother` | A litter gives the family two pages, one from the mother and one from the father | One page, for cats and for dogs. The parents keep their own |
| `foalmemory` | No page for the family after the birth of a foal, none for the rider after the first jump | One page each. None for a clone or a mare of the neighbours |

Forced: the events of the game were sent with test Sims and animals. No real birth or trip. A first round showed that the page for all recipes never came when `menumaven` (docs/501) is on too. That is repaired here, and the second round ran with both on.
