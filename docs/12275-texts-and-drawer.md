# 12275: three texts, the open dresser drawer and the hopscotch court

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/TextSend.cs`, checks `TextSendChecks.cs`,
repros `ForceTextSendHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `admirertext` | on | 115883 / 115884 / 115885 | a secret admirer's text shows EA's secret admirer picture and does not name the sender |
| `woohootysent` | on | 115886 / 115887 / 115888 | a WooHooty text counts as a sent text |
| `woohootyout` | on | 115889 / 115890 / 115891 | the guest of a WooHooty text arrives while the texter is out: the texter's orders stay |
| `drawerfootprint` | on | 115892 / 115893 / 115894 | the footprint of an open drawer goes off when the order ends without closing it |
| `hopscotchfootprint` | on | 115895 / 115896 / 115897 | the footprint of a hopscotch court goes off when a turn ends before the jump |

115898-115912 are spare.

## admirertext

- Cause: the short `Phone.ViewText.Init` takes a second picture and passes null on. The secret admirer text is the only one that has
  such a picture (`ep9_balloon_text_secretadmirer`, which ships with the game). Without it the balloon shows the sender's face.
- The queue entry says "Receive Text from <name>" as well, so the secret is out before the phone is in his hand.
- Fix: the picture arrives. A text with a second picture has EA's own neutral name, "Receive Text". All other texts keep both.

## woohootysent

- Cause: `SendWooHootyText.OnCallFinished` is the only text that does not run the common part, which sends `kSentText`.
- Fix: the missing event. As with EA's other texts it also comes after a refusal.
- The rest of the common part (the receiver takes out his phone and reads) is not added: he sets out at once instead.

## woohootyout

- Cause: `SendWooHootyText.GoToLotSuccess` runs when the guest has arrived. It cancels all orders of the texter wherever he is.
  Somebody who went to work or to the park after the text loses everything the player gave him.
- Fix: when the texter is out, none of these steps run. A notification with EA's own text says that the attempt came to nothing
  ("... WooHooty text attempts were unsuccessful"). EA shows that text as a dialog that stops the game; here it is a notification,
  because the arrival comes at some later moment.
- "Out" is judged at the arrival, not when the text is sent: the texter is not on the lot the guest has come to. This also covers a
  texter who is between two lots, has moved house, or has lost his home since then. Only if the guest himself is on no lot is the
  texter's home of today used.
- A texter at home loses his orders as before; that is what the text is for.
- The hook sits on top of `woohootywait` (docs/573 §4), which goes on to work for a texter at home.
- NRaas Woohooer has a class of its own for this text; `woohootyout` does not cover it.

## drawerfootprint

- Cause: the footprint for an open drawer goes on in `Dresser.RouteAndOpenDrawer` and off only in `CloseDrawerAndExit`.
  `CreateAnOutfit.Run` has two ways out that skip it: Plan Outfit is cancelled while it waits for its turn, or the Sim is no longer
  playable. A reset skips it in all orders. The space in front of the dresser stays blocked until somebody closes a drawer there.
- Fix: at the end of the order (`Cleanup`) a footprint that is still on goes off. Five orders: Plan Outfit, Change Clothes, Put On
  Uniform, graduation robes and special uniform.
- Left alone while another Sim uses the dresser (a pet on top does not count), and by an order that never got to the dresser. So a second
  order cancelled in the queue does not touch the drawer the first one has open.

## hopscotchfootprint

- Same pattern. `HopscotchCourt.TakeTurn.RouteToStart` leaves the court's footprint on for the jump. When the turn is cancelled right
  then, `Run` leaves without turning it off, and neither its `Cleanup` nor the court's `DoReset` does. The court blocks the way until
  the next turn there.
- Fix: the same rule at the end of the turn. The waiting players use the court too, so only another Sim who has his turn counts.

The hook holds no enumerator or closure across a game call (`waitinglocals`): the game cannot save one that is asleep at that moment.

## Looked at and left alone

- WooHooty text, "no bed": EA's search skips beds in use. Before the orders are cancelled it can say "none" for the bed the texter lies in,
  so asking early would be wrong.
- Karaoke machine repair and two upgrades: the footprint goes off only at the end of `Run`; a reset leaves it on. No way out in between.
- `SpaceSimulator.WaitToLeaveSpaceSimulator` turns a footprint on and never off, but nothing calls it.
- `KissingBooth.AttendToKissingBooth` is the reverse: the footprint can stay off when somebody else has taken the booth meanwhile.
- Photo booth, balancing ball, rocking rider, wardrobe and tattoo chair turn it off in their own `DoReset`.

## Overlap

- `textdedupe` (#1564) and `queueorders` (#1754) work on other methods. No open PR with these methods was found by title.
- docs/data/mod-method-diff.csv lists none of these methods for simler90's core mod.

## Repros

`<switch>-force`, queues `force-<switch>-1223`. Test Sims are NPCs.

- `admirertext-force` makes the text and compares the second picture and the queue name. It does not look at the balloon.
- `woohootysent-force` ends the text and listens for the event.
- `woohootyout-force` lets the guest arrive while an NPC away from home has two waiting orders. The off arm can start a real WooHoo; undo
  cancels it. Run it last.
- `drawerfootprint-force` and `hopscotchfootprint-force` turn the footprint of a new object on, then begin and end an order as EA's early way
  out does. The wait or the walk itself is not played.
