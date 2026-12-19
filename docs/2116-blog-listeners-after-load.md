# 2116: blog listeners never come back after a save is loaded (`blogrelisten`)

2026-12-19. Decompiled C#, built, not run in game. Switches `blogrelisten` and `blogrelistenhh`, both off. Counters
10300-10304 (block 10300-10349). Code: `mods/ts3fixes/src/BlogRelisten.cs` and `BlogRelistenCore.cs`. Self-check:
`tools/selftest/blogrelisten`. Repro: `blogrelisten-check`.

## Bug [verified, decompiled]

`SocialNetworkingSkill.AddEventListeners` registers the blog app's listeners when the blog app opens (`InitBlogApp`):
- one `kGetMailSuccess` listener, which pays the mailed blog donation;
- one listener per blog-topic event, which gives the "Gotta Blog About" moodlet.

It returns early when the instance field `sBlogAppEventListener` (the listener object) is already set.

- That field is saved with the skill. It has no `[Persistable(false)]`, which EA puts on its other listener holders.
- `EventTracker` is created empty at every world start (`PreWorldStartup`), and its listeners are not saved.
- So after a save is loaded, the field is set but nothing is registered. Opening the app does not help, because the
  same early return runs again.
- `ClearCloneData` sets the same field to null for cloned skills, so EA knew the field can go stale.

What the player sees after loading a save:
- Blog topics never give the "Gotta Blog About" moodlet.
- Donations never pay. `Mailbox` still rolls `MailADonation` every day, and once it succeeds it mails a `BlogMoneyMail`
  letter each day (the flag stays set). The money and the notice come only from the missing `kGetMailSuccess`
  listener; the letter has no behaviour of its own.

## Fix

When the saved listener object has no `kGetMailSuccess` registration in this session's `EventTracker`, it is dropped.
EA's own `AddEventListeners` then registers it again, with the same listener code and the same topics.

This is checked in two places:
1. In `AddEventListeners`, when the blog app opens.
2. In `MailADonation`, the daily donation roll for every blogger in the active household. Here the fix registers right
   away: it fills the topic table with `ParseXMLForTopicData`, then calls `AddEventListeners`.

A listener that is already registered is never dropped. That test reads `EventTracker.mListeners` and matches the
delegate target, so the money cannot be paid twice, even when the switch is turned on during a session.

Scope: every blogger is a household Sim, and the fix pays household money, so it applies to them only with
`blogrelistenhh` (`HhSharedCore.Scope` rules). Both hooks are swapped only when either switch is on at load
(`ApplyTuned`). The fix adds no save/load hook: it runs when the app opens and at the daily mail roll.

Counters: [10300] stale listeners dropped, [10301] of them registered at the donation roll, [10302] exempt (household
blogger, `blogrelistenhh` off), [10303] would (both switches off), [10304] errors.

Mod overlap: none known. No NRaas or other module in `mods/` touches these listeners. Related: `blogorphan` (docs/545 batch, `WishListenerFixes.cs`) removes the one-off dream listeners that `OnBlogTopicEvent` leaves; that path is reachable again once this fix registers the topic listeners.

## Test

1. Give a Sim a blog and open the blog app once.
2. Save, quit to the menu and load the save.
3. Wait for a donation day, or raise the donation chance.

- Switches off: donation letters pile up and no money arrives; 10303 counts.
- Switches on: at the next day's roll, 10300 and 10301 count 1 each, and the next mail delivery pays the donation and
  shows the notice.

`Ts3Fixes.Fixes.BlogRelistenCheck` reads back the hooks, the switches and the counters.
