using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/967: confirmed bugs from the 2026-12-04 sibling-rule hits (listener-field-overwrite, global-listener-instance),
    // all default off. Pure decisions in SibHitsCore.cs (offline: tools/selftest/sibhits).
    //
    // tvdisclisten / tvdisclistenhh [verified, decompiled TV.SetHomeMovieDataDisc / SetDataDiscDisposedListener /
    //   DataDiscDisposedDelegate]: picking a home movie stores a new kEventObjectDisposed listener on that disc in
    //   mDataDiscDisposed without removing the one already there (only RemoveHomeMovieDataDisc removes). After disc A then
    //   disc B, A's listener stays; when A is later deleted (sold, trashed), the handler only asks whether the TV has some
    //   movie, so it clears mHomeMovie (disc B), orphans B's listener (field nulled, listener still registered) and turns
    //   the TV off mid-movie. The same disc picked twice adds a second listener on it. Each listener also keeps the TV
    //   reachable after the TV is gone. Fix: before EA's SetDataDiscDisposedListener, the earlier listener is removed
    //   (EA's EventTracker.RemoveListener) and the field cleared; EA then adds the one it means to have.
    //   Scope by the TV's lot: other lots with tvdisclisten, the active lot / active household's lot / no lot with the hh
    //   switch. Counters [6420] earlier listeners removed, [6421] household TV skipped (hh off), [6422] errors.
    // fryertarget / fryertargethh [verified, decompiled Sims3.Store.Objects.DeepFryerVegas.OnStartup /
    //   OnFritterGotIceCream, IceCreamMaker MakeIceCreamFritterEventHandler, EventTracker.ProcessEvent]: every
    //   DeepFryerVegas registers a global listener for the "fritter got its ice cream" event (287454023). The ice cream maker
    //   sends it with the closest fryer as the event target, but OnFritterGotIceCream never reads the target (its other
    //   handlers do): every fryer in the world destroys the food in its container and makes a fritter, and a fryer with no
    //   container throws a NullReferenceException. EventTracker.ProcessEvent catches a throwing handler by removing its
    //   listener, so that fryer never gets a fritter again this session when it is the closest one. Fix: the handler of a
    //   fryer that is not the event's target returns Keep at once; the target fryer (or every fryer when the event has no
    //   target, EA's path) runs EA's handler. Scope by the fryer's lot or the cooking Sim: household with the hh switch.
    //   Counters [6423] other fryers skipped, [6424] household skipped (hh off), [6425] errors.
    // lineswitchaio (LineSwitch.cs, docs/967 §4): lineswitch's free-twin rule for AllInOneBathroom and SonicShower lines.
    //   Counter [6426] future-bath waits tracked.
    public static partial class Fixes
    {
        const int kShTvDropped = 6420, kShTvHhSkip = 6421, kShTvErr = 6422, kShFryerSkip = 6423, kShFryerHhSkip = 6424, kShFryerErr = 6425;
        internal const int kShAioWaits = 6426;

        static readonly FieldInfo sShTvL = typeof(TV).GetField("mDataDiscDisposed", kInstAll);
        static string sShLast = "";

        static void ApplySibHits()
        {
            string miss = sShTvL == null ? "TV.mDataDiscDisposed " : "";
            if (miss.Length > 0) AppliedLog().Add("sibhits (docs/967): not found, those parts not patched: " + miss.Trim());
            if (sShTvL != null) Patch(typeof(TV), "SetDataDiscDisposedListener", Type.EmptyTypes, typeof(ShTvHook), "SetHook", "SetOrig");
            Patch(typeof(DeepFryerVegas), "OnFritterGotIceCream", new Type[] { typeof(Event) }, typeof(ShFryerHook), "GotHook", "GotOrig");
        }

        // Household scope of an object: no lot, the active lot, the active household's lot, or no active household.
        static bool ShObjHousehold(GameObject o)
        {
            try
            {
                Lot l = o == null ? null : o.LotCurrent;
                if (l == null || Household.ActiveHousehold == null || l == LotManager.ActiveLot) return true;
                return l.Household != null && l.Household == Household.ActiveHousehold;
            }
            catch (Exception) { return true; }
        }

        public class ShTvHook
        {
            public void SetHook()
            {
                try
                {
                    EventListener old = sShTvL.GetValue(this) as EventListener;
                    if (old != null)
                    {
                        bool hh = ShObjHousehold((GameObject)(object)this);
                        if (SibHitsCore.TvDropOld(ShortcutOn("tvdisclisten"), ShortcutOn("tvdisclistenhh"), hh, true))
                        {
                            EventTracker.RemoveListener(old);
                            sShTvL.SetValue(this, null);
                            PatchCounters()[kShTvDropped]++;
                            sShLast = "tv: earlier disc listener removed";
                        }
                        else if (hh && ShortcutOn("tvdisclisten")) PatchCounters()[kShTvHhSkip]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShTvErr]++; }
                SetOrig();
            }
            public void SetOrig() { } // receives TV.SetDataDiscDisposedListener
        }

        public class ShFryerHook
        {
            public ListenerAction GotHook(Event e)
            {
                try
                {
                    GameObject t = e == null ? null : e.TargetObject as GameObject;
                    bool other = t is DeepFryerVegas && !object.ReferenceEquals(t, this);
                    if (other)
                    {
                        bool hh = ShObjHousehold((GameObject)(object)this) || HouseholdExempt(e.Actor as Sim);
                        if (SibHitsCore.FryerSkip(ShortcutOn("fryertarget"), ShortcutOn("fryertargethh"), hh, true))
                        {
                            PatchCounters()[kShFryerSkip]++;
                            sShLast = "fryer: event for another fryer skipped";
                            return ListenerAction.Keep;
                        }
                        if (hh && ShortcutOn("fryertarget")) PatchCounters()[kShFryerHhSkip]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kShFryerErr]++; }
                return GotOrig(e);
            }
            public ListenerAction GotOrig(Event e) { return ListenerAction.Keep; } // receives DeepFryerVegas.OnFritterGotIceCream
        }
    }
}
