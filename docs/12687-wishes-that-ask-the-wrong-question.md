# 12687. Wishes that ask the wrong question (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2403a). Sources `mods/ts3fixes/src/PartyWishes.cs` and `PartyWishesChecks.cs`. No tuning file changes, nothing new in a save.
Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `greatparty` | on | 122510-122512: answers that differ, left alone (off) / corrected (on) / errors |
| `degreewish` | on | 122520-122522: the same three |
| `pondfish` | on | 122530-122532: the same three |
| `trickshotwish` | on | 122540-122542: the same three |
| `tenthpartner` | on | 122550-122552: the same three |

## What happens

- **`greatparty`**: with University Life a party above "great" (score 65) is amazing (90), killer (120) or raging (150). `HouseParty.IsGreatParty` says yes only to exactly "great", so the better party leaves "Throw a great party" open. There is a second mistake. At the end the game gives the moodlet, then adds the number of guests plus 5 to the score, and only then asks for the wishes. A party of 76 with ten guests gives "Threw a Great Party" and is judged as amazing. A middling party of 55 with ten guests gives no moodlet and is judged as great.
- **`degreewish`**: "Complete the Business degree" and its five sisters are tested as "enrolled, and no more than 0 credits". They come below "Earn 32 credits", so they are never offered. "Earn 16 credits" and "Earn 32 credits" are thrown away, with all that follows them, when a term brought more than that number.
- **`pondfish`**: "Analyze fish" counts only a fish in a bowl. Analyze on a pond or the sea gives the same fish analysis for the skill and sends the same event, with the terrain as its target.
- **`trickshotwish`**: text and event of both wishes agree: 203586756 is "Learn the Putt-Putt Gnome Trick Shot" and waits for the gnome trick, 203586757 is "Learn the 8-Ball Frappé Trick Shot" and waits for that one. Only the tests "knows it already" are swapped in the game's table. A Sim who knows one of the two can wish to learn it again, which cannot be fulfilled, and the other wish is thrown away.
- **`tenthpartner`**: the lifetime wish Heartbreaker counts ten partners. The event of a new relationship bit is sent before the bit is stored, so on the tenth partner it counts nine. It completes at some later relationship event.

## The fix

- `greatparty`: amazing, killer and raging count as great. Once the party has ended the answer is the one from before the bonus. A birthday party without a birthday and a wedding party without a wedding, which give the lame moodlet, do not count as great. This rule for the failed birthday and wedding party works with and without University Life; the rest of the switch changes something only with that pack. The challenges that ask for a great party use the same answer. `NpcParty` needs nothing, its outcome is always "good".
- `degreewish`: enrolled and not finished means offered. A number already reached is satisfied, the game's own answer for that, and its followers are tested next.
- `pondfish`: the terrain counts as well. Only the action on water sends this event with the terrain.
- `trickshotwish`: the test follows the event the wish waits for, so a corrected table stays right.
- `tenthpartner`: the Sim the event is about is counted on top, unless the two have been partners before. The order of the event stays, other wishes need it.

simler90's core replaces `IsGreatParty` in both party classes and already accepts the better parties. It does not have the second part: the bonus still changes the answer. So the hook is installed with it too, and then changes something only for the bonus and the failed birthday or wedding.

Not covered: wishes that were thrown away earlier in a save come back only when the game offers them again. A degree wish follows "Earn 32 credits" and appears after the next term.

## Test

`greatparty-force`, `degreewish-force`, `pondfish-force`, `trickshotwish-force` and `tenthpartner-force`. Each does all of it in one step with the game's own wishes and judges, and puts back what it changed. `greatparty` runs the game's real end of a party twice. It puts back the time of the latest party, the topic "Party Over" and the cheers of the hosts. What stays: two "party over" notices, party moodlets of the hosts that were paused and now run on, and a party wish or challenge of the player's own that the two parties fulfil. Use a save you don't keep. `greatparty` also says whether the loaded game already knows the better parties, by asking its own getter without our answer. The middling party is wrong with and without a core mod, so the test shows the fault in both. In `pondfish` the event of the analysis is sent by the test, no Sim walks to a pond.

## Result (2027-01-01, run solo-2403a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `greatparty` | Ten guests, a middling party that gives no moodlet | Counts as great | Does not count |
| `greatparty` | Ten guests and the great party moodlet | Counts | Counts |
| `greatparty` | An amazing party | Counts (simler90's core already answers this one) | Counts |
| `degreewish` | Six degrees, 36 credits: the wish to complete the degree | Offered in 0 of 6 | Offered in 6 of 6 |
| `degreewish` | The same: the wish to earn 16 credits | Thrown away in 6 of 6 | Satisfied in 6 of 6 |
| `pondfish` | A fish analysed at a pond | Does not count | Counts |
| `trickshotwish` | The Sim knows one of the two trick shots | The wish for the known one is offered, the other thrown away | The other way round |
| `tenthpartner` | Nine former partners, then a tenth | Stays open | Complete |
| `tenthpartner` | The ninth one a second time | Does not count | Does not count |

Not shown: an amazing party in a game without simler90's core, where EA's own code answers.

Forced: made parties, Sims and events. Not seen in a natural run.
