using System;
using Sims3.Gameplay.EventSystem;

namespace Ts3Fixes
{
    // Shared by the fixes that register a saved event listener again after a world load (docs/571 section 8 shape).
    //
    // [verified, decompiled EventTracker / EventListener] EventTracker.PreWorldStartup builds an empty tracker for every
    // world load, while EventListener objects are saved as fields of their owners. A saved listener is alive after a load
    // only if load-time code hands it to EventTracker.AddListener again. EA does that itself where it remembered to
    // (Punishment.OnStartup for mSimsChangedLotsListener, Opportunity.ReAddListeners, BurglarSituation.PostLoad) and
    // tests ContainsListener where a null test is not enough (OccultImaginaryFriend.SetupSimHandlers).
    // The rule is permazombiemoon's (PzRearm, SupernaturalLogic.cs): an owner the load kept, whose listener this
    // session's tracker does not hold, gets it registered. LrNeedsReadd adds the two guards a saved object needs: there is
    // one, and it has not completed (EventListener.IsCompleted).
    public static partial class Fixes
    {
        internal const int kLrNone = 0, kLrReadded = 1, kLrWould = 2;

        // Pure (also used by the checks).
        internal static bool LrNeedsReadd(bool hasSaved, bool completed, bool registered)
        {
            return PzRearm(true, hasSaved && !completed, true, registered);
        }

        // Is the saved listener object dead (not registered in this session's tracker)? Read-only.
        static bool LrStale(EventListener saved)
        {
            return saved != null && EventTracker.Instance != null && LrNeedsReadd(true, saved.IsCompleted, EventTracker.ContainsListener(saved));
        }

        // Registers the saved listener object again with EA's own EventTracker.AddListener(EventListener), the call EA's
        // load code uses. kLrReadded: registered (on); kLrWould: it is dead and stays dead (off); kLrNone: nothing to do.
        static int LrReadd(EventListener saved, bool on)
        {
            if (!LrStale(saved)) return kLrNone;
            if (!on) return kLrWould;
            EventTracker.AddListener(saved);
            return kLrReadded;
        }
    }
}
