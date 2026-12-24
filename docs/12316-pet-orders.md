# 12316: four pet orders that ended without a word (Ask Permission to Ride, Guard, Guard the House, Lure)

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/PetOrders.cs`, checks `PetOrdersChecks.cs`
(`PetOrdersCheck run`, `PetOrdersCheck result`), test steps `mods/ts3agent/src/plugin/Handlers/ForcePetOrdersHandlers.cs`. No tuning value changes.
Counters are would / fixed / errors. All hooks are installed from `Fixes.Apply` and read the switch per call; each calls EA's own body (`Orig`) and then changes the answer.
No household twin: every switch works for every household.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `borrowhorse` | on | 116783 would / 116784 fixed / 116785 errors / 116786 swimmer would be asked / 116787 another one asked / 116788 only swimmers there / 116789 borrow not started | "Ask Permission to Ride" is not offered on a pregnant horse; a family member who swims is not asked |
| `guardasleep` | on | 116790 would / 116791 fixed / 116792 errors | "Guard" lists only pets that are awake |
| `guardhouseroute` | on | 116795 would / 116796 fixed / 116797 errors / 116798 cleared while another reason to stop stood | "Guard the House" goes on after a failed walk to the front door |
| `lureempty` | on | 116800 would / 116801 fixed / 116802 errors | "Lure..." for a cat in its bag is offered only when somebody else can be lured |

Slots 116783-116812 are reserved for this doc (`kCounterSlots` 116813). Used: 116783-116792, 116795-116798, 116800-116802. The rest is spare.
"would" counts only with the switch off, "fixed" only with it on.

## borrowhorse

- Cause: EA offers "Ask Permission to Ride" for a horse of another family without asking whether the horse is pregnant. Nobody may mount a pregnant horse, and EA's own mount order hides itself then, without a text. So the follow-up order was refused in silence, or, with a second horse there, the borrow began and mounting was refused. Second cause: EA asks the nearest family member of the horse's lot for permission, and its follow-up order refuses a swimmer, so asking the one who swims ends it.
- What the player sees: the order is offered, then nothing happens (or a borrow starts that cannot be ridden). The swimmer case: nobody answers although another family member is standing dry.
- Fix: the order's menu test says "not offered" for a pregnant horse (as EA's mount order does, no text). The start of a borrow for a pregnant horse returns nothing (EA's three callers ignore the result; one is a debug order). The nearest family member who is not swimming is asked instead. If only swimmers are there, EA's own grey "nobody to ask" text shows.
- Counters: 116783 would (switch off: offered on a pregnant horse), 116784 fixed (switch on: hidden), 116786 / 116787 (the nearest one swims: off would be asked / on another one asked), 116788 only swimmers there, 116789 borrow not started (switch on), 116785 errors.
- Default: on.
- Downsides: the order is gone without a reason text (EA's mount order does the same). An order given before the pregnancy begins no borrow and ends without a text. The one asked may be another person than the nearest.
- Not changed, EA's way: a borrow already running when the horse becomes pregnant is not ended by us. A rider on another lot than the horse: EA's follow-up fails silently there; hiding it would break "go there, then ask" queues. If the horse becomes pregnant while the ask order waits and another horse of the family is there, "granted" is still shown, then no borrow starts (rare). When no borrow starts for a pregnant horse, an older borrow of the same rider is not ended (EA's start would end it).

## guardasleep

- Cause: the list of pets for "Guard" on an object (for example the kitty bag) has no test for sleep. EA's order to the pet itself hides for a sleeper, so the one chosen from the list does nothing.
- What the player sees: a sleeping pet in the list; the choice is made and nothing happens, nobody tells why.
- Fix: the list leaves out pets that are asleep (the same test as EA's own order to the pet, `IsSleeping`). Pets that are awake but busy stay listed; pets on other lots stay (EA has no place rule there).
- Counters: 116790 would (switch off: a sleeper was listed), 116791 fixed (switch on: a sleeper was left out), 116792 errors.
- Default: on.
- Downsides: a sleeping pet is missing from the list without a text why; wake it first. With only sleeping pets the order is gone.

## guardhouseroute

- Cause: "Guard the House" first walks the dog to the front door. If that walk breaks off, the game's route code leaves the failed-walk mark on the order. It is cleared only after a good walk, and EA's guard loop looks at the mark (it is part of the default reasons to stop) before its first round, so the guarding ends before it began. EA's own "Guard object" has no such mark.
- What the player sees: the dog was told to guard the house and stops at once, with no text.
- Fix: when the walk failed and the entry step has not run, the mark is cleared before the loop, and the dog guards from where it stands. Every other reason to stop stays: the player's cancel ends the order, and so does EA's own guard time (code default 60 to 120 sim-minutes; the shipped value was not looked up).
- Counters: 116795 would (switch off: the mark was standing), 116796 fixed (switch on: cleared), 116798 cleared while another reason to stop stood (the order still ends), 116797 errors.
- Default: on.
- Downsides: the dog may guard from a place away from the door. Indoors it tries the door again each round, as EA's loop does, until the guard time is over; a dog on another lot tries to go home each round. No endless loop (read in code).

## lureempty

- Cause: a cat in the kitty bag was offered "Lure..." with nobody else of the family on the lot. The list was not empty: EA's age test (child or older) is true for a grown pet too, so the one offered to lure was the cat itself.
- What the player sees: "Lure <the cat>" on a cat in its own bag, which does nothing useful.
- Fix: the order is offered only when somebody else passes both EA's list test (child or older, household of the bag's owner) and EA's own lure test (same household as the cat), on the lot. Any entry that could work stays; a visiting cat gets none (the lure order wants the cat and the Sim in one household).
- Counters: 116800 would (switch off: offered), 116801 fixed (switch on: not offered), 116802 errors.
- Default: on.
- Downsides: the cat can no longer be offered to lure itself, which did nothing useful.

## Test

Repros `guardasleep-force`, `borrowhorse-force`, `lureempty-force`, `guardhouseroute-force`; queue `force-petorders-1223` (jobs `force-guardasleep`, `force-borrowhorse`, `force-lureempty`, `force-guardhouseroute`); agent commands `guardasleep_force`, `borrowhorse_force`, `lureempty_force`, `guardhouseroute_force` (op `setup {case}`, `trigger`, `state`, `read`, `undo`). The result line ends in `verdict: BROKEN|FIXED|CONTROL|NOBUG`, errors 0; the counters are read from `PetOrdersCheck result` (four lines, one per switch).

- guardasleep: `asleep` (off BROKEN: both cats listed; on FIXED: only the cat that is awake) and `awake` (CONTROL, both listed, counters 0).
- borrowhorse: `pregnant` (off BROKEN: the order is offered on a pregnant mare; on FIXED: not offered, no borrow begun, 116789 up) and `control` (not pregnant, CONTROL: offered, counters 0). The rider is the selected Sim, who must be human and have no borrowed horse.
- lureempty: `nobody` (cat in the bag, nobody of the family at home; off BROKEN: 2 of 2 lure orders offered; on FIXED: 0 of 2) and `someone` (one family member at home, CONTROL, 2 of 2).
- guardhouseroute: `broken` (off BROKEN: not guarding after 5 sim-minutes; on FIXED: still guarding), `free` (CONTROL, no failed walk) and `cancel` (on, a click on the queue on screen, order ends, FIXED).
- A line with "setup:" is no verdict.

## Limits

- Not tested in game. Nothing of this has run.
- **The failed walk of `guardhouseroute` is forced by the test**: it ends EA's walk to the door as a failed route while the dog is on its way (the route-failed reason, with a second reason that is taken away at once). It shows what EA's order does after a failed walk, not how often one happens in a normal game. Setting the mark after the walk cannot work: EA clears it after a good walk, and our hook looks only when the walk failed.
- **The swimmer part of `borrowhorse` (116786-116788) has no repro**: the test has no swimming family member.
- In the tests the state is made by the test: the cat counts as asleep only through the state EA's sleep orders set, for the length of one call (it does not lie down); the mare is pregnant by EA's own means for the length of one call. `guardasleep`, `borrowhorse` and `lureempty` ask EA's own list or test; the menu on screen is not clicked. `guardhouseroute` cancel uses EA's own call for the click on the queue on screen, with the dog as the selected Sim.
- The kitty bag is bought from the catalogue; if it has none, it is made by its key (the only kitty bag product of the Pets package). Not yet proven in game. If both fail, the setup says so and the job fails at once.
- Our own numbers (EA gives none): guarding is looked at after 5 sim-minutes (EA guards 60 or more); the test dog starts at the corner farthest from the door. The tests need a free furnished house with a door, a community lot (lureempty) and Pets installed.
- Other mods: nobody else hooks these methods in the open branches we hold (grep, branch copies not fetched again first); no simler90 row for them. The only hit near by is `GuardObject.IsBeingGuarded`, another method.
- Siblings read, no same fault found as far as read: bathe pet, feed pet (both handle an empty list), hitching post, pet bowl, pet bed (its snuggle picker uses the same sleep test, not changed), the youth potion. Not read: horseshoe court, phone, pet food. Not judged one by one, none added: many other orders drop the result of a route before their loop; for most, stopping when the walk fails may be intended.

Game run of 2026-12-24. `borrowhorse-force` stopped with an error in EA's start of a pregnancy (`ApplyInitialMutationFactors`): the test had taken the father's body away, and EA asks
his moodlets. A fault of the test; the father keeps his body now. `lureempty-force`: the arm without the fix was BROKEN as expected, then the second cat did not get into the bag within 60
sim minutes (why is not known). The test now gives the cat EA's posture in the bag only for the call that asks for the two orders (SIMULATED), and first asks EA's own test that it allows them.
