namespace Ts3Fixes
{
    // Pure decisions of SibHits.cs (docs/967), no game types, so tools/selftest/sibhits checks them offline.
    public static class SibHitsCore
    {
        // NPC scope with the base switch, household scope (household object, household or selected Sim, unknown) only with
        // the hh switch.
        public static bool Gate(bool on, bool onHh, bool household)
        {
            return household ? onHh : on;
        }

        // #916 review: these two sibling fixes repeat shipped ones that already cover every Sim with no exemption: tvdisclisten
        // repeats tvdisclistener (Batch589cLogic.cs, default on), fertilitybuff repeats buffstate (BuffSharedState.cs, default on,
        // owns the fertility buff). While the shipped switch is on the sibling stands down: false = leave it to the owner.
        public static bool Free(bool ownerOn) { return !ownerOn; }

        // tvdisclisten: SetDataDiscDisposedListener is about to store a new kEventObjectDisposed listener while the field
        // still holds the earlier one (another disc, or the same disc picked again): drop the earlier one first.
        public static bool TvDropOld(bool on, bool onHh, bool household, bool hasOld)
        {
            return hasOld && Gate(on, onHh, household);
        }

        // fryertarget: EA sends the "fritter got its ice cream" event with the closest fryer as its target, but every
        // DeepFryerVegas handles it. Skip a fryer only when the event names another fryer; with no target EA's path stays.
        public static bool FryerSkip(bool on, bool onHh, bool household, bool targetIsOtherFryer)
        {
            return targetIsOtherFryer && Gate(on, onHh, household);
        }

        // lineswitchaio: which switch decides a line of this kind. Kind codes: 0 the lineswitch kinds (toilet, sink,
        // shower, bath), 1 an all-in-one bathroom or a sonic shower (Into the Future; neither is a Toilet, Sink,
        // IShowerable or Bathtub, so lineswitch never saw their lines). Returns 0 = "lineswitch", 1 = "lineswitchaio".
        public const int kKindBath = 0, kKindFuture = 1;
        public static int SwitchFor(int kind)
        {
            return kind == kKindFuture ? 1 : 0;
        }

        // lineswitchaio: a future-bath line is tracked only with lineswitchaio on, so with it off the lineswitch counters
        // and decisions are exactly what they were.
        public static bool TrackFuture(bool isFutureKind, bool aioOn)
        {
            return isFutureKind && aioOn;
        }

        // weatherstonestuck (docs/967 §5): EA's stone leaves AfterSuccessfulSummon only through OnWeatherStarted (the
        // summoned weather starts) and then OnWeatherStopped. The summoned weather starts only as the weather manager's
        // pending forced weather; another forced request (weather machine, UFO, ...) overwrites it. At the stone's midnight
        // check it is stuck for good when it is after a successful summon, still holds its listener, and the summoned
        // weather is neither the current weather nor the pending forced one.
        public static bool WsStuck(bool afterSuccess, bool hasListener, bool currentIsSummoned, bool pendingIsSummoned)
        {
            return afterSuccess && hasListener && !currentIsSummoned && !pendingIsSummoned;
        }

        public static bool WsAct(bool on, bool onHh, bool household, bool stuck)
        {
            return stuck && Gate(on, onHh, household);
        }

        // fertilitybuff (docs/967 §6): EA's shared HighFertilityStore buff object holds one Sim, one "already had the trait"
        // flag for everybody and a listener for any baby in the world. Per Sim instead: the trait is granted (and the Sim
        // recorded) only when the Sim does not have it; it is removed only at that recorded Sim's own new offspring.
        public static bool FbGrant(bool hasTrait) { return !hasTrait; }
        public static bool FbRemove(bool recorded, bool hasTrait) { return recorded && hasTrait; }
    }
}
