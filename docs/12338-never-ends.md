# 12338: moodlets and frozen needs that never end

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/NeverEnds.cs`, checks `NeverEndsChecks.cs`
(`NeverEndsCheck run`, `NeverEndsCheck result`), repro steps `mods/ts3agent/src/plugin/Handlers/ForceNeverEndsHandlers.cs`.
No tuning value changes and no number of our own. Counters are would (switch off) / fixed (switch on) / errors.
All hooks are always installed (`Fixes.Apply`) and read the switch per call. All five switches are ON by default: EA bug fixes.

## `hungerstrikeleft` (117541-117543)

- **Player sees:** a Sim joins somebody else's hunger strike and goes home before it is over. "Hunger Striking" (mood -5, with the idles of a very hungry Sim) stays for good, also after eating. Only a trip drops it.
- **Cause:** leaving the lot takes the Sim off the list and takes the protest motive away, but not the moodlet. EA's end of the strike asks the list. The shipped moodlet has no time limit. When EA itself sends a protester away because the crowd is too big, it removes all three.
- **Fix:** the moodlet goes when the Sim leaves the lot (EA's own test for leaving; the organiser still belongs to the strike), and when a townie's picketing is broken off, because that also takes him off the list. If he joins again, EA gives it again. A Sim who belongs to another running hunger strike keeps it.
- **Also: who arrives after the end.** The police break the strike up. EA then takes the moodlet off everybody on the list, but its step for a Sim who arrives stays until the officer has shouted: who joins in between gets the moodlet and keeps it for good. When the strike is won or fizzles out, EA drops that step at once. The fix does the same for the police. He still counts as a protester and is sent home with the others. A strike that still runs is not touched. The counter moves once for each hunger strike the police break up, also when nobody arrives late.
- **No free officer:** EA then leaves the protest standing until 4:00 in the morning, and this window lasts as long (#1185 ends it at once).
- **Old saves:** once after a load the moodlet is taken from every Sim who is in no protest. Two proofs, one is enough to leave a Sim alone: the lists of the running protests (EA puts restored situations into its list while loading, before "world load finished"), and the Sim's own situations. If a protest came back without its list, nobody is healed.

## `protestfrozen` (117544-117546)

- **Player sees:** little at once. A townie whose picketing is broken off and who is still on the lot at the end has hunger, energy and so on that stand still, and a protest motive he never loses.
- **Cause:** EA stops the needs of townies at a protest. A townie who drops out is off the list, and the end gives needs back only to those on it.
- **Fix:** when the protest itself ends, before the victory, the police or the quiet end is played, every Sim on the lot who has the protest motive but is on no list gets his needs back, and the motive goes. The motive is EA's own mark and is saved with the Sim, so nothing has to be remembered over a load.
- **Never thawed:** a Sim of whom one of hunger, energy, bladder, hygiene, social still falls (the protest did not stop him); a Sim with Heart Of Gold or Frozen Solid, in the mascot's costume, in a service job, in a class or caught in a rabbit hole (that order gives the needs back itself); single needs held by Stuffed, Short Out, Pristine Protection, Sanguine Snack or the fairy aura moodlet, by swimming, by a role he has taken since, or by a venue where EA stops needs of all townies until they leave; academic performance and mermaid hydration, for which nothing on the Sim says who stopped them. These keep standing still, even if the protest had stopped them.
- In a chat at that moment, Fun is left to the chat: EA puts back at its end what it noted at its start, and that note is corrected.
- Townies left over in old saves are not healed.

## `cleansheetsstay` (117547-117549): takes a small undeserved bonus away

- **Player sees:** "Clean Sheets" (+10) stays all day after a night in a sleeping bag, treehouse, trailer, fairy house or sleep pod on a lot with fresh laundry.
- **EA's intent:** the text is "These fresh, clean sheets are an absolute delight to the skin and olfactory senses!", about lying in them now. It says nothing of a good feeling afterwards. EA removes it at the end of the sleep and the nap in a bed, of the dream pod and of the nap in the fairy house. Only the other sleeping places forgot it. The shipped row has no time limit.
- **Fix:** when a Sim wakes up (`Sim.SetIsSleeping`, on a change only) and has the moodlet, it goes. The orders that remove it themselves are left alone. The nap in the Store's sleep pod gives the moodlet but never marks the Sim as asleep, so there it goes when the order ends.
- **Old saves:** once after a load it is taken from Sims who are awake and in no sleeping order or sleep pod.
- After a reset in a sleeping bag or another such place EA leaves the Sim marked as asleep (#2023 repairs that). Without #2023 the moodlet then stays until he next wakes up.
- **Downside:** Sims who always sleep in such a place lose +10 mood by day.

## `doingmoodlets` (117550-117552)

- **Player sees:** Streaker (+20), Attention Frenzy (+5), Pristine Picture (+15), Static Signal (-10) and the two home video moodlets (+20, -10) stay after the Sim was reset while streaking, riding the mechanical bull or watching TV. They have no time limit.
- **Cause:** EA removes them in a line after the activity, and a reset skips that line.
- **Fix:** after a reset these six are removed. A Sim just reset does none of these things.
- #1626 replaces the end of watching TV, which a reset never reaches; the two do not overlap. Leftovers in old saves are not healed on load; the next reset does it.

## `fireenginewish` (117553-117555)

- **Player sees:** a firefighter improves the fire engine, it is one level better, but the wish "Improve Fire Engine" stays open.
- **Cause:** two clocks run. If the walk-in animation takes longer than the 2 minutes of grace, the stage clock ends the order first. EA then fills up the missing work, but sends its event only when the other clock ended it.
- **Fix:** level raised, ended by the stage clock and not by the other one: EA's event is sent, once.
- How often the animation takes that long is not measured.
- Read in EA's code, not forced in game: `ImproveHoresPower.Run` raises the level only after a walk, an animation and a loop, so the end by the stage clock cannot be called in one step, and EA's tuning turns every resident but a firefighter away. `NeverEndsCheck` only shows that the hook is in.

## Hooks

`ImprovedProtestSituation.BaseProtest.OnSimLotChanged`, `.OnFailedProtestInteraction` and `.CleanUp`, `Sim.SetIsSleeping(bool, bool)`, `SleepPodFuture.SuperNapTM.Cleanup`, `Sim.DoReset`, `FireEngine.ImproveHoresPower.Run`.
#2023 hooks `Sim.DoReset` too; both run EA's body and then their own part, in either order. #1789 hooks the same `SetIsSleeping`, #2020 the short form that calls it; both run EA's body, so all of them work together.

## Not built: Fun that stands still after two overlapping chats

A guess from the code. The agent's Sim details now print `fun_decays`; `false` on a Sim without a chat, a job or a protest would prove it.

## Repros

- Queue `neverends-1223`: `cleansheetsstay-force`, `doingmoodlets-force`, `hungerstrikeleft-force`, `protestfrozen-force`, each off (BROKEN) then on (FIXED) with controls.
  `hungerstrikeleft-force` has two halves, both must show the bug and the fix: one leaves early, one arrives after EA's own end by the police.
  Control: who joined by the same step while the strike ran keeps the moodlet until its end.
- Queue `neverends-saveload-1223`: one real save and load, two leftovers healed, a running strike untouched.
- Forced, so not covered: a whole night in a sleeping bag (EA's own steps run, not the order), the nap in the sleep pod, a Sim of two strikes, a role or venue that stops needs, the real streak, bull ride and TV orders (the moodlets are given by hand, the reset is real), a chat at the end of a protest, the wish itself (the repro reads EA's event).
