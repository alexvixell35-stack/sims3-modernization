# 12277. Small faults of home life: put down here, a cold fireplace, a cancelled hack, a forum reply (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HomeLifeFix.cs`, checks in `HomeLifeFixChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked otherwise;
values are from the shipped tuning XML.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `putdownherefirst` | on | 115943 / 115944 / 115945 | "Put down here" with a child is done before the waiting order that would put the child down elsewhere |
| `petputdownfirst` | on | 115946 / 115947 / 115948 | "Put down here" with a pet is done before the orders after it |
| `coldfireplace` | on | 115949 / 115950 / 115951 | a fireplace that is out has no fire-danger alarm |
| `hackcancel` | **off** | 115952 / 115953 / 115954 | a cancelled "Hack onto club listing" grants nothing |
| `forumreplyfirst` | on | 115955 / 115956 / 115957 | a forum post with a reply is shown before one that still waits |

115958-115972 are spare. "would" counts in both arms, "fixed" only with the switch on.

## putdownherefirst

- Cause: `PutDownChildHere` is an immediate order. It runs at the click, beside the queue, and puts the real order (`PutDownChild`) at the end with `Add`. When an order that needs free hands already waits, that one runs first: its transition (`CarryingChildPosture.GetStandingTransition`) puts the child down where the Sim stands. `PutDownChild` then finds no child and is dropped.
- Not the fault: "put down here" first and another order after it. EA does these in the right order.
- Fix: `PutDownChild` goes in front of the first waiting order that needs free hands, with EA's own `AddNext` and an order function. Whether an order needs free hands is EA's own question (`Posture.Satisfies` with the order's preconditions).
- What stays in front of it: the running order and what belongs to it, an earlier put-down, a more urgent order, and every order that is done with the child in the arms. "Put in crib" is such an order: done after the put-down it would find no child and be dropped. These are done in the order of the clicks.
- When it happens: something that is done with the child in the arms is running (snuggle, tickle, toss in the air, watching an aquarium), and behind it waits an order that needs free hands. "Go here" is no such case: it ranks below a normal order (`GoHere.Init` calls `LowerPriority`), so EA drops it as soon as another order is given, with and without the fix.
- No waiting order is cancelled that EA would keep, and none runs twice. An order that wants the child back in the arms *behind* one that needs free hands is lost in both arms, as in EA's game.
- The chosen spot can't be reached: `PutDownChild` gives up before it touches the child, who stays in the arms in the carrying posture. The order leaves the list alone, and the next one puts the child down where the Sim stands, as without the fix. Read in the code, no repro.
- Left as it is: the order that needs free hands is already running (its transition is putting the child down). A firefighter at his job gets EA's body (Fire priority).

## petputdownfirst

- Cause: `Sim.PutDownPetHere` is a normal order in the queue, and it puts `PutDownPet` at the end. With "put down here" and then any order that needs free hands, the pet lands where the Sim stands (`CarryingPetPosture.GetStandingTransition`). With "Go here" as the next order the Sim carries the pet off first and comes back.
- Fix: `PutDownPet` is the continuation of "put down here" (`PushAsContinuation`), as EA does it with a child in "Let out" and "Put in crib".
- EA's way stays when a waiting order can only be done with the pet in the arms (bath, hug, smooch, bring inside), and when the queue refuses the continuation because the first waiting order must run.
- The spot can't be reached: the pet stays in the arms, the next order goes on.
- `petputdownwait` (docs/578) is another fault, no overlap.

## coldfireplace

- Cause: `Fireplace.UpgradeChangedCallback` starts the alarm "Check For Objects To Catch On Fire" when the upgrade changes from fireproof to another one, and does not ask whether the fire burns. `StartFire` starts it with the fire and `StopFire` ends it, but only for a lit fire. So the alarm runs beside a cold hearth until the fireplace is lit and put out once.
- What it does: every 15 minutes, for all fireplaces and fire pits, a chance of 1 to 5 % that something within 2 m burns, and 0.15 to 3 % when nobody is in the room.
- Fix: after EA's callback, and at each check, an alarm beside a fire that is out is ended as `StopFire` does it. A lit fire keeps its alarm and its check, also after such an upgrade: the question is `IsLit`, which `StartFire` sets before it starts the alarm. Fire pits call the same base methods.
- simler90's core replaces `CheckForObjectsToCatchOnFire` with another chance and does not ask for a lit fire either. A lit fire goes to the installed body.
- **Save:** the alarm is saved (`AlwaysPersisted`). An old one in a save ends itself at its first check, up to 15 Sim minutes after the load. The fix writes nothing of its own; a save made with it holds one alarm fewer. Without the mod it loads as any other.

## hackcancel (off)

- Cause: `Computer.HackOntoClubListing.Run` asks whether the 30 minutes were finished only for its return value. A hack that is cancelled in the first minute opens the club, gives Fight the Power and starts the cooldown of 24 hours.
- Fix: our copy of EA's `Run` with that one question in front. A Sim who is called away keeps the cooldown free too, and gets no access.
- Off by default because it takes a shortcut from the player. With the switch off at load nothing is swapped.
- `Computer.Hack.Run` has the same fault (cheer and moodlet after an early cancel). Not built.

## forumreplyfirst

- Cause: `Computer.ForumPosting.TryGetPosting` keeps the first post and stops there unless that one has the reply. A reply to a later post is not shown until the first one has expired (24 h) or is deleted (48 h).
- Fix: when EA's choice has no reply, the first post that has one is taken. With no reply anywhere, or a reply on EA's choice, nothing changes.
- The chance of a reply, 0.5, is a default in the code; the tuning XML has no value for it.

## Saves

`PutDownChildHere.Run`, `PutDownPetHere.Run`, `Fireplace` and `HackOntoClubListing.Run` can be on a saved stack. Their hooks have an original stub, so the stub remap in `SavedStacks.cs` covers them as it does every swap of that kind (docs/242). Not tested for these.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off `verdict: BROKEN`, on
`verdict: FIXED`, errors 0. The Sims and the cat are made for the test and deleted afterwards. Lines that start with `setup:` are failures of the
test; `control:` and "only one of" are real ones.

- `putdownherefirst`: the running order is a snuggle. (The first version used "Go here", which EA drops, job r22-new8p: "an order is missing".)
- `petputdownfirst`: the Sim and the cat are made friends first (liking 80, our number), and a pick-up that ended without the cat is asked again up to 4 times (ours).
  In r22-new8p the pick-up had ended with the cat on the floor; why is not known.
- `petputdownfirst` (since 12-24) is SIMULATED: the Sim holds the cat, the list is filled by hand, EA's own "Put down here" is run by a direct call and the place of the real put-down on the list is read. Nobody walks.
- `putdownherefirst`: "somewhere else" is more than 2.5 m from the chosen spot. That limit is ours.
- `coldfireplace`: without a fireplace on the home lot the setup makes a base game one by its resource key (the buy catalogue sells none). Controls with a burning fire in both arms. The old alarm out of a save is made by hand and checked in the on arm only, because EA's check could start a fire.
- `hackcancel` needs a package built with `build-fixes.ts --on kHackcancel`, and a world with a club that refuses the Sim. Read in the first Sim minute after
  the order ended: cooldown and the club's list of admitted Sims must agree; the moodlet is only printed. In r22-new8p the cooldown was there an hour after the cancel, the moodlet was not.

`coldfireplace-save` (queue `coldfireplace-save-1223`) is a save test, NOT RUN: with the switch off it makes the alarm and saves, loads with the switch
on, waits 35 Sim minutes, saves and loads again. The census (op `census`) should say 1 or more before the save, 0 after the wait, 0 after the second load.

No repro for: a spot that can't be reached, a waiting "Put in crib" or bath, a hack that is finished with the switch on.
