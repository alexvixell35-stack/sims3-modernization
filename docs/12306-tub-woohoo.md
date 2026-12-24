# 12306: the boom box of a hot tub, the partner's half of a WooHoo

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/TubWooHoo.cs`, checks `TubWooHooChecks.cs`
(`TubWooHooCheck run|result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceTubWooHooHandlers.cs`. No tuning value changes.
Counters are would / fixed / errors. Both hooks are always installed and read the switch per call; they wrap the body that is installed.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `tubboombox` | on | 116587 would / 116588 box put back on the tub / 116589 errors / 116590 shown again / 116591 back to its owners | the last Sim out of a hot tub only takes a boom box of his own household |
| `woohoopartnernext` | on | 116597 would / 116598 put next / 116599 errors / 116600 left behind the player's orders / 116601 EA's AddNext said no | the partner's half of a WooHoo in the all-in-one bathroom, leaf pile, hay stack and pet house comes next in the queue |

Slots 116573-116602 are reserved for this doc. Used: 116587-116591 and 116597-116601. 116573-116586, 116592-116596 and 116602 are
reserved for the sauna switches and not used by these two. `kCounterSlots` is 116603.

## tubboombox

- Cause: the last Sim out of a hot tub puts the boom box on the tub into his inventory, whoever owns it. EA's Run asks for the owner; the step that runs at the end of getting out does not.
- What the player sees: a Sim from a family that does not own the box walks away with it.
- Fix: a box that is not the Sim's household's is treated as when an NPC is the last one out: back to its owners if there are any, else it stays on the tub. A household Sim keeps EA's behaviour. Counters: the box is put back on the tub first (116588, for both ways); if EA's own return then sends it to its owners, 116591 counts it too. A box that is still on the tub afterwards is the one that stays.
- When EA leaves the box on the tub after fading it out (an NPC was last out), it is made visible again; 116590 counts that call. For a box we put back the same call is made but not counted. The repros do not check that the box is visible again: no script call reads it.

## woohoopartnernext

- Cause: in the all-in-one bathroom, in a leaf pile or hay stack and in the pet house the partner's half goes to the END of the partner's queue; at the bed, time machine and trailer it goes next. The Sim who asked waits up to 30 minutes (EA's number) for it and then gives up.
- What the player sees: a Sim who asked for WooHoo stands there while the partner finishes everything else first.
- Fix: the half goes next, with EA's own "add next": nothing is taken out of the queue and the running order goes on. It goes next when the player ordered the WooHoo, or when no order of the player waits in the partner's queue. A WooHoo Sims start on their own never gets ahead of the player's orders (116600 counts it when the half and the waiting order have the same priority; a half of lower priority is left behind by the rule above and is not counted there). Never in front of a waiting order of higher priority (EA would throw the half out). If the partner's running order lasts over 30 minutes, the first Sim gives up as at the bed.
- Not in this switch: the shower (`showerwoohoowait`, docs/12304).
- Other mods: searched the branches of all open PRs (2026-12-23) for the two hooked methods (`InteractionQueue.Add`, `HotTubBase.GetOut.Cleanup`) and for the three half-order classes: no other PR hooks either of them. Our hook calls EA's `AddNext`, which two open PRs also hook: #924 (`CancelKeepSeat.cs`, stand and rocking chair only) and #1833 (`OccultAtWork.cs`); both pass on for other orders, and a refusal falls back to EA's own add. The code already on main hooks another method of the same tub (`CuddleSeatedWooHoo.Cleanup`, `HotTubWoohooFx.cs`), not this one. Simler90's core is not read here for these methods.
- Pet house and hay stack: same code as the bathroom and the leaf pile, no repro of their own.

## Test

Repros `woohoopartnernext-force` (case player: BROKEN off, FIXED on), `-wait` (control: an NPC asks the selected Sim on his own, the selected Sim's waiting trips are the player's, the half stays last in both arms, KEPT off and on, would 0, fixed 0) (in `-wait` the asker's order does not run: the test adds the partner's half to his queue with EA's own class, as EA's order does at its start: SIMULATED), and `tubboombox-force`, `-owner` (box of the lot stays on the tub / box of another family goes back to it). Queues `force-woohoopartnernext-1223`, `force-tubboombox-1223`.

## Limits

- Not forced in game: a WooHoo Sims start on their own while only autonomous orders wait in the partner's queue. The queue refused the half the test added there. The rule's row for it is checked by `TubWooHooCheck run`; the add itself is the same `AddNext` as in the player's case.
- The setups look for objects by catalogue name words that are guesses ("bathroom", "allinone", "hot tub", "boom", "stereo", "radio"); without a hit setup stops with an error and no result.
- Our own numbers (EA gives none): woohoopartnernext: 60 sim minutes for the Sims to be free, 30 for the partner's trip to start, 10 for the half to show up, real-time limit 90 s for setup and for trigger. tubboombox: 60 sim minutes to be free, 90 to get into the tub, 30 to stop relaxing, 60 to get out, 5 sim minutes of waiting after getting out, real-time limit 300 s for setup and 180 s for trigger. Clock hour 10 for all.
- A load during an order: our hooks keep no note, EA's behaviour stands for that order.
