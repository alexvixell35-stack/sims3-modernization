namespace Ts3Fixes
{
    // Game-independent rule of FryerFritter.cs (docs/2169). Self-check: tools/selftest/fryerfritter.
    public static class FryerFritterCore
    {
        // EA's DeepFryerVegas.OnFritterGotIceCream runs on every deep fryer in the world for one fritter (it has no
        // `e.TargetObject == this` test, unlike OnDeepFry and every IceCreamMaker handler). The fritter's plate is the one the
        // cook carries to the ice cream maker; MakeDeepFriedIceCreamFritter puts the cook on that plate's use list. It is the
        // fryer's own mFoodContainer only on the fryer that cooked it.
        //   cookKnown:  the event names a Sim (else EA runs as is)
        //   ownPlate:   this fryer has a plate (mFoodContainer); EA casts it to ServingContainer and throws when it is null
        //   cookOnIt:   the cook is on that plate's use list
        // True: EA's body runs on this fryer. False: this fryer is left alone.
        public static bool RunOnThisFryer(bool cookKnown, bool ownPlate, bool cookOnIt)
        {
            return !cookKnown || (ownPlate && cookOnIt);
        }
    }
}
