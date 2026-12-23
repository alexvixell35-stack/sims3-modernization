# A quest goes on when a Sim that only a later step needs is not here yet (built 2026-12-23, not run in game)

Switch `questchainkeep`, ON. From a player report: on arrival in France the step "To France!" and its ruby were gone, with no message. Read in the decompiled code and the shipped opportunity tables.

**EA:** `OpportunityManager.UpdateOpportunities` ends the finished step (and deletes its item when the table says so), removes it, and only then calls `AddOpportunityNow` for the next step. That asks `Opportunity.IsAvailable`, and `CheckAllRequirements` goes on through **every later step** of the quest whose world is the current one. If one line fails, the add returns false. Nobody looks at that: no message, no second try, the quest is gone.

For the reported step (`EP1_Quest_Necteaux11` -> `11a`) the later steps ask for a local (`HasVacationLocal`, steps 19 and 19a) and for a nectar merchant (`WorldHasSimInRole,LocationMerchant,Nectar`, step 20). A merchant counts only once his Sim is in the world, and EA makes him at the start of his first shift (`Role.StartRole`). The arrival event is sent at the start of live mode.

**Certain:** the refusal is silent and the quest is lost. EA's ordinary loss (`OnLoss`) shows a message, so it does not fit the report. **Not proven:** that the merchant or the locals were missing in the reported game. No save was looked at.

**Now:** only for a step that follows a finished one. When EA's test refuses it, and accepts it without the two kinds of line (`WorldHasSimInRole`, `HasVacationLocal`) of the later steps, the step is added. The lines are taken out of the later steps' lists while EA's method runs, and put back right after (also after an error). All other lines count as before.

- New offers (phone, job board, newspaper, computer) keep EA's full test.
- The step's own lines stay. Every later step gets its full test when its turn comes.

**How many quests:** of 159 quests with several steps in the tables, 21 have such a step (18 World Adventures, 3 Ambitions), 130 steps in all. 5 of them start on an arrival in another world.

## Not covered

**The step whose own Sim is missing is still lost, as in EA's game.** In this quest that is step 20: if no nectar merchant is in France at that moment, the quest ends there without a word. It is less likely than on arrival, because EA does not remove a merchant's Sim at the end of his shift, so he is there from his first shift on. A town without a nectar shop never has one. Holding the finished step until the Sim comes was not built: the step would stay open in the save after its item was handed in, and its time limit would go on.

An opportunity that ends with "one of the targets is no longer available" on arrival is another fault: `vacimportfix` (docs/210, docs/2078).

## Together with others

simler90's core replaces `CheckAllRequirements`. The difference: a first step must belong to the current world, also when it is only tested. The walk through the later steps is the same, so the fault is there too. We call the installed method and copy nothing.

Nothing of ours goes into the save. The added step is the one EA gives when the merchant is there.

## Repro

`questchainkeep-force` (queue `questchain-1223`), without a trip: a quest of the tables gets "a nectar merchant is here" on a later step, in a town that has none. Then EA's own chained add runs, off and on. Controls: own merchant missing = refused, new offer = refused, nothing missing = added, lists put back. Not shown: a real arrival in France.

Counters 119451-119455: would, fixed, errors, refused for another reason, let through but still not added.
