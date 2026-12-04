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
    }
}
