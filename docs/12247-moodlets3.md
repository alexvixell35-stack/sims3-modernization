# 12247. Moodlets, part 3: mosquito bites, kelp and the Pestilence Plague (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Moodlets3.cs`, checks in `Moodlets3Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise; no player report is known for any of them.

**Our numbers.** None. The threshold of the bites is EA's shipped one.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `mosquitocount` | on | 115110 / 115111 / 115112 | mosquito bites are counted for each Sim, not for the whole town |
| `kelpplague` | on | 115113 / 115114 / 115115 | Good Mermadic Kelp cures Sick and Tired in place of turning it into the plague |
| `plaguehoneychili` | on | 115116 / 115117 / 115118 | honey and spice cure the plague in either order |
| `plagueonecure` | off | 115119 / 115120 / 115121 | honey or spice alone cures the plague, as the moodlet's text says |

115122-115139 are spare. "Errors" counts a cure or a count that did not have the wanted result.

## mosquitocount

- Cause: EA counts repeat bites in one number that all Sims share, and nothing sets it back until the game is restarted. Above 5 (shipped kBiteGravityThreshold 5) every further bite makes the moodlet worse.
- When: Island Paradise, mosquitoes. After five repeat bites anywhere in town, a Sim's second bite already gives the -20 moodlet instead of the -10 one, and once the next stage's shared number is full too, one more bite gives -50.
- Fix: The bites are counted for each Sim and moodlet. EA's body still decides, with EA's threshold: six bites for the next stage. Nothing is written to the save; the numbers are dropped when the world is left. After a load, a Sim who still has the moodlet starts at one bite again.

## kelpplague

- Cause: The kelp removes Sick and Tired together with the negative moodlets. When Sick and Tired ends, EA's code adds the Pestilence Plague unless the Sim is Bathed in Sunlight or had honey and spice. The plague was not on the kelp's list, so it stays.
- When: An occult, ghost or alien with Sick and Tired eats Good Mermadic Kelp (Supernatural and Island Paradise). The food that clears bad moodlets gives the worst sickness. Rare.
- Fix: When the removal of all negative moodlets turns Sick and Tired into the plague, the plague is removed as well, and EA's code gives Immunity as after every plague. Sick and Tired that ends by itself still becomes the plague.

## plaguehoneychili

- Cause: Only the honey moodlet looks for the other food and cures. The two spicy moodlets don't.
- When: A Sim with the plague or Sick and Tired has honey first and something spicy after it: nothing happens. The other way round he is cured.
- Fix: When a spicy moodlet is added while the honey one is there, the same two moodlets are removed in the same order as EA does for honey, and the Sim gets Immunity.

## plagueonecure

- Cause: The plague's text names being Bathed in Sunlight, sweet honey, or a spicy chili pepper. EA's code wants honey and spice together everywhere.
- When: A Sim with the plague drinks honey, or eats a chili, as the moodlet says, and stays ill.
- Fix: Honey alone or spice alone removes the plague and gives Immunity. OFF, because it changes EA's rule: text and code disagree, and which one EA meant is not known. Sick and Tired is not touched; its text names the Cure elixir only. Limit: a second chili while a spicy moodlet is still running does not count as a new one.

## Overlap

- `mosquitocount`, `kelpplague`: simler90's core does not change `BuffMosquitoBite`, `RemoveNegativeBuffs`, `BuffSickAndTired` or the kelp, so its players have both faults too.
- `plaguehoneychili`, `plagueonecure`: simler90's core changes `BuffSpicy.OnAddition` and `BuffTooSpicy.OnAddition`. By the list of its changes (docs/data/mod-method-diff.csv) that is about which animation a seated Sim plays. The hooks run whichever body is installed and add the test after it.
- `buffstate` (docs/557) and #1698 `torchedshared` repair the same kind of shared field in other moodlets; no method in common.

## Looked at and left alone

- The Moon Dial's horoscope moodlets promise luck, romance or betrayal, and the only code that names them is the list the dial draws from. Not built: EA gives no number, so any effect would be ours.
- The Cure elixir needs nothing: its recipe removes the plague after Sick and Tired.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. All moodlets go to three Sims made for the test, who are removed again.

- `mosquitocount-force`: One Sim is bitten six times, then another one twice. Control: six bites on one Sim give the next stage in both arms.
- `kelpplague-force`: The kelp's call runs for a Sim who is Sick and Tired (without the eating animation). Control: Sick and Tired that ends by itself still becomes the plague.
- `plaguehoneychili-force`: Sims with the plague have honey, then a spicy or too spicy moodlet. Control: chili, then honey cures in both arms.
- `plagueonecure-force`: Sims with the plague have honey only, or chili only. Control: Sick and Tired with honey only stays. Needs a package built with the switch on.
