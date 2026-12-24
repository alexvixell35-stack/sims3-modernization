# A quest goes on when a Sim that only a later step needs is not here yet (built 2026-12-23, not run in game)

Switches `questchainkeep` and `questsimspawn`, both ON. From a player report: on arrival in France the step "To France!" and its ruby were gone, with no message. Read in the decompiled code and the shipped opportunity tables.

**EA:** `OpportunityManager.UpdateOpportunities` ends the finished step (and deletes its item when the table says so), removes it, and only then calls `AddOpportunityNow` for the next step. That asks `Opportunity.IsAvailable`, and `CheckAllRequirements` goes on through **every later step** of the quest whose world is the current one. If one line fails, the add returns false. Nobody looks at that: no message, no second try, the quest is gone.

For the reported step (`EP1_Quest_Necteaux11` -> `11a`) the later steps ask for a local (`HasVacationLocal`, steps 19 and 19a) and for a nectar merchant (`WorldHasSimInRole,LocationMerchant,Nectar`, step 20). A merchant counts only once his Sim is in the world, and EA makes him at the start of his first shift (`Role.StartRole`). The arrival event is sent at the start of live mode.

**Certain:** the refusal is silent and the quest is lost. EA's ordinary loss (`OnLoss`) shows a message, so it does not fit the report. **Not proven:** that the merchant or the locals were missing in the reported game. No save was looked at.

**Now:** only for a step that follows a finished one. When EA's test refuses it, and accepts it without the two kinds of line (`WorldHasSimInRole`, `HasVacationLocal`) of the later steps, the step is added. The lines are taken out of the later steps' lists while EA's method runs, and put back right after (also after an error). All other lines count as before.

- New offers (phone, job board, newspaper, computer) keep EA's full test.
- The step's own lines stay (see `questsimspawn` below). Every later step gets its full test when its turn comes.

**How many quests:** of 159 quests with several steps in the tables, 21 have such a step (18 World Adventures, 3 Ambitions), 130 steps in all. 5 of them start on an arrival in another world.

## The step's own Sim is missing (`questsimspawn`, ON; built 2026-12-23, not run in game)

`mods/ts3fixes/src/QuestSimSpawn.cs`. EA drops a step whose own merchant or local is not in the world. Now the step waits and the Sim is brought in:

1. A Sim who exists as a description only is placed. A merchant in his shift: EA's own role start. Before his shift, or a local: at home, or on a random lot as EA's role start does it. A Sim who is already in the world is never made again.
2. An empty role: EA's role task is asked to run now. It still fills roles only in the shop's hours, and EA chooses the Sim.
3. After a trip, a target who is dead or gone, when the quest asked for a role or for any local: EA's own target setup picks another one, and the text names him. A quest that asked for this one Sim ends with EA's message, as before. The same goes for a quest whose source is gone.
4. Otherwise a new try every 15 sim-minutes, for 24 sim-hours. Then the quest ends with EA's message. **Both numbers are ours.**

Never placed: played Sims, service Sims, dead Sims, Sims at boarding school or away by passport, time travellers, imaginary friends.

**Save and load.** Nothing of ours is saved. After a load the waiting steps are read from EA's own data.

**Empty entries (found 2026-12-24).** A loaded save has an entry for every quest slot, also for the empty ones (no quest id). EA's `HasCurrentOpportunity(category)` only asks for null, so after a load it says yes for every slot. The fix looks at the quest id instead, both when it looks for waiting steps and when it tries them again.

**EA clears that data once (found 2026-12-24).** `OpportunityManager.Fixup` runs at each load and arrival. It moves an old record of the manager (finished quests, last quest given) into the Sim's history, then drops it. A new manager is made with an empty record, so the first `Fixup` after a Sim became playable writes "nothing" over all his "last quest given" entries. That is a new game, a household just taken over, a Sim who grew up, and a trip. The first save test lost its waiting step this way: new game, save, load. Now an empty record is dropped before EA moves it, as EA does after moving it. A record with something in it is still moved by EA. The save holds nothing new. EA also uses this entry to not offer the same quest twice in a row; that works after the first load too now.

A step that begins to wait while the entry is empty gets it back: the finished step was the last one given.

At the first look after a load (15 sim-minutes, our number) the log says for each quest slot of the played household what was found, and why a step does not wait.

What is read:


- A step after a finished one comes back only if EA gives the finished step once (`Never`, `OncePerHousehold`), this Sim finished it himself, nothing was given to him in that category after it, and the next step was never given. A quest that was finished, refused, cancelled or failed is not found by this: its last step was given.
- **Lost by a save during the wait:** of the 113 steps in the tables that need such a Sim, 24. 14 follow a step that can be repeated, 10 follow the first step of a once-per-household quest (EA then notes only that somebody in the household did it).
- The 24 hours start again after a load. The former source and target are not known any more, EA picks them by the quest's original kind.
- A step that EA lost in this way before the fix was installed can come back too, when nothing was given in its category since and EA has not cleared the entry. If EA cleared it, a lost step and a cancelled one look the same, so nothing is brought back.
- An import from a trip that waits is EA's own history entry, so it is found again.

A step that names one living Sim who is not in the world is covered on arrival only, not after a finished step. A town without such a shop never gets the merchant: the quest ends after the 24 hours, with the message.

Counters 119456-119468: would, held, errors, Sims placed, role starts, role task asked, other target picked, held step added, given up, last given kept at a load, would be cleared (switch off). 119467 tries for a held step, 119468 tries at which EA made no body for the Sim.

