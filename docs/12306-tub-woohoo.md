# 12306: the boom box of a hot tub, the partner's half of a WooHoo

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/TubWooHoo.cs`, checks `TubWooHooChecks.cs`
(`TubWooHooCheck run|result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceTubWooHooHandlers.cs`. No tuning value changes.
Counters are would / fixed / errors. Both hooks are always installed and read the switch per call; they wrap the body that is installed.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `tubboombox` | on | 116587 would / 116588 left alone (put back on the tub) / 116589 errors / 116590 shown again / 116591 back to its owners | the last Sim out of a hot tub only takes a boom box of his own household |
| `woohoopartnernext` | on | 116597 would / 116598 put next / 116599 errors / 116600 left behind the player's orders / 116601 EA's AddNext said no | the partner's half of a WooHoo in the all-in-one bathroom, leaf pile, hay stack and pet house comes next in the queue |

Slots 116573-116602 are reserved for this doc. 116573-116586, 116592-116596 and 116602 belong to three sauna switches (`saunaasker`,
`saunawoohoofail`, `saunasteamcancel`) and are NOT used here: that work is parked on the branch `fix/saunatub1223` and stays there, because the
Store sauna is not in the test install and can not be tested. `kCounterSlots` is 116603.

## tubboombox

- Cause: the last Sim out of a hot tub puts the boom box on the tub into his inventory, whoever owns it. EA's Run asks for the owner; the step that runs at the end of getting out does not.
- What the player sees: a Sim from a family that does not own the box walks away with it.
- Fix: a box that is not the Sim's household's is treated as when an NPC is the last one out: back to its owners if there are any, else it stays on the tub. A household Sim keeps EA's behaviour. The counters tell the two paths: 116588 box left on the tub, 116591 sent to its owners.
- Not checked in the repro: that the box is visible again afterwards (116590 counts the call that shows it; no script call reads visibility).

## woohoopartnernext

- Cause: in the all-in-one bathroom, in a leaf pile or hay stack and in the pet house the partner's half goes to the END of the partner's queue; at the bed, time machine and trailer it goes next. The Sim who asked waits up to 30 minutes (EA's number) for it and then gives up.
- What the player sees: a Sim who asked for WooHoo stands there while the partner finishes everything else first.
- Fix: the half goes next, with EA's own "add next": nothing is taken out of the queue and the running order goes on. It goes next when the player ordered the WooHoo, or when no order of the player waits in the partner's queue. A WooHoo Sims start on their own never gets ahead of the player's orders (116600 counts it). Never in front of a waiting order of higher priority (EA would throw the half out). If the partner's running order lasts over 30 minutes, the first Sim gives up as at the bed.
- Not in this switch: the shower (`showerwoohoowait`, docs/12304).
- Other mods: no other branch of ours hooks the queue's add. The two EA methods our hook calls on the way are hooked by the stand and rocking-chair fixes and the occult-at-work fix; both pass on.
- Pet house and hay stack: same code as the bathroom and the leaf pile, no repro of their own.

## Test

Repros `woohoopartnernext-force` (case player: BROKEN off, FIXED on), `-free` (the same with the waiting trips autonomous), `-wait` (control: the player's own trips wait, the half stays last in both arms, KEPT off and on, would 0, fixed 0), and `tubboombox-force`, `-owner` (box of the lot stays on the tub / box of another family goes back to it). Queues `force-woohoopartnernext-1223`, `force-tubboombox-1223`.

## Limits

- Not tested in game. The setups look for objects by catalogue name words that are guesses ("bathroom", "allinone", "hot tub", "boom", "stereo", "radio"); without a hit setup stops with an error and no result.
- Our own numbers (EA gives none): the setups wait 60 sim minutes for the Sims to be free, 30 for the trip to start, 5 for the box to settle after getting out; clock hour 10; real-time limits of setup 300 s and trigger 180 s (tubboombox).
- A load during an order: our hooks keep no note, EA's behaviour stands for that order.
