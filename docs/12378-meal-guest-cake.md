# 12378: Restaurant guests, the invisible birthday cake, the film of a cinema group

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/MealGuest.cs`, `mods/ts3fixes/src/CakeDummy.cs`, `mods/ts3fixes/src/CinemaFilm.cs`, repro steps `mods/ts3agent/src/plugin/Handlers/ForceMealGuestHandlers.cs`. No tuning value changes, no numbers of our own that touch play. Counters are would / fixed / errors. All switches are ON by default.

## `mealguestcancel` (118861-118863)

- **Player sees:** the family eats out. The host can be called off for the first part of the meal, everybody else never. If the host is called off, somebody still outside walks in, turns round and comes out.
- **Cause:** `RestaurantInteraction.BeforeEnteringRabbitHole` pushes the guests' orders as not cancellable. EA's own alarm at 75 % of the meal (`DisallowCancel`) would lock them only then; cinema and stadium push the same kind of order open.
- **Fix:** the guest's order starts open (`EatInRestaurantWith.Init`); EA's alarm locks it as before. When a meal or a round of drinks is over, guests who are not inside yet are called off.
- **At the door:** EA looks at a call-off while the guest is on his way and again once he is inside, not in between. A guest called off in his last steps at the door still goes in and comes out again, as with any call-off there.
- **Test:** three loads on 2026-12-24 gave no FIXED, each through the test. A guest out of the player's sight gets to the restaurant within seconds, and EA's lock looks only at orders that run already, which a new order does not. In the third load the host was never called off. `mealguestcancel-force` now does it in one command: EA's step at the door, then at once EA's end of the first host's meal, before anybody has moved (SIMULATED). EA's lock is asked later, when the second guest's order runs. Not run in game yet.
- **Not covered:** for drinks, EA's alarm uses the length of a meal, which is longer than the drinks, so the lock never comes (true for the host too). A host reset during drinks does not send back guests outside.
- **Beside #1977:** that one hooks `Cleanup` of the guest's order. No method is hooked twice.

## `cakedummy` (118864-118866, removed at load 118867, freed 118868)

- **Player sees:** a Sim is reset while celebrating at a cake on a table. An invisible second cake stays there for good, is saved and gets old. The real cake can stay reserved, so nobody can celebrate or take a slice.
- **Cause:** `Cake.CelebrateBirthday.Run` holds the stand-in in a local variable and destroys it only after the candles. The wedding cake keeps it in a field and destroys it in `Cleanup`.
- **Fix:** when the order ends without an age-up, the stand-in at that cake goes. A cake neither served nor burnt is free again, without candles. The same for a baby or toddler somebody carries to the cake (no stand-in there).
- **At load:** stand-ins in older saves are removed. All of this must hold: exactly EA's birthday cake class, the script's own marks for model, footprint and dark lot all set, not in an inventory, not in a slot or a hand, never served, all slices there, reserved for nobody, no birthday running at the same place. A cake in an inventory is hidden by the engine only and lacks the marks. In EA's code nothing but this order hides a birthday cake that way.
- **Beside #1724:** both hook the two `Cleanup` methods; the hooks chain. #1724 acts on orders that never ran, this one on orders that did.

## `cinemafilm` (118869-118871)

- **Player sees:** two groups go to the cinema for different films. A guest of the first who is still outside when the second goes in gets the moodlet of the wrong film. Rare.
- **Cause:** the leader writes his film into the one definition all guests share.
- **Fix:** each guest's order gets its own definition with his leader's film.

## Not built

- **Sauna, "Steam Veggies":** the plate is known only to a local variable and carries no mark of its own (only its food is transparent), so `Cleanup` cannot tell it from another plate. It would need a second hook on the making of the food.
- **Dive well, "Extinguish Self":** the script side of a Sim's reset never clears the hidden mark; whether the engine does it in `ObjectResetParentVisibilityFlags` was not settled.
