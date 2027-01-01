# 9500. Weddings: rings, guests, cake (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WeddingRules.cs`, checks in `WeddingRulesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `ringsretry` | on | 82000 / 82001 / 82002 | a failed ring exchange is no wedding, and the ceremony tries again |
| `weddinggather` | on | 82003 / 82004 / 82005 | without an arch the couple waits together until the guests stand near them |
| `marryrefused` | on | 82006 / 82007 / 82008 | a marriage the game refuses tells the player why |
| `weddingguestpartner` | on | 82012 / 82013 / 82014 | a parent who hosts the wedding invites the partner from outside |
| `weddingcakepick` | on | 82015 / 82016 / 82017 | the couple cuts a fresh cake, not the one that is eaten already |

82009-82011 and 82018-82029 are spare.

## ringsretry

- Cause: the ring exchange from the menu has the same callback for success and failure, and the automatic one has none for failure.
- When: A cancelled or failed exchange ends in rice, cake and proud parents for a couple that is still engaged; a failed automatic one is never tried again and the wedding is called off an hour later.
- Fix: when the exchange ends and the couple is not married, the ceremony stays in its ring step: no rice, no cake, no moodlets, and the menu entry stays. The automatic exchange is looked at again every 5 minutes (the step EA uses for its check of the guests) and asked for again when both are awake on the same lot, have no order of the player and may marry. It is never repeated after the player clicked it away, the automatic one or his own: then he can pick it from the menu again. A click is noted on the queue on screen (`PlayerClick.cs`, hooks in `HudModel`). The exit reason `UserCanceled` is no sign of it: EA's own `CancelAllInteractions` (lightning, a meteor) leaves it too, and until 2026-12-23 the rings were not asked for again after that. Ways that do not go through that queue [verified, decompiled]: switching free will off cancels autonomous orders only, and this is none; leaving a group cancels nothing of a played Sim; after a reset the rings are asked for again. EA's limit of one hour is unchanged, and `weddingcancel` ends the ceremony after it.
- Reset of the ring giver (added 2026-12-23): EA's hour is an alarm of the ring giver that goes with his reset, and our 5-minute look was one too, so the ceremony had no end and both partners stayed without a will of their own. Our look no longer belongs to him, and it sets the rest of EA's hour again (at least 5 minutes, our choice). Not covered by a repro. In the hour's last 5 minutes the look first waits once for EA's own end. After a load in this hour our look is gone, as before, and its list is cleared: EA's saved hour runs on, but a reset of the ring giver after the load is not covered.
- Repair (1 Jan 2027, proven in game, run solo-1771p): the player's own exchange that failed on the way, or ended for something more important, counted as if he had stopped the ceremony, so nobody tried again. Now only his click counts (a note of a click on an order of this kind by one of the two since the ring step began, or an end in the middle of a click). "Cancel Wedding" is an order of another kind: clicking it away does not end the tries.

## weddinggather

- Cause: the couple is left to its own free will while the guests gather, and a guest counts as there when his room is the same: outdoors every Sim in the yard has the same one, indoors one who never comes keeps the others waiting.
- When: The couple walks off to eat or to chat; in the garden the rings are exchanged after a minute wherever the guests are.
- Fix: while the guests gather, bride and groom get EA's own "Wait for ..." for each other. It has the lowest priority, so any order of the player replaces it, and he can cancel it. The rings follow when no guest is still on his way: a guest counts as there when he is in the room and within EA's own 5 m of the couple, and one who is asleep, has left, or has given up is not waited for. EA's limit of 15 minutes is unchanged. Weddings with an arch are not touched.

## marryrefused

- Cause: OnMarried returns without a word when the two live apart and the household cannot move now (a fire, a burglar, a birthday, a move in progress), or when they are too many for one house.
- When: The kiss and the rings play and the couple is still engaged.
- Fix: the reason is asked with EA's own two tests before OnMarried runs. When the marriage did not happen, the player gets it as a notice. EA has no text made for this. "Too many Sims for one household" fits as it is; for all other reasons the nearest one is "Your household is not allowed to move at this time", which EA shows for the same test in the moving menus. EA's texts per reason all speak of Edit Town and would confuse.

## weddingguestpartner

- Cause: the menu offers a wedding when anybody in the house is engaged, but only the partner of the host himself is put on the guest list.
- When: A parent plans the wedding of a daughter, and the groom is not invited.
- Fix: when exactly one couple of the household is engaged and the partner lives elsewhere, the partner is put on the guest list too. With several engaged couples nothing changes: whose wedding it is, is the player's choice.

## weddingcakepick

- Cause: the cake step takes the first cake on the lot, whatever its state, and cutting refuses a cake that is served.
- When: With an old cake left on the lot the ceremony ends without a cake although a fresh one stands there.
- Fix: when the first cake is served or spoiled, the couple goes to one that is fresh, else to one that is not cut yet. With no better cake EA's choice stays.

## Overlap

- `weddingcancel`, `weddingcleanup`, `weddingarchkeep` and `weddingstatecleanup` change other steps of the ceremony and work together with these.
- A ceremony loaded from a save loses its two listeners: `ceremonylisten` (docs/2050) puts them back and is in the main branch, so it is
  not done here.
- `jiltbreakup` (docs/2050) hangs on the cancelled wedding, which is not touched here.
- simler90's core mod does not change any of these methods.

## Looked at and left alone

- The callbacks of "call over" and of the cake step are the same for success and failure on purpose: the ceremony has to go on either way.
- A wedding under an arch where the way there fails: `weddingarchkeep`.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. `ringsretry-force` also cancels the automatic exchange with EA's `CancelAllInteractions` and runs
our 5-minute look at once: the line says "asked again after EA cancelled the automatic exchange" False with the switch off and True with it on.
"NOT tested" there means that EA had queued no exchange for the test couple. The player's click itself is not tested, as the couple are NPCs.
The trigger of the on arm also answers with "ringsretry menu result": the player's own order ends for something more important (asked again), then it ends
with the note that a click leaves, made by the test (not asked again).
