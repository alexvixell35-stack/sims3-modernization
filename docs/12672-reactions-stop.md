# 12672. Sims that stop reacting (2026-12-31)

Status: proven in game 2027-01-01 (forced run solo-2384a). Sources `mods/ts3fixes/src/OverlayStuck.cs` (with the hook), `TalkHeadStuck.cs`, checks in `OverlayStuckChecks.cs`; one line in `ReactOverlay.cs`. No tuning file changes, nothing new in a save.
Two bugs of the game, the first with two causes. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `overlaystuck` | on | 121750-121752: reactions that were never ended (off; one that stays in the list counts again at each later full reaction) / ended or taken off the list (on) / errors |
| `talkheadstuck` | on | 121760-121762: talks that kept the head in use (off) / put right (on) / errors |

## What happens

A Sim can cheer, cry or talk with the hands while another animation runs. The game notes in the script which body parts such a reaction uses (`OverlayComponent.mAwarenessPartsUsedFlags`) and clears them when it ends. The next reaction only gets the parts that are free.

- **No version for the posture or age.** 20 of the 184 reaction types in the game's table exist for a standing posture only: 12 for people, among them Terrified, the reactions to rain, snow, hail and a rainbow, and Wowed, and 8 for animals. Some also leave out ages, in any posture: Oooh, Amazed and Fascinated have no version for children and younger. `OverlayComponent.RequestOverlay` first notes the parts, then `OverlayInstance.PlayOverlayCallback` looks for the version. Finding none, it returns at once: the parts are never cleared and the reaction stays in the list of running ones. A Sim who sits and idles while a ghost or a werewolf frightens it comes here.
- **A reaction that breaks off.** The callback has no `finally`. When a reset or an error goes through it, the reaction stays in the list. The reset of the Sim itself gives the parts back, but does not touch the list.
- **Talking with busy hands** (`talkheadstuck`). In a group talk with the arms in use and the head free, the game notes the head but plays the talk on the face, and clears only the face. The head stays in use.

No animation is held: only the note in the script stays. But everything that asks it is refused from then on:

| | no version | no version, then a reset; or cut off by a reset | talk |
|---|---|---|---|
| Reactions the Sim stands still for (`IdleManager.PlayReactionAnimation`) | none play | play | none play |
| Reactions over another animation | thought bubble only | play | face only |
| Walks with a gesture at the start | the Sim may stand up to 2 game minutes at the end, waiting for the list to be empty | the same | - |

The only other place that clears the note is the reset of the Sim (`Sim.DoReset`). No place was found that clears the list. Both are part of the Sim's saved data, and no step of loading was found that clears them.

## The fix

- `overlaystuck`: when the callback comes back without having ended the reaction, it is marked as stopped and the game's callback runs once more. That is the game's own end of a stopped reaction: it clears the parts, tells the listeners (the walk that waits, the list) and plays nothing. A reaction already removed has no level any more and is left alone. When a reset or an error breaks the callback off, the game's own complete callback ends the reaction. A leftover of an earlier reset is taken off the list when the next reaction starts that gets the whole body, because the game gives the whole body only when no part is in use.
- `talkheadstuck`: before the talk plays, the face is noted instead of the head, as the game clears it. Only when no running reaction uses the head; an entry in the list that claims the arms while the arms are free does not count as running. A head left over from an earlier talk is put right on the way.
- `reactoverlay` (docs/686) plays reactions for busy seated Sims too and did not ask for the posture. With `overlaystuck` on it no longer starts a reaction without a version. Such a reaction waits in the game's queue and, if its turn has not come, is dropped after 2 seconds (`kReactOverlayStaleMs`) like every other late one.

Not covered: a Sim whose body is already noted as in use by the first bug in a save stays so until it is reset. After that reset its reactions play, and the leftover in the list goes with the next one that gets the whole body. How often the second bug comes up was not counted.

## Test

`overlaystuck-force`: a Sim of the family gets the game's sitting posture on a real chair for the length of one call, then Terrified, then Cheer standing; read again some seconds later. `cut`: Terrified breaks off with an error, made by an empty row in the reaction table for the length of one call; this stands in for a real reset in the middle of a reaction, which was not forced. `left` and `leftover`: a list entry as a stuck reaction leaves it, the two calls that `Sim.DoReset` makes, then Cheer. `talkheadstuck-force`: the hands are set to busy, the Sim gets the game's talk reaction, and after its end Cheer.

## Result (2027-01-01, run solo-2384a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `overlaystuck` | Terrified while seated, no version for it | Stays listed, arms and head stay in use. The next Cheer is a thought bubble only, and the lock is still there some seconds later | All free, Cheer gets the whole body |
| `overlaystuck` | Terrified breaks off with an error | The same lock | All free, Cheer gets the whole body |
| `overlaystuck` | An entry left in the list by a reset | Still listed after Cheer began | Gone |
| `talkheadstuck` | Group talk with busy arms, head free | Head in use by nobody afterwards, Cheer plays on the face only | Head free, Cheer gets the whole body |

Forced. The error is made by hand in place of a real reset in the middle of a reaction, and the leftover entry is written by hand. Not seen in a natural run, and how often it happens in play was not counted.
