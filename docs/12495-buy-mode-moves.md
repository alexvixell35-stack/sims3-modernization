# 12495. Moving things in Buy mode (2026-12-25)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/BuyMode1225.cs`. No tuning value changes. Code claims are
[verified, decompiled]; the order in which the native hand tool sends its calls is not readable and is marked as open.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `barndoorproxy` | on | 120321 / 120322 / 120323 | the upstairs half of a two-storey barn door goes when the door is moved or sold |
| `phoneslotreg` | on | 120324 / 120325 / 120326 | a landline put on a table in Buy mode gets calls again |

120327-120340 are spare. simler90's core mod (`docs/data/mod-method-diff.csv`) replaces none of the methods.

## barndoorproxy

- Cause: `BarnDoorHelper.DestroyProxyObject` destroys the upstairs half only when it `HasBeenDestroyed`, and drops the reference either way. Every put-down makes a new half.
- Fix: the old half is destroyed when the door is put down (EA makes the new one right after) and when the door itself is destroyed.
- A cancelled grab: with the switch on, picking the door up neither destroys the half nor forgets it. After Esc the door stands with its upstairs half as before, whatever calls the game sends.
- A door put into the family inventory loses its upstairs half when Buy mode ends. Until then, and until a sale can no longer be undone, the half stays visible.
- Nothing is destroyed while a world closes. Halves already left behind in a save stay: they can't be told from others by the code.
- Not known: what a leftover half looks like and whether it blocks anything.

## phoneslotreg

- Cause: `Phone.OnHandToolPickup` takes the phone off the list of phones that ring. Only `OnHandToolPlacementOnTerrain` and loading put it back, and a table is not terrain.
- Fix: after `LotManager.OnHandToolPlacementInSlot` a landline that is not on the list is registered with EA's own call.
- Open: whether the game also sends "placed" for a table. Then EA's code already works and the switch finds nothing to do.

## handtool_log (agent, off by default)

Writes down the order and time of pick-up, edit, sold, put into a slot, taken out of a slot, undo list, end of the mode and "gone"
(destroyed), with class, id, things in its slots, whether a phone is registered, and the family's money.

1. `handtool_log {op: on}`, enter Buy mode.
2. By hand: sell a thing and press Undo; grab a thing and press Esc; leave the mode. Or by commands: `aim`, `grab`, `sell`, `undo`, and `aim`, `grab`, `cancel`.
3. `handtool_log {op: read}`, then `{op: off}`.

The commands send what EA's own window sends: a left click at the object's place on the screen (as `tool_drag` does for walls), the
delete input of the hand tool, and the function of the Undo button. The answer's `held` says whether the grab worked. Not tried in
game: when `held` stays `nothing`, use the mouse.

What one run decides: whether a sold thing survives until the mode ends, which calls follow Undo, and which follow a cancelled grab.

## Repros

`barndoorproxy-force` and `phoneslotreg-force` (queue `buymode-1225`), one simulated command per arm: off `verdict: BROKEN`, on
`verdict: FIXED`, errors 0. The barn door repro uses bowls as stand-ins for the door and its halves.
