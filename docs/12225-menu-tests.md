# 12225. Menu tests that end actions or ask about the wrong Sim (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/MenuTest.cs`, checks in `MenuTestChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Path of the exit reason.** `CheckForMotiveFailure` of the grill, oven, lemonade stand and register calls `AddExitReason(BuffFailureState)` before it answers yes. That reason is part of `ExitReason.Default`, which the sleep and toilet loops wait for. The calls inside `Run` are right and stay as they are.

**Other tests that change something.** A script went through every method of EA's named like a test (`Test`, `SpecificTest`, `...Test`, `Is...Allowed` and so on) in all script assemblies, for calls that end actions or change state, in the method and one call deep. Only the eleven availability tests above end an action. (Fires do too, in `Fire.TestSpread` and `Fireplace.TestForBurn`, but those are events of a running fire or interaction, not availability tests.) No `TestForAutonomy` method has such an effect.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `menutestends` | on | 114250 / 114251 / 114252 | opening the menu of the store's grill, oven, lemonade stand, produce stand or register no longer ends what a tired or full-bladder Sim is doing, and the grey reason names the need |
| `holodiscuser` | on | 114253 / 114254 / 114255 | a Holo Disc that lies in the world asks the Sim who uses it which forms are unlocked, not its last user |

114256-114299 are spare.

## menutestends

- Cause: the motive check that these objects use while a Sim works at them also gives him an exit reason, and their availability tests call the same check. A test runs whenever the menu is built, for any Sim who may be busy with something else, and that exit reason ends nearly every action, sleep included. The grey text says "in too bad a mood", but the check never looks at the mood.
- When: A Sim who is Tired, Sleepy, has to pee or is in distress is doing something, and the player clicks a teppanyaki grill, wood fire oven, lemonade stand, produce stand or its register.
- Fix: Inside the eleven tests that ask it (grill 3, oven 1, lemonade stand 2, register 4, produce stand 1), the motive check only answers, with the same rules as EA's, and gives no exit reason. The grey text is EA's own text for the need that said no, such as "Your Sim's Bladder is too full to do that right now" or "Your Sim is too tired to do that right now". Four needs have no such text (a vampire's thirst, a mermaid's hydration, a plumbot's battery and maintenance): there the name of the moodlet is shown. The same Sims are refused as before. While a Sim works at the object, EA's check runs unchanged and still sends him away. Classes are looked up by name; when one is missing, nothing is patched for it.

## holodiscuser

- Cause: the form test gets the Sim who is clicked for, but asks the skill of the owner of the pocket the disc is in, or else of its last user. A disc on a table or the floor has no owner, and a new one has no last user either.
- When: A disc lies in the world. A skilled Sim who has not used it last reads "Advanced Technology level N needed" on every form he has unlocked. A beginner can pick every form the last user has, and turn the disc on with it.
- Fix: For the length of the form test, and of the check when the disc is turned on, the last user is the Sim who is meant. It is put back right after. A Sim without the skill has no form unlocked, and the menu does not add the skill to him any more. A disc in a pocket still asks its owner, as in EA's code. The skill levels are EA's.

## Overlap

None found: no open branch of ours patches these tests, `HoloDisc` or `CheckForMotiveFailure`, and simler90's core changes none of them. The other mod in the comparison list that touches one of these classes changes only the drink picker of the lemonade stand.

## Looked at and left alone

- These tests change state but end no action, so they need other hooks and are not in this change: the grill and the oven note the recipe of the menu row as their current one (used only for a dish that is set again when it is finished); the chocolate fountain clears its "is changing" flag; the MP3 player removes itself when nobody listens; "Write" at the computer and the last upgrade of the food synthesizer add the skill at level 0.
- The teleport potion of the Regency cauldron leaves one invisible helper object behind per ground click while it works. EA's test makes it as a local object and gives it to nobody, so it cannot be removed after the call; a fix has to replace the whole test. That is too much for a few objects per potion.
- `WalkerClassic` has the same motive check, but nothing calls it.
- The oven's test has no part in the repro: it needs a chosen recipe and an oven on a lot. It uses the same two hooks.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
