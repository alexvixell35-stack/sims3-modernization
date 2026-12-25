# 12475: date calls from work, jealousy traits, break-up by text

Status 2026-12-25: decompiled and read, built, NOT RUN. Code: `mods/ts3fixes/src/JealousDate.cs`. Each has its own switch, all ON. No tuning is changed, the player's orders are untouched.

| Switch | EA | Now | With simler90's gameplay core mod |
|---|---|---|---|
| `datecallatwork` | An admirer phones for a date without anybody asking whether he has time. On a yes he is sent to the date at once, also from work. | No call while he is at work or about to go, at school, on service duty or in a role. | works (he does not change this) |
| `accusetraitswap` | When a couple meets, the partner may accuse the cheater. EA asks the cheater for Stone Hearted and the partner for No Jealousy. | No Jealousy is asked of the cheater, Stone Hearted of the partner. | stands down |
| `pdaaccuse` | A kiss is judged twice. The second time nobody asks for No Jealousy or whether the kiss was refused. | Both count the second time too. | stands down |
| `textbreakforeign` | A break-up by text with a partner in another world leaves both listed as partners. | Both entries are cleared. | stands down (his version clears them too) |

The game's text for No Jealousy: "You'll never have to deal with the negative effects of other Sims being jealous of you." So the reward protects its owner from accusations. It does not make the owner less jealous.

## Notes on each

- **datecallatwork** (`AttractionNPCBehaviorController.AttractionDateAlarm`): the question is `Phone.Call.IsSimAvailableForCall`, which EA asks before every random call of a neighbour. Its two answers about the hour do not count here: EA picks the hour of this call itself, from 4:00 to 22:00, and `datecallhours` (#1456) moves late calls to exactly 22:00, which that method calls "too late". In those hours the method does not get to the job, so job, school, service and role are asked separately. A skipped call is EA's own way without a call: tomorrow's alarm is set as always. It does the same as `attractioncallgate` (#1126, on main) and goes around it; both only set the chance to 0 for the one alarm and put it back. `datecallvenue` (#2102) acts later, when the call is answered. An admirer who is a service Sim never calls, as with EA's other calls. That a yes takes a Sim out of a workplace is read from the order's priority, not seen.
- **accusetraitswap** (`RomanceVisibilityState.RegisterToAccuseCheatingSim`, `GetChanceOfAccusing`): EA reads the two "who cheats on whom" fields only to pick the traits. Our hook exchanges them for the one call, so EA's own code asks the right one. If both cheat, EA's test is right either way. The chance is 0 for a spared cheater, which covers a trait that came after the listener and a couple where both cheat but only one is spared. Some cheaters who were safe by mistake can now be accused: those whose partner has No Jealousy, and Stone Hearted ones. #1175 hooks the listener itself (`CheckIfCoupleNeedsToAccuseEachOther`) and calls EA's body, so both work together.
- **pdaaccuse** (`RomanceVisibilityState.AccuseSimForPda`): the first look is `SocialInteractionA.ReactToSocialCallback`. The refusal needs no more than a small hook: the kiss is still the running social of the one who tried it, and its answer is asked the way the first look asks. The one who tried is still accused. The first look also asks parties and other situations; that is left out.
- **textbreakforeign** (`Phone.SendBreakUpText.OnCallFinished`): `SocialCallback.BreakUpRequestSucceded` clears both after the same two calls. Only an entry that names the other one is cleared. **This is in the save**: the value (0) and the field are EA's own, so a save test is not needed for the format; a look at the panel after a trip, a text, a save and a load would still be good. Pairs who broke up by text earlier are not repaired.

Whose code runs is read from the method's body before our swap (docs/11900). A body that is not EA's leaves the fix out, with a line in the applied log.

Counters (found while off / done / errors): 120191-120193 `datecallatwork`, 120194-120196 `accusetraitswap`, 120197-120199 `pdaaccuse`, 120200-120202 `textbreakforeign`.

## Test

Queue `jealousdate-1225`: `jealousdate-date`. The repros `jealousdate-swap`, `-pda` and `-text` are not in a queue, because they need a load without simler90's core. All four are SIMULATED: EA's own method is called on a case made for the call, one command per arm, with controls in each. Not covered: the call, the accusation, the kiss and the trip as they happen in play, and Stone Hearted by itself.
