# 8704. Smaller Generations fixes (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/GenerationsSmall.cs`, checks in `GenerationsSmallChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `memorypicturefree` | on | 74120 / 74121 / 74122 | the picture of a memory that is never shown is deleted |
| `toyboxrefill` | on | 74123 / 74124 / 74125 | a toy box that has toys gets no starter toys on a move or a copy |
| `walkerdrag` | on | 74126 / 74127 / 74128 | a baby walker is free again after a failed Put in |
| `toastretry` | on | 74129 / 74130 / 74131 | a toast that was cancelled before the speech can be made later |
| `strollershare` | on | 74132 / 74133 / 74134 | a parent at home can take the stroller the other one carries |
| `seesawcallwait` | on | 74135 / 74136 / 74137 | a call to the seesaw that comes too late no longer leaves the second Sim waiting for ever |
| `slidepets` | on | 74138 / 74139 / 74140 | pets are not offered as guests for the slip slide |
| `washerdrag` | on | 74141 / 74142 / 74143 | clothes dragged into the washing machine are used up |

74144-74149 are spare.

## memorypicturefree

- Cause: LifeEventManager takes the picture first and then shows only the highest memory of a 3-minute group. The others stay hidden for good and keep their picture, and Purge forgets the visible ones only before it clears the list.
- When: Several memories at once (a wedding, a graduation, a birth): each picture is about 130 KB in TravelDB.package, and nothing in the game can show or delete it.
- Fix: when a group is closed, the pictures of the memories that lost it are deleted with the call `LifeEvent.Forget` uses, and so are the ones earlier groups left behind in this save. Memories that still wait, or that are visible, are not touched. A picture that another member of the family also uses (one prom picture serves both) stays.

## toyboxrefill

- Cause: ToyBox.ImportContent fills the box with four starter toys after the saved toys were read back.
- When: Move a family, copy a house or place it from the bin: every toy box in it gets four more toys, each time.
- Fix: the starter toys come only into an empty box. A new box, and a box that was saved empty, still get them, as today.

## walkerdrag

- Cause: PutCarriedChildInWalker.Run sets "no dragging" and does not take it back when another toddler is in the walker by then, nor when the Sim is reset on the way.
- When: The walker counts as in use for ever: no toddler can be put in and it cannot be moved until it is reset.
- Fix: the mark goes when the order ends, whatever way it ends, if this order set it.

## toastretry

- Cause: BachelorParty.MakeToast.Run marks the toast as made before the eight minutes in which the guests gather.
- When: The player cancels in these minutes, or a need gets in the way: there is no toast at this party any more.
- Fix: if the order ends before the speech began, the toast counts as not made.

## strollershare

- Cause: after every walk the stroller goes into the inventory of the Sim who pushed it, and Stroller.GetStroller looks only into the own inventory and on the lot.
- When: One parent has been out with the stroller. The other one has no "walk with stroller" although it is in the house; the player has to drag it from one inventory to the other.
- Fix: at home, a stroller that another member of the family on the same lot carries and is not using counts too. It moves only when the Sim gets in, with EA's own code, which takes a stroller out of the pocket it is in.

## seesawcallwait

- Cause: the second Sim on a seesaw waits in Join.Run until no call is pending, in a loop that looks at nothing else. Only the waiting action of the first Sim ends a call, and that action is over by then.
- When: A Sim sits on the seesaw and a second one gets on. In the seconds in between the player asks a third Sim to join: the second one stands there until the seesaw is reset, and no cancel helps.
- Fix: a call that is still pending while the first Sim teeters is dropped. The Sim who was called can be asked again.

## slidepets

- Cause: AskToJoinSlippySlide leaves out toddlers and strangers only.
- When: With Pets, "Ask to join" on the slip slide lists dogs, cats and horses. A pet that is picked is sent into an action made for people.
- Fix: the list and the test leave out everyone who is not human.

## washerdrag

- Cause: WashingMachine.OnHandToolDragDrop takes the pile out of the hand and forgets it. The hamper, the dishwasher and the bins destroy what they take.
- When: Every pile the player drags into a washing machine stays in the save as an object outside the world, for good.
- Fix: the pile is destroyed after the machine took it, as the hamper does.

## Overlap

- An older fix swaps `Seesaw.Stand.Run`, another action of the seesaw. The slip slide actions `Slide` and `WaitToSlide` are swapped elsewhere; the guest list is not.
- `walkerdrag`: `staleflagclear` and the walker bonus fix (`chessbonusleak`) swap other actions of the walker. `memorypicturefree`: the memory fixes in open PRs swap `ProcessLifeEvent`, `Startup` and `Shutdown`; simler90's core mod replaces `GetScreenshot` only.
- The toy box environment score is fixed by an open PR (`GetEnvironmentScore`).

## Looked at and left alone

- **The toddler whose queue is wiped after a reset in the walker, and the ridden horse that keeps getting its rider's exit reasons: not a bug.** A hunt note said the handlers stay because `OnReset` does not remove them. `Sim.DoReset` sets the posture to null after `OnReset`, and the `Posture` setter then calls `OnExitPosture` on the old posture and on every one below it, which removes them. The same holds for the baby swing, the hot air balloon and the playpen.
- A toddler in the walker loses an order from another object, a birthday included. The birthday is asked for again, and growing up inside the walker would need a new way out of it. Left alone.
- Auditions and recitals with ageing turned off: EA offers them by the days left in the life stage, and without ageing there is no such number. That needs a decision, not a fix.
- Memories made at the limit of 400 stay hidden after the player deletes some. Also a decision.
- The jig an elder's cane idle makes and destroys each time: keeping one would put it into the save, for a very small gain. The cane check in the walk style rules is already short (`caneearly`).
- Play dates create every child of the visiting parent, also one away at boarding school. `ghostplaydate` and the school fixes in open PRs already own that method; too rare for a third swap.
- `LearnToDrive` takes a relationship update away twice and `PlayTagSituation` tests the wrong variable: neither has an effect in play.
- Read to the end without a finding: sandbox, day spa (waxing, tattoos, tan), stuffed animals and the tea party, hamper, dryer, clothesline and the laundry manager. Reputation: the lost bonus when a reputation rises within one track is fixed by `repsocialeff`. Hot tubs, weddings and daycare were scanned again for waiting loops without an exit (none left); they were not read line by line.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
