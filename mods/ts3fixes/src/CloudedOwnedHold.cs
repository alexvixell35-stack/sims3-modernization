using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cloudedownedhold (docs/2016, default on): an object whose EA owner lot (GameObject.GetOwnerLot, persisted, set at its first lot)
    // is another lot of the active household is a household thing, wherever it stands: a lot holding one is never re-clouded, and a
    // born lot holding one loads with the world. Before, RcObjectsRefusal had no owner test and the census counted such objects in
    // (CloudedCore.ForeignOwnedOut: household-owned = counted, strict), so a household guitar, tent or book left on a park went out
    // with the park: destroyed and made again. CldHeld held only household vehicles. Team rule: household Sims, selected Sims and
    // their things are never touched; unknown counts as household, so while the active household is unknown any household's object
    // standing off its own lot holds. It only narrows clouding (more lots stay in); nothing is saved.
    public static partial class Fixes
    {
        static bool OhOn() { return ShortcutOn("cloudedownedhold"); }

        // g stands on lot but belongs to another lot of the active household (or of any household while it is unknown)
        static bool OhHousehold(GameObject g, Lot lot)
        {
            Lot o = g.GetOwnerLot();
            if (o == null || o == lot || o.Household == null) return false;
            Household ah = Household.ActiveHousehold;
            return ah == null || o.Household == ah;
        }

        // test only (repro cloudedownedhold-check): reflect_call Ts3Fixes.Fixes.CloudedOwnedHoldCheck("probe"). Finds a loaded lot a
        // re-cloud would accept (RcPickOk) and a free object on it, gives the object the household home as owner lot, asks RcPickOk
        // again, then puts the owner lot back and asks once more. Nothing is re-clouded.
        public static string CloudedOwnedHoldCheck(string op)
        {
            if (op != "probe") return "ownedhold: unknown op " + op;
            Household ah = Household.ActiveHousehold;
            Lot home = ah != null ? ah.LotHome : null;
            if (home == null) return "ownedhold: REFUSED no active household home";
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot || lot == home || lot.Household != null || lot == LotManager.ActiveLot) continue;
                if (CbNotDone(lot.LotId)) continue;
                int d;
                string obj;
                if (!RcPickOk(lot, out d, out obj)) continue;
                GameObject pick = null;
                foreach (GameObject g in lot.GetObjects<GameObject>())
                    if (g != null && !(g is Sims3.Gameplay.Actors.Sim) && !g.HasBeenDestroyed && g.Parent == null && !g.InUse && g.Inventory == null
                        && g.LotCurrent == lot && g.GetOwnerLot() != home && Simulator.GetProxy(g.ObjectId) != null) { pick = g; break; }
                if (pick == null) continue;
                Lot was = pick.GetOwnerLot();
                string after;
                try
                {
                    pick.SetOwnerLot(home);
                    bool ok = RcPickOk(lot, out d, out obj);
                    after = ok ? "ok" : (obj ?? "lot-refused " + d);
                }
                finally { pick.SetOwnerLot(was); }
                int d2;
                string o2;
                bool back = RcPickOk(lot, out d2, out o2);
                return "ownedhold: on=" + (OhOn() ? 1 : 0) + " lot=0x" + lot.LotId.ToString("X16") + " obj=" + pick.GetType().Name + " before=ok after=" + after + " restored=" + (back ? "ok" : "refused");
            }
            return "ownedhold: REFUSED no cloudable lot with a free object";
        }
    }
}
