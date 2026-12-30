# dialog-safe-1231: accept_all no longer accepts unknown dialogs

Done: `dialog_expect accept_all` accepts only dialogs the step names (`title`, `names: [...]`); others go to the normal autopilot
(rule, naming dialog, only button, safe default = WARN with title/buttons/type, no safe word = BLOCKED, job fails).
Time portal confirm: rule declines unless travel_future/travel_home/travel_vacation ran within 15 min.
vanilla-steps (H-move) names the move flow dialogs. Selftest: tools/selftest/acceptall/run.ts (fails on 23a40db702).

Open: not run in game; no gate, no selftest-all, not pushed. tools/harness/live-tour.ts untouched (other agent).
Not checked: buttons of the dialogs old runs accepted (opportunity and phone chat popups). They now get the safe default
(declined) or BLOCKED; watch the first run for "safe default" WARNs and "no safe button".

## Queue audit for the final clouding build (10ac9c67cb)

- 45 repros of the release, proof, lot repair, homewake, resort staff, family switch and save matrix queues (no steam167) read: none needs a `names` entry; no repro or queue changed.
- Dialogs old `accept_all` windows clicked (probe-out logs): Smart Phone (one button), the move flow (H-move names it), the trip save name (trip rule). `Loading...`/`Saving...` have no button.
- Fixed: `travel_university` did not arm the trip rules. `travel_vacation`, `travel_future`, `travel_home` did.
- Lint: tools/selftest/acceptall/run.ts, over tools/harness/repros.json of its tree.
- Not covered: a trip that comes home by itself (trip days or term over, no travel command in the last 15 minutes) gets its save name dialog declined.
- Build `ts3agent.package.dialog-safe-1231b-ea169` (file in game-copy). The branch already holds c4034d0b5d (clfinal1231d agent). No queue repinned.
- fix-repro-check exits 1 here: recloudrefusalrelease exempt but covered by far-homewake-refuse-sv. The branch changes no repro (diff vs 23a40db702); not fixed here.
