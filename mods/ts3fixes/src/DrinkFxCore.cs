namespace Ts3Fixes
{
    // drinkfxkeep (DrinkFx.cs, docs/933): the game-independent rules, checked offline by tools/selftest/drinkfx.
    public static class DrinkFxCore
    {
        // Is this glass's drink effect one the fix keeps? Only a mixed drink's own effect (Bars "VisualEffect":
        // ep3DrinkElectric*, ep3DrinkSteam*) that EA makes at the pour (Glass.OnPoured). A flaming drink's data effect is
        // its fire, made by SetOnFire as a one-shot flourish (EA design), and is never touched.
        public static bool Keepable(bool isDataDrink, bool isFlaming) { return isDataDrink && !isFlaming; }

        // At the pour (after EA's OnPoured): swap EA's one-shot (auto-destroy) handle for one the glass owns.
        public static bool Own(bool on, bool keepable, bool hasHandle) { return on && keepable && hasHandle; }

        // At the pick-up (Glass.PushDrinkAsContinuation, right after CarrySystem.PickUp): start a fresh owned effect when
        // the one EA made no longer runs, so it stays on the drink in the Sim's hand. Only where EA made one (hasHandle),
        // never for an empty glass.
        public static bool Restart(bool on, bool keepable, bool hasHandle, bool started, bool empty)
        {
            return on && keepable && hasHandle && !started && !empty;
        }

        // After a sip: stop the kept effect once the drink is finished (EA then puts the empty glass away or destroys it).
        public static bool StopAtEnd(bool on, bool keepable, bool hasHandle, bool empty) { return on && keepable && hasHandle && empty; }
    }
}
