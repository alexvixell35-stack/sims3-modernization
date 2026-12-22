# 10500. Messages in the HUD (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/UiMessages.cs`, checks in `UiMessagesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `tnsqueue` | on | 92000 / 92001 / 92002 | a message that arrives while another one is open gets its own turn on screen |
| `tnsclickinv` | on | 92003 / 92004 / 92005 | a click on the picture in a message finds an item in a chest or fridge from anywhere, and the family member who carries it |

92006-92029 are spare.

## tnsqueue

- Cause: when a message arrives while the window is open, the game only raises the page count and lets the tab glow. The time belongs to the message on screen; when it is up, the window slides away and every glow is cleared, read or not.
- When: "Bill arrived" is open, "Your Sim got promoted" comes in, the window closes a moment later. The second message was never on screen and nothing says so.
- Fix: the mod remembers which messages have not been on screen yet. When the time of the open message is up and others wait, the window turns to the next one and gives it its own time; it slides away when none is left. The order is the game's own: first the tab in view, then the other tabs in the order the game uses, the oldest first. A tab stops glowing when its last waiting message is shown. Closing or hiding the window with a click ends the run, and what was waiting then is not brought up again by itself (it stays in its tab). EA's limits hold: 0.5 s before the window opens (`kShowDelay`), the time each message was sent with, and 120 s after which a message that is not on screen closes itself (`kIndividualTimeout`, all shipped values). So if very many wait, the last ones can still run out, as today.

## tnsclickinv

- Cause: the code compares the inventory with the family inventory of the lot in view, and that is empty when nobody lives there: the click ends in a script error. An item in the pocket of another family member is not handled at all.
- When: The camera is over a park and the player clicks on a message about something in a fridge or chest at home, or about something another family member carries.
- Fix: without a household inventory in view, the inventory of the chest or fridge opens as it does at home; the family inventory stays closed outside buy mode, as today. If another Sim of the family carries the item, the camera goes to that Sim. The selected Sim is not changed.

## Overlap

- `blanktns` (docs/869, in the mod already) hooks the same check inside `NotificationManager.Add`. Both work in either order. `Add` itself is compiled before the mod loads and cannot be hooked.
- Tiny UI Fix changes `StyledNotification.Show`. This branch hooks the `Show` of the base class, which that one ends with, so both work together.
- simler90's core mod does not change any of these methods.

## Looked at and left alone

- Loading the pictures of a message only when it is shown (lead C5): not built. The lead said messages are kept for ever; they are not, a message that was turned away from closes itself after 120 s. With `tnsqueue` every message is shown, so its pictures are needed anyway. And the picture is taken when the message is sent on purpose: later the Sim or object may be gone.
- `NotificationManager.Show` does not look at the glow of the Store tab. That tab only gets messages from the online store.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
