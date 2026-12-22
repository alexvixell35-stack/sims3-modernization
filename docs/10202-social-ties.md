# 10202. Socials about the right Sims (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SocialTies.cs`, checks in `SocialTiesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `romanceingroup` | on | 89060 / 89061 / 89062 | the first kiss a love charm promises is also accepted in a group |
| `burglarfreecop` | on | 89063 / 89064 / 89065 | setting a burglar free angers the officer by what he and the Sim think of each other |
| `divorcewitness` | on | 89066 / 89067 / 89068 | a divorce with one spouse in town is witnessed, and by the real liking |
| `askbreakupabroad` | on | 89069 / 89070 / 89071 | asking somebody to leave a partner in another world works without a travel record of the one who asks |
| `dramaticpartner` | on | 89072 / 89073 / 89074 | who cries of joy after the first kiss, or laughs about a thrown potion, turns to the other Sim |
| `almamaternone` | on | 89075 / 89076 / 89077 | two Sims without a school no longer went to the same school |

89078-89089 are spare.

## romanceingroup

- Cause: the test for the "Imminent Romance" moodlet takes the moodlet away, and in a talk of more than two the rules are asked once for each member.
- When: When a bystander is asked first he uses the moodlet up, and the Sim who is kissed is judged as if there were no charm.
- Fix: while EA asks the members one after the other, the moodlet stays, and it is taken away when all of them have been asked, as EA's test does. Everybody in the talk is then asked under the same charm. With two in the talk nothing changes.

## burglarfreecop

- Cause: the change between the Sim and the police officer is worked out and stored with the burglar in the place of the officer.
- When: The amount belongs to a third Sim, the officer's other feelings of the moment stay, and the burglar is written into the saved relationship of two others.
- Fix: the amount is worked out from the Sim and the officer before EA's step runs, and set for these two afterwards. The burglar is taken out of what they think of each other. Freeing the burglar, his thanks and the officer leaving are EA's.

## divorcewitness

- Cause: the test for relatives reads the second spouse of the list, who is missing when only one is in the world; the test for friends uses the usual liking of a friend, not the real one, while the tuning text asks how high your liking is.
- When: A marriage that ends without a social while one spouse is away stops with an error: nobody is shocked and the event for the break-up is lost. A friend at odds gets the moodlet all the same.
- Fix: each spouse who is in the world is looked at, with EA's radius, threshold, moodlet and reaction. A relative always feels for the divorce; anybody else when the liking for one of the two is above EA's threshold. When nothing would differ, EA's own code runs.

## askbreakupabroad

- Cause: the travel record of the one who asks is used without a test; a Sim who never came along on a trip has none.
- When: The request is accepted and stops with an error, the couple stays together. When it is refused, the notice has no name in it.
- Fix: without a record the half of the one who asks is left out; the couple is separated, and the partner abroad dislikes the one who asked, as EA does it for others. The notice of a refusal names the partner from the travel record.

## dramaticpartner

- Cause: EA aims the reaction of the Sim who was kissed at himself; the line for the other one names the partner. The same slip is in the laugh after a potion was thrown for fun.
- When: He looks at nothing and has no partner to look at.
- Fix: only these two reactions are turned to the other Sim: the crying of joy of a Dramatic Sim after "First Kiss", and the laugh of a Sim who was hit by a random dew potion.

## almamaternone

- Cause: the names of the schools are compared without a test for empty ones; the question is also offered about Sims who only have a university degree.
- When: Both get the liking for a shared school and the notice that they went to the same one.
- Fix: with two empty names there is no bonus. When the other Sim has a degree but no school, EA's own notice for university degrees is shown, which names the degrees and no school.

## Overlap

- `fix/talkorders1222` (docs/10000) and `topicbind` (docs/3406) hook other methods. No merge order is needed.
- simler90's core mod replaces "Rebound Kiss", which runs EA's step after a kiss; `dramaticpartner` works for it too. It also replaces the rule check `Conversation.IsSuitable`, which asks the test of `romanceingroup`; the fix works with that version as well. It changes none of the methods hooked here.

## Looked at and left alone

- The store's wishing well has a Sim react to himself too; this can be meant, so it stays.
- A witness of a divorce gets the moodlet but does not join in the shocked reaction: as EA made it.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
