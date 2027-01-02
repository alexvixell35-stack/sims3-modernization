# 2332. Broken-off home births, fathers from abroad, the sprinkler, Untrained horses, Locate Prey and rare insects

Code: `mods/ts3fixes/src/BirthsAndYards.cs`. Six switches, on by default.

## `birthagain`: a broken-off home birth ends the pregnancy without a baby (NRaas Woohooer)

`HaveBabyHome.Cleanup` takes `mNewborns == null` as the sign that the birth never ran, and sets an alarm that starts it again a minute later. Woohooer's
`HaveBabyHomeEx.Cleanup` puts an empty list there first. EA then calls `PregnancyComplete` with no baby: the mother gets "It's a Boy", the pregnancy is
over, and the belly stays. This happens when the mother is reset or the order ends before the baby is made.

EA makes at least one baby at every birth. With the fix an empty list for a woman who is still pregnant with this pregnancy sets EA's own alarm instead.
Births by men and pet litters are not touched.

## `foreigndadtree`: a father from another world has no family tree (NRaas Woohooer)

Before a birth, Woohooer unpacks a father who lives in another world with `UnpackSim(false)`, without his family tree. EA's own code would unpack him with
the tree of his stored entry, but it finds the mod's copy and skips that. The baby is then added to an empty tree: the stored father has no such child, and
the baby has no grandparents or half-siblings on his side.

Before the babies are made, a father in the tourist household without a body and without any relations gets the tree of his stored entry. Births that have
already happened are not repaired.

## `sprinklergone`: a Sim who never reached the sprinkler counts as playing (base game)

`PlayWithSprinkler` puts the Sim on the sprinkler's list of players before the walk. When the walk is called off or blocked, nothing takes the name off. The
list is saved. Every 15 sim minutes each pair on it becomes better friends, so everyone who plays later befriends somebody who is not there, and two names
left behind befriend each other for ever. If the same Sim plays later, the name is on the list twice, and EA's timer fails with a `NullReferenceException`.

The end of the order now takes its own name off. Before friendship is given, names of Sims who do not play at this sprinkler are removed, which also cleans
older saves.

## `horsetraining`: an Untrained horse forgets its training on a move (Pets)

`HorseManager.UntrainedHorseTrainingPoints` is not part of `ExportContent`, so a town move or the library sets it back to 0. It is now written under a key
of its own and read again. Without the fix the extra key is ignored.

## `preycaught`: Locate Prey marks caught animals (Pets)

`LocatePrey.Run` marks every animal of the chosen kind and does not ask `HasBeenCaught`, which the hunt itself does. Pets in cages and beetles in jars
were marked too. Those marks are removed. If no other is left, EA's "no prey found" message comes; the map has opened by then.

## `rarejarfun`: rare insects are no more fun to watch (base game)

`Terrarium.Watch` casts the rarity to `int` and uses it as an index. The values are 64-bit hashes, the cast gives negative numbers, and every insect counts
as common. The shipped factors 1.25, 1.5 and 2 now apply to uncommon, rare and extraordinarily unusual insects.

## Test

`birthyards-force`, Steam 1.67, Bridgeport, simler90's core loaded, one start of the game.

| | off | on |
|---|---|---|
| home birth ended with an empty list of babies | not pregnant, "It's a Boy" | still pregnant, and the baby is born afterwards |
| baby of a father from China: children of the stored father | 1 -> 1, half-sister unknown | 1 -> 2, half-sister known |
| walk to the sprinkler called off | still a player | no player |
| a real player (control) | listed | listed |
| a name left from before, friendship timer | liking +4, `NullReferenceException` | no change, name gone |
| 300 training points through export and import | 0 | 300 |
| Locate Prey: 6 free beetles, 1 in a jar | 7 marks | 6 marks |
| fun from watching an extraordinarily unusual insect | x1 | x2 |
| a common insect (control) | x1 | x1 |

Woohooer itself was not loaded: the test does the same calls as its source. Not run: a real town move, two Sims left on the list, EA 1.69.
