using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // docs/2320 triphouse: with NRaas Traveler, a move of the whole travelling family into another household during a trip or a university term ends the trip for the game.
    //   At the last removal Traveler notes the active household as the one that travels, but the Sim that is played has none at that moment (NRaas MasterController, Add Sim): it notes nothing.
    //   No day is counted any more, the world turns into an ordinary home town and nobody can go home.
    // Here the household that takes the played traveller in becomes the travelling one. A save that is stuck already cannot be helped: Traveler drops the trip at its load. EA without Traveler keeps the old household: nothing to do.
    public static partial class Fixes
    {
        static void ApplyTripHouse()
        {
            Patch(typeof(Household), "Add", new Type[] { typeof(SimDescription) }, typeof(TripHouseHook), "AddHook", "AddOrig");
        }

        static bool TripHouseLost() { return GameStates.IsOnVacation && GameStates.TravelHousehold == null && !GameStates.IsTravelling && ShortcutOn("triphouse"); }

        static void TripHouseSet(Household h, SimDescription traveller)
        {
            object trip = typeof(GameStates).GetField("sTravelData", kInstAll | BindingFlags.Static).GetValue(null);   // a private class of EA
            Type t = trip.GetType();
            List<ulong> ids = (List<ulong>)t.GetField("mTravelerIds", kInstAll).GetValue(trip);
            if (ids == null || !ids.Contains(traveller.SimDescriptionId) || h.IsSpecialHousehold) return;
            t.GetField("mTravelHouse", kInstAll).SetValue(trip, h);
            Assembly traveler = GameAssembly("NRaasTraveler");
            if (traveler != null)
            {
                Type w = traveler.GetType("NRaas.TravelerSpace.States.InWorldStateEx");
                if (w != null) w.GetMethod("LinkToTravelHousehold").Invoke(null, null);   // Traveler follows the next change of this household
            }
            DiagLine("triphouse: the trip goes on with household " + h.Name);
        }

        public class TripHouseHook
        {
            public void AddHook(SimDescription simDescription)
            {
                AddOrig(simDescription);
                if (simDescription == null || simDescription.CreatedSim == null || simDescription.CreatedSim != Sim.ActiveActor || !TripHouseLost()) return;
                try { TripHouseSet((Household)(object)this, simDescription); }
                catch (Exception x) { DiagLine("triphouse: " + x.GetType().Name + " " + x.Message); }
            }

            public void AddOrig(SimDescription simDescription) { }   // receives EA's body
        }
    }
}
