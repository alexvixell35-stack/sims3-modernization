using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §217.5 (a) / §217.6 (kCloudedRecloudKeep, ON with clouding; native [Clouded] RecloudKeep=1): once the household is known
    // (§187 second pass), an NPC home / lot pinned only by keep kinds 1, 2, 4 (vehicles, urnstones, empty-port gangway) re-clouds live
    // with that keep set: the kept objects (and their parent / child links, KeepPlan) stay live in the lot vector, the rest pages out
    // as any §75 re-cloud; native marks the page row CL_KEEPS and its page-in twins the kept records (§56 gate 2). Session only: the
    // second pass never writes a list row. Household lots and lots with household, selected or unknown-scope Sims on or living there:
    // never (Fixes.HouseholdExempt / IsPlayerSim; [Experimental] HouseholdToo never lifts a destroy + recreate).
    public static partial class Fixes
    {
        static bool RkOn() { return Instantiator.kCloudedRecloudKeep && CbKeepOn() && Cb2On() && RecloudOn(); }
        static bool RkNativeOn() { try { return CloudedIc.RcKeep(0, 0, 0, 0, 0) == 1; } catch (Exception) { return false; } }

        // lot -> kinds the §187 pass fed; read by RcOutIter for that lot only, dropped at world reset
        static readonly Dictionary<ulong, string> sRcKeepWant = new Dictionary<ulong, string>();

        // a household, selected or unknown-scope Sim on the lot or living there (unknown counts as household)
        static bool RkExemptSimOn(Lot lot)
        {
            try
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed) continue;
                    if (s.LotCurrent != lot && s.LotHome != lot) continue;
                    if (HouseholdExempt(s) || IsPlayerSim(s) || s == Sim.ActiveActor) return true;
                }
                return false;
            }
            catch (Exception) { return true; }
        }

        static bool RkHouseholdLot(Lot lot, Household hh)
        {
            if (hh == null) return true;
            if (lot.Household == hh || hh.LotHome == lot) return true;
            foreach (Sims3.UI.IPropertyData p in hh.RealEstateManager.AllProperties) if (p.LotId == lot.LotId) return true;
            return CldHeld(lot, hh) != CloudedCore.kNo;   // unknown counts as held
        }

        // the keep set read now: kept vector ids (script objects of the plan + native-only effects slotted to them) and the kinds;
        // null = ok, else the refusal
        static string RkPlan(Lot lot, List<ulong> vector, out Dictionary<ulong, bool> kept, out string kinds)
        {
            kept = null; kinds = null;
            Household hh = Household.ActiveHousehold;
            bool wbKnown = sCbWbData >= 0 && !Sims3.SimIFace.Environment.HasEditInGameModeSwitch;
            List<ObjectGuid> cloud = hh == null ? null : CbKeepCloud(lot, wbKnown, CwtSpawnerQuiet(false), null);
            string k = cloud == null ? null : sCbKeepKinds;
            if (!CloudedCore.RecloudKeepGate(RkOn(), RkNativeOn(), hh != null, hh == null || RkHouseholdLot(lot, hh), RkExemptSimOn(lot), k))
                return "keep set refused (kinds " + (k ?? "-") + ", household / selected / unknown scope or switch)";
            Dictionary<ulong, bool> cl = new Dictionary<ulong, bool>();
            foreach (ObjectGuid o in cloud) cl[o.Value] = true;
            Dictionary<ulong, bool> keep = new Dictionary<ulong, bool>();
            foreach (GameObject g in lot.GetObjects<GameObject>())
            {
                if (g == null || g is Sim || cl.ContainsKey(g.ObjectId.Value)) continue;
                if (g.Inventory != null && g.Inventory.InventoryItems.Count > 0) return "kept " + g.GetType().Name + " holds an inventory (unknown scope)";
                keep[g.ObjectId.Value] = true;
            }
            Dictionary<ulong, bool> inVec = new Dictionary<ulong, bool>();
            foreach (ulong v in vector) inVec[v] = true;
            foreach (ulong v in keep.Keys) if (!inVec.ContainsKey(v)) return "kept object " + v.ToString("X16") + " not in the lot vector";
            foreach (ulong v in vector)
            {
                if (keep.ContainsKey(v) || Simulator.GetProxy(new ObjectGuid(v)) != null) continue;
                try { ObjectGuid p = Slots.GetParentId(new ObjectGuid(v)); if (p.IsValid && keep.ContainsKey(p.Value)) keep[v] = true; } catch (Exception) { }
            }
            if (keep.Count == 0 || keep.Count >= vector.Count) return "keep set empty or the whole lot";
            kept = keep; kinds = k;
            return null;
        }

        // native drop ids + kept count (ic 12); null = registered
        static string RkRegister(ulong id, List<ulong> drop, int keptN)
        {
            uint lo = Lo(id), hi = Hi(id);
            CloudedIc.RcKeep(1, lo, hi, 0, 0);
            foreach (ulong d in drop) if (CloudedIc.RcKeep(2, lo, hi, Lo(d), Hi(d)) <= 0) return "native keep ids refused";
            if (CloudedIc.RcKeep(4, lo, hi, (uint)keptN, 0) != keptN) return "native kept count refused";
            return CloudedIc.RcKeep(3, lo, hi, 0, 0) == drop.Count ? null : "native keep ids count differs";
        }

        static List<ulong> RkWith(List<ulong> v, Dictionary<ulong, bool> kept) { List<ulong> r = new List<ulong>(v); r.AddRange(kept.Keys); return r; }

        static int RkLive(ulong id, Dictionary<ulong, bool> kept)
        {
            int n = CloudedIc.LotCount(Lo(id), Hi(id)), live = 0;
            for (int i = 0; i < n; i++) if (kept.ContainsKey(CloudedIc.LotObject(Lo(id), Hi(id), i))) live++;
            return live;
        }
    }
}
