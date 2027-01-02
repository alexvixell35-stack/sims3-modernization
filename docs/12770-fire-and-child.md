# 12770. Children in a burning home (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-28b). Source `mods/ts3fixes/src/FireAndChild.cs`, check `FireAndChildChecks.cs`. No tuning file changes, nothing new in a save. Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `putdowninfire` | on | 125430-125433: put-downs refused (off) / let through (on) / errors / put down less than 2 m from a flame |
| `firewatch` | on | 125440-125442: judged during a fire (off) / watch started again (on) / errors |

## What happens

**A child in the arms during a fire.** A Sim with a baby or toddler in the arms has to put the child down before anything that needs free hands. Three cases refuse that, so the Sim stands there with the child:

| Case | Why |
|---|---|
| Something burns on the lot | `PutDownChild` may run during a fire (`IUsableDuringFire`). The child's half, `CarriedChildInteractionB`, may not. It takes over the low priority of the order, and the child's queue refuses it. Also for the player's own "Put Down" |
| The Sim is on fire | While `ChildUtils.StartInteractionWithCarriedChild` waits for the child's half it asks the order's own test again. That refuses everything without `IUsableWhileOnFire`. The Sim cannot even panic, shower or be put out |
| The Sim is a zombie (Supernatural) | The same test refuses every order of a zombie aimed at another Sim |

Behind the second case is another fault. `PutDownClass` asks for the middle of the fire when the lot counts as burning. When only a Sim burns and nothing else, there is no such place, and the code would throw.

**The social worker.** Four hours after the warning `Household.TriggerSocialWorkerForChildAbuse` asks whether a child or pet is still very hungry or lonely. During a fire the game refuses to feed or comfort them, but the watch runs on, and the children and pets are taken out of the burning home. The adoption visits of the same service do ask for a fire.

## The fix

- `putdowninfire`: when something burns on the lot, the child's half of this one order gets the priority of a fire; for a zombie without a fire it keeps its own, so the child's other orders stay queued. `PutDownChild` passes the refusals "you are on fire" and "you are a zombie" while the child is in this Sim's arms. Every other order is refused as before, also "Teach to Walk", which the game builds on `PutDownChild`. For every Sim, played or not. When only a Sim burns, the child is put down on the spot, on free floor beside the Sim if there is any.
- `firewatch`: when the watch ends while the home or somebody in it burns and a child or pet is still below the limit, the game's own watch starts again with its own hours (4, or those of a daycare) and without a second text. A burning pile of leaves does not count, as in the game. When nobody is below the limit any more, the watch ends as before. Once the fire is out the family has up to those hours, then it is judged.

**Where the child lands.** That is the game's own choice: the far end of a ring 5 to 10 m around the middle of the fire. When no way leads there, it tries the Sim's own place, then the front door, the mailbox and the corners of the lot. It does not look at single flames. A fire has at most 35 tiles, so 10 m from its middle is normally well clear of it. Beside a long, narrow fire, or with every way blocked, the child can still end near a flame. [125433] counts that. If no place at all is found, the Sim keeps the child and tries again with the next order, as without a fire.

**As a zombie** the entry "Put Down" on the child itself stays hidden in the menu: the menu asks a test that runs for every order of every Sim, which is left alone. "Put Down Here" on the ground works, and so does every order that needs free hands.

**Beside other fixes.** `putdownplace` and `reachplayhh` leave burning lots alone as before. `socialwarnwho` and `hhalarmactive` use the same method as `firewatch`; either order works. If one child was warned about and another is the one in need, `socialwarnwho` may still give that other one its own warning during the fire.

**In a save:** only the game's own watch and alarm. Without the mod a watch that was started again ends after its hours with the game's check, as any other.

Not covered: a social worker who is already on the way when the fire starts.

## Test

Repaired after a first run on 2 Jan 2027, in which both checks stopped with the switch off because of faults in the checks; both passed in the next run the same day: the pick-up is now an order, and the check puts out every flame on its test lot, which had none before, and waits until the game says nothing burns. "clean" waits too, and does not answer "failed 0" while something still burns. Before, it searched the lot for the flame, and the game does not find an object made in the same step, so the flame burned on.

First run, switch off: with the home burning, the social worker was sent. That is the fault `firewatch` is for. The rest of both checks gave no answer in that first run.

`putdowninfire-force`: a test mother with a toddler in her arms on an empty lot, three times. She catches fire, then she counts as a zombie, then a flame burns 8 m away. She picks the toddler up by an order of her own, because the game lets only a Sim's own task start her idles. Each time another order to the toddler (Snuggle) and "Teach to Walk", which was allowed before, must be refused, and the check reads whether the toddler is on the ground, whether she panics, and how far the toddler is from the flame.

`firewatch-force`: a hungry test toddler in the played family and a flame in the yard. The game's watch is started and judges at once, with the flame and after it is out. The request for the social worker is taken back in the same step. The verdict is that of the first half. The second half counts as wrong only when the fire really was out.

Simulated: the flames call nobody, do not spread and ring no smoke detector. Their own alarm is taken away, so they only smolder; otherwise they would burst into full flames after 10 minutes and could spread from minute 23, within the 25 minutes the check waits. Being a zombie is only the mark the game's test reads, without the change of looks. The four hours are not waited for.

## Result (2027-01-02, run multi-28b)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `putdowninfire` | A mother who burns, is a zombie or has a flame 8 m away keeps the toddler in her arms each time | The toddler is put down each time; she then panics as the game wants, and with the flame near she moves at least 2 m away first. Teaching to walk stays refused |
| `firewatch` | The social worker is sent while the home burns | He is not sent, the watch goes on for 4 hours. Once the fire is out he comes as before |

Forced: the Sims, the flames and the end of the watch were set up by the check. Not seen in a natural run.
