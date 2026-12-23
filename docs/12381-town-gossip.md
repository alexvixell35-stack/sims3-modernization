# Neighbours tell what happens in town (built 2026-12-23, not run in game)

EA keeps the last 30 things that happened in town (`Gossip.sRecentGossip`): births, deaths, jobs, fights, affairs, money. Each kind has texts, many also by trait of the teller. The player hears them only when he orders "Gossip". All read in the decompiled code, the IL and the shipped data.

| Switch (all ON) | EA | Now |
|---|---|---|
| `npcgossip` | `SocialCallback.OnGossip` returns on every free-will gossip, before its own branch for a neighbour who talks to the played Sim | that branch runs: a neighbour who gossips with a Sim of the played household tells one piece of true news |
| `gossipwedding` | `Notifications.OnMarriage` never calls `AddGossip`; texts and data for `Marriage` are shipped and unused | weddings go into the list. EA's own test keeps news from the households it is about |
| `gossipface` | the text of one Sim is shown with the portrait of the other | the teller's portrait. Only when the IL of the installed method is EA's; simler90's core has it right |
| `chatcallnews` | a random chat call is one generic question | when the call is taken, the friend also tells one piece of true news, if there is any |
| `gossipsaved` | the list is a plain static: not in the save, and EA clears it when a world is left (`PreWorldInitializers`). Empty after every load | weddings, births, deaths and promotions to the top are read back from the newspaper, which EA saves, in the first Sim minute after the load (in the load event itself EA has not marked any Sim as valid yet: `SimDescription.Fixup` comes later, and every report was refused). One log line per load counts the reports and the refusals. News about Sims who are not in this town is taken off. Nothing is written into the save |

**Our own numbers:** 240 Sim minutes between two messages of `npcgossip` for the household. A call is not held back by the pause but starts it.

**With simler90's core** (it replaces `OnGossip`, `ChangeRelationship.Execute` and `HandleMarriage`): its `OnGossip` keeps the early return, so `npcgossip` works in front of it and its body then returns: one message. If an installed body does not begin with that return, `npcgossip` stays silent. `gossipface` stands down, that core shows the right face. `LongTermRelationship` reports a wedding when the state becomes married, before `HandleMarriage` and in both versions, so `gossipwedding` works. It does not touch the newspaper or the chat call.

**True:** before we tell something, the Sims must still be there and it must still hold: the couple is married, the baby is a baby, the job is there, the host still has a party on. What no longer holds is dropped. Things that are over (a fight, a fire) stay true. EA's made-up gossip ("Untrue") is never used here; the player's own order keeps it.

**Never twice in a row:** EA takes a told item off the list, and the last one is remembered.

**Limits:** after a load, news that was told before the save can come once more, because the paper does not know what was told. The paper keeps names: a name two Sims share is left out; of a couple that took one surname, first name, surname and a wedding of the last 3 days (our number) must fit. How often neighbours choose gossip by themselves is not measured.

Files: `TownGossip.cs`, `TownGossipSaved.cs`, `ForceTownGossipHandlers.cs`; queue `towngossip-1223`.
