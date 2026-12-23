using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Room for the objects and Sims of a forced repro. The same file on every branch that needs it: change it on all of them or on none.
    // EA's own search (World.FindGoodLocation) starts at one point; beside a Sim in a furnished room it finds nothing for a piano or a court.
    public static partial class Handlers
    {
        const int kFrspTries = 40;  // our number: starting points tried on one lot
        static readonly List<KeyValuePair<Sim, Vector3>> sFrspFrom = new List<KeyValuePair<Sim, Vector3>>();  // whom a test moved, and from where
        static readonly List<KeyValuePair<Sim, Lot>> sFrspGreeted = new List<KeyValuePair<Sim, Lot>>();

        // Puts o near a point when EA finds room there, on that lot, and outside when that is asked for.
        static bool FrspTry(GameObject o, Vector3 at, Lot lot, bool outside)
        {
            World.FindGoodLocationParams f = new World.FindGoodLocationParams(at);
            f.BooleanConstraints |= FindGoodLocationBooleans.AllowOnSlopes;
            Vector3 pos, fwd;
            if (!GlobalFunctions.FindGoodLocation(o, f, out pos, out fwd) || LotManager.GetLotAtPoint(pos) != lot || outside && !World.IsPositionOutside(pos)) return false;
            o.SetPosition(pos);
            o.SetForward(fwd);
            return true;
        }

        static bool FrspOnLot(GameObject o, Lot lot, bool outside)
        {
            if (lot == null || lot.IsWorldLot) return false;
            if (FrspTry(o, lot.EntryPoint(), lot, outside)) return true;
            for (int i = 0; i < kFrspTries; i++) if (FrspTry(o, lot.GetRandomPosition(!outside, true), lot, outside)) return true;
            return false;
        }

        // Near the point, else anywhere on its lot, else on the played household's lot, else on a community lot. Returns the lot it stands on:
        // whoever is to use the object has to be brought there with FrspStand.
        static Lot FrspPlace(GameObject o, Vector3 near, bool outside)
        {
            Lot lot = LotManager.GetLotAtPoint(near), home = Household.ActiveHousehold == null ? null : Household.ActiveHousehold.LotHome;
            if (lot != null && !lot.IsWorldLot && FrspTry(o, near, lot, outside)) return lot;
            if (FrspOnLot(o, lot, outside)) return lot;
            if (home != lot && FrspOnLot(o, home, outside)) return home;
            int n = 0;
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l == lot || l.IsWorldLot || !l.IsCommunityLot) continue;
                if (FrspOnLot(o, l, outside)) return l;
                if (++n == 5) break;  // our number
            }
            throw new McpException("setup: no room for the " + o.GetType().Name + " (" + kFrspTries + " places on each of " + (n + 2) + " lots tried)");
        }

        // Brings a Sim to a point, welcome on that lot, with his orders cancelled. FrspBack undoes it.
        static void FrspStand(Sim s, Vector3 near)
        {
            Lot lot = LotManager.GetLotAtPoint(near);
            s.InteractionQueue.CancelAllInteractions();
            sFrspFrom.Add(new KeyValuePair<Sim, Vector3>(s, s.Position));
            if (lot != null && !lot.IsWorldLot && !lot.IsCommunityLot && !s.IsGreetedOnLot(lot))
            {
                sFrspGreeted.Add(new KeyValuePair<Sim, Lot>(s, lot));
                s.GreetSimOnLot(lot);
            }
            if (lot == null || !FrspTry(s, near, lot, false)) throw new McpException("setup: no room for a test Sim at the place of the test");
        }

        static void FrspBack()
        {
            for (int k = sFrspFrom.Count - 1; k >= 0; k--)
            {
                Sim s = sFrspFrom[k].Key;
                if (s == null || s.HasBeenDestroyed) continue;
                s.InteractionQueue.CancelAllInteractions();
                s.SetPosition(sFrspFrom[k].Value);
            }
            foreach (KeyValuePair<Sim, Lot> p in sFrspGreeted) if (p.Key != null && !p.Key.HasBeenDestroyed) p.Key.RemoveSimGreetedOnLot(p.Value);
            sFrspFrom.Clear();
            sFrspGreeted.Clear();
        }

        // Why EA did not take an order: the answer of its own test, and where both stand.
        static string FrspWhy(InteractionInstance i, Sim s)
        {
            InteractionInstanceParameters ps = i.GetInteractionParameters();
            GreyedOutTooltipCallback tip = null;
            GameObject o = i.Target as GameObject;
            string why = i.InteractionDefinition.Test(ref ps, ref tip).ToString();
            return " (EA's test: " + why + (tip == null ? "" : ", " + tip()) + "; same lot " + (o != null && o.LotCurrent == s.LotCurrent) + ", object in use " + (o != null && o.InUse) + ", room " + (o == null ? -1 : o.RoomId)
                + ", Sim's room " + s.RoomId + ", orders " + s.InteractionQueue.Count + ")";
        }
    }
}