`questchainkeep` has no such gap: it keeps nothing over time, the step is added in the same call or not at all.

An opportunity that ends with "one of the targets is no longer available" on arrival is another fault: `vacimportfix` (docs/210, docs/2078).

## Together with others

simler90's core replaces `CheckAllRequirements`. The difference: a first step must belong to the current world, also when it is only tested. The walk through the later steps is the same, so the fault is there too. We call the installed method and copy nothing.

simler90's core (UPDATE242) leaves `AddOpportunityNow`, `AddOpportunityFromTravel` and `UpdateOpportunities` as EA made them: none is in `docs/data/mod-method-diff.csv`, and the whole decompiled `OpportunityManager` is the same but for the order of attributes. So both fixes meet EA's code there.

Nothing of ours goes into the save. The added step is the one EA gives when the merchant is there.

## Repro

First load, 2026-12-23: none of them gave a result. `questchainkeep-force` got no answer from the agent for good while the game went on (switch off, before any verdict); the cause is **not found**. Read in EA's code: adding a quest without the accept dialog and cancelling it contain no sleep and no modal dialog, and the quest tables have no endless chain. `questsimspawn-force` and `questsimspawn-empty-force` found no quest for the Sim; the old message did not say why.

Since then the tests run in a task of their own (`QuestTestJob.cs`): the command answers at once, a log line names each step before EA's call, and after 30 real seconds (our number) the job is a FAIL with the step's name, whether its task waits or is gone, and whether a dialog is open. The Sim's running quests are held out of their slots for the test and put back by the undo; a setup error counts the refused quests per condition. Not run in game yet.

The Sim is brought exactly as EA's `Role.StartRole` brings him: `SimDescription.Instantiate` on `LotManager.SelectRandomLotForNPCMoveIn(null)`, so on a footpath near a lot. Runs of 2026-12-24: in r32-big01 the cases before, shift and gone were BROKEN with the switch off and FIXED with it on, the control dead was OK, and the made Sim was in the engine's list one step after the call. In r40-big01 the test looked in the same tick as the call and missed him (quest there, placed 1, no body listed). It now reads his own body one step later and prints whether he is in the world, and on which kind of lot. The test in this form has not run in the game yet.

`questsimspawn-force` (queue `questsimspawn-1223`), without a trip. A role Sim is made as a description without a body, in a role type nobody has in the town, and a quest step asks for that role:

- `before`, outside his hours: he is placed, the step is added at once.
- `shift`, in his hours: EA's role start brings him, the step is added at the next try.
- `gone`: EA's import with a target who exists no more, for a quest that asks for the role. The other Sim becomes the target.
- `dead`, control: the quest asked for one dead Sim. EA cancels as before, nothing waits.
- Each time: one body of that Sim, no errors, not given up. The first three run off and on.

Run of 2026-12-24, switch on, `before`: held, placed, but not added in 90 s. A fault of the test: its Sim had the tourists' home world, and EA's question for a Sim in a role (`SocialComponent.FindSimOfRelationshipType`) leaves out everybody whose home is another world. The five kinds of role EA's quests ask for (three kinds of merchant, stylist, tattoo artist) are filled with residents or townies, so a player's quest does not stop there. The test's Sim now lives in this world, roles for people from elsewhere (tourist, explorer) are not used, and the result line says whether EA finds a Sim in the role.

Runs r38 and r39 of 2026-12-24. r38, switch off BROKEN three times; switch on, `before`: held, but no body in 90 s, cause not known. r39 stopped in the off half at `shift`: EA's role task takes the role from a Sim without a body in the role's hours (`RoleManager.UpdateAndGetRolesThatNeedPeople`), and it ran between two commands. Now the set-up, EA's call, the fix's turn (called directly, not by its timer) and the reading are one command, and the result says what the last try to bring the Sim came to. For a player's quest a role taken away is no dead end: the step waits for the kind of role, not for one Sim. EA fills a role without a shop in the same pass of its task, and for a shop's empty role the fix asks the task to run.

`questsimspawn-empty-force`: all Sims of one role type of the town lose the job, EA's role task hires again, the step is added. The undo gives the jobs back.

`questsimspawn-save`: one step waits, the next step of a second quest was given and cancelled. Save, load: the first waits again, the second stays gone. The test puts its two requirement lines back after the load, because the quest tables are not in a save. Then it asks for the look at the saved data once more: the fix's own look comes 15 sim-minutes after the load and is over before the test's lines are back (seen on 2026-12-24: more than two sim-hours had passed), so it finds a step that needs nobody. It gives the Sim's manager the empty old record that a new one has, so that EA's clearing happens in every save it runs in. Run of 2026-12-24 (before the repair of the clearing): waited before the save, LOST after the load.

Not shown: a real trip, a shop with a register, a vacation local, the 24 hours and their message, the 24 steps a save loses. `dead` shows that EA drops the import; EA's message itself is taken out by the test.

The repro below runs with `questsimspawn` off.

`questchainkeep-force` (queue `questchain-1223`), without a trip: a quest of the tables gets "a nectar merchant is here" on a later step, in a town that has none. Then EA's own chained add runs, off and on. Controls: own merchant missing = refused, new offer = refused, nothing missing = added, lists put back. Not shown: a real arrival in France.

Counters 119451-119455: would, fixed, errors, refused for another reason, let through but still not added.
