# 2215: drink moods never favour a Sim's traits, `bartraitsenc`

2026-12-19. Static: decompiled EA 1.67 code (confirmed in IL with ilspycmd) plus the Bars XML tuning of every installed
pack. Built, default off, not yet run in game.

## 1. The bug

`Bartending.MoodData(XmlDbRow)` fills its encouraged traits from `data.GetString("TraitsEncouraged")` (IL_00af
`ldstr "TraitsEncouraged"`). The shipped Bars XML (Moods table) names that column `TraitsEnouraged` (missing c) in all
six rows that fill it; the discouraged column next to it is spelled right:

| mood | `TraitsEnouraged` (never read) | `TraitsDiscouraged` (read) |
|---|---|---|
| WashWorry | Loner, Loser | FamilyOriented |
| Party | Excitable, Friendly, PartyAnimal | Loner, Grumpy |
| Romantic | Flirty, GreatKisser, HopelessRomantic | Loner, Unflirty |
| SkillGain | BookWorm, Genius | |
| Crazy | Inappropriate, Insane | Disciplined |
| Energy | Athletic | CouchPotato |

The column was found by checking every `row["..."]` / `GetString("...")` column name in EA's code against the column
names of every tuning XML; it is the only gameplay column found whose name exists nowhere while a near name holds data.

`Bartending.GetBestMoodFor(SimDescription, Weight, bool)` weighs each mood by rarity or popularity, +1 per encouraged
trait the Sim has, -1 per discouraged one (never below 0), and picks one at random by weight. It picks the mood a bar
customer orders (`Bartending` drink choice, the customer's traits, when the venue's `ChanceOfOrderingMoodDrink` roll
asks for a mood drink) and the mood of a bartender's "surprise" drinks (`GetRandomMoodForDrink`, the bartender's
traits). With the empty lists only the discouraged half works: a Party Animal is never drawn to the Party drink, a
Hopeless Romantic never to the Romantic one.

## 2. `bartraitsenc`

The hook on `Bartending.GetBestMoodFor` runs EA's weighting step by step, with each mood's encouraged list read once
from the Bars XML under the column the XML has (`TraitsEncouraged` when it has text, so a later pack or tuning mod that
spells it right wins, else `TraitsEnouraged`), parsed the way EA parses it. Off, or the XML not readable, runs EA's
body. EA's choice code for any Sim, household included: a data fix, no teleport, fake or skipped step, so no `hh`
variant. Installed only when the package turns `kBarTraitsEnc` on (ApplyTuned).

Counters: 12010 moods picked with the encouraged traits, 12011 trait bonuses added, 12012 errors (EA's body ran).
Offline rule check: `tools/selftest/bartraitsenc`.

## 3. Proof status

Built from code and the XML, not run in game. A run would order drinks at a bar with a Party Animal patron and read
counters 12010 and 12011 (> 0 with the switch on, 0 off).
