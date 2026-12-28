using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // householdhere (docs/2974, tuning kHouseholdHere, on): a Sim that picks a place to go scores every lot and rabbit hole, and each score asks "is a Sim
    // of the played household here or on the way here" (MetaAutonomyTuning.IsSomeActiveHouseholdSimAtTheVenue): about 110 places times the
    // members, 6.5 ms a second at ultra speed [measured: Icopolis]. EA keeps a table of the answers, for its own hourly pass only.
    // Fix: once per game tick, read where the members are and where they go; a place is then a compare with those lots. Same answer as EA's.
    public static partial class Fixes
    {
        static readonly int kSwHouseholdHere = SwSlot("householdhere");
        static readonly List<object> sHereAt = new List<object>(), sHereTo = new List<object>();
        static long sHereTick = -1;
        static Household sHereFor;

        static void ApplyHouseholdHere()
        {
            Patch(typeof(MetaAutonomyTuning), "IsSomeActiveHouseholdSimAtTheVenueInternal", new Type[] { typeof(IMetaObject) }, typeof(HouseholdHereHook), "HereHook", "HereOrig");
        }

        static bool HereHas(List<object> l, object lot)
        {
            for (int i = l.Count - 1; i >= 0; i--) if (l[i] == lot) return true;
            return false;
        }

        public static class HouseholdHereHook
        {
            public static bool HereHook(IMetaObject venue)
            {
                Lot lot = venue as Lot;
                RabbitHole hole = lot == null ? venue as RabbitHole : null;
                if ((lot == null && hole == null) || !SwOn(kSwHouseholdHere) || (sInWork && OnWorker())) return HereOrig(venue);
                Household h = Household.ActiveHousehold;
                if (h == null) return false;
                long now = SimClock.CurrentTicks;
                if (now != sHereTick || (object)h != (object)sHereFor)
                {
                    sHereTick = -1; sHereAt.Clear(); sHereTo.Clear();
                    foreach (Sim s in h.AllActors)
                    {
                        if (s == null) continue;
                        sHereAt.Add(s.LotCurrent);
                        if (s.CurrentInteraction == null) continue;
                        IGameObject t = s.CurrentInteraction.Target;
                        if (t == null) continue;
                        if (t is Lot) sHereTo.Add(t);
                        sHereTo.Add(t.LotCurrent);
                    }
                    sHereTick = now; sHereFor = h;
                }
                Lot at = venue.LotCurrent;      // the two tests of Lot.IsActorHereOrComingHere and RabbitHole.IsActorHereOrComingHere
                return HereHas(sHereAt, lot != null ? lot : at) || HereHas(sHereTo, at);
            }
            public static bool HereOrig(IMetaObject venue) { return false; } // receives IsSomeActiveHouseholdSimAtTheVenueInternal's original body
        }
    }
}
