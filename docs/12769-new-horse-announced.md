# 12769. A bought horse, a cloned pet and a divorce by text (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-26a). Sources `mods/ts3fixes/src/NewHorse.cs` and `NewHorseChecks.cs`. No tuning file changes.
Three bugs of the game: a second way to do the same thing leaves out what the first way does. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `newhorse` | on | 125400-125402: horses not announced (off) / announced (on) / errors |
| `clonedpet` | on | 125410-125412: clones not announced (off) / announced (on) / errors |
| `textdivorce` | on | 125420-125422: break-ups by text that lose something (off) / put right (on) / errors |

## What happens

- **Bought horse** (`EquestrianCenter.BuyHorse.InRabbitHole`): the game sends only `kBuyHorse`. An adoption sends `kNewPet` to each human child or older of the home, and that event alone starts the "New Horse" wishes: train it, scatter hay, fill and upgrade the water trough, bottle feed. Other wishes about horses (riding, friendship) also come from elsewhere.
- **Cloned pet** (`ScienceLab.CreateCloneOfPet.InRabbitHole`): only `kPetHadOffspring` and `kParentAdded` are sent. A birth also sends `kNewPet` to the people and `kNewOffspringPet` to the parents. Checked for the events, not for each wish of dogs and cats.
- **Break-up by text in the same town** (`Phone.SendBreakUpText.OnCallFinished`): it only calls `ForceChangeState(Ex)`. So a marriage ends as "Ex" and not as "Ex-spouse", WooHoo between the two is forgotten, and `kBreakUp`, which the descendants of Into the Future listen to, is never sent. The branch for a partner in another world does tell a marriage from the rest. The friendship history would be lost too, but `ltrhistorybits` (docs/589) already keeps that.

## The fix

- The game sends `kBuyHorse` in one place only: when the horse has just been put into the buyer's home, before the 20 minutes in the building. A listener for that event, made anew after every load, sends `kNewPet` once to each human child or older at that moment. So nothing is lost when the order is cancelled, the buyer is reset or the game is saved and loaded during the 20 minutes. `kPetAdoption` is not sent: buying is not adopting.
- The clone is the one animal that is new in the home and a child of the cloned one. The same people get `kNewPet`, the parent animal gets `kNewOffspringPet` once.
- `ForceChangeState(Ex)` for a pair of which one is just sending the other a break-up text: a marriage becomes `ExSpouse`, the WooHoo and friendship marks are put back in the field itself (the game's own way would count the friend again), and `kBreakUp` is sent once when both Sims are in the world. Partners and fiances still end as "Ex". Every other change of a relationship is left alone.

`textdivorce` does not hook the text itself. `textbreakforeign` (docs/12475), which repairs the same text for partners in other worlds, compares that method with the game's own and would stand down. The same hook works on the changed core by simler90, whose line for the same town is the game's.

## In a save

Nothing of our own is written. What stays are values the game has itself: the relationship "Ex-spouse" with its divorce mark, the WooHoo mark, and wishes of the game. Without the mod such a save loads as any other, and the pair stays Ex-spouse.

Not covered: horses, clones and break-ups from before.

## Test

`newhorse-force`, `clonedpet-force` and `textdivorce-force`, all in Sunset Valley. Each makes a family of its own (three grown, a child, a toddler, a dog), calls the game's step once and counts the events for that animal or pair. `newhorse-force` also shows that the horse is announced before the 20 minutes: the buyer does not yet like it as much as afterwards. A reset in that time is not played. Stand-ins: no walk, the horse picker is answered by the check (a small hook on `PetAdoption.BuyHorse` that does nothing else), and the text is put at the head of the sender's queue for the call. The wishes themselves are not looked at, since the game gives them to the played family only.

## Result (2027-01-02, run multi-26a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `newhorse` | A horse bought at the equestrian center: nobody in the family is told of a new pet | The three grown Sims and the child are told once each, before the 20 minutes at the center end; the toddler is not, as with an adopted horse |
| `clonedpet` | A dog cloned with the voucher: nobody is told, and the dog is not told of its young | The same four are told once each, and the dog too |
| `textdivorce` | A marriage ended by text becomes Ex; the WooHoo of the two is forgotten and no break-up is told | It becomes Ex-spouse, the WooHoo is remembered, the break-up is told once. A couple that was not married becomes Ex as before, also remembered and told |

Forced: the purchase, the voucher and the text were started by the check with a made-up family. That a wish is granted by the event was not played.
