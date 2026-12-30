using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Fixes
{
    // cloudedleftovers (docs/2016 part 3, docs/1024). Rodney 2026-12-24: a lot whose objects have an unknown owner may page out; things
    // that belong to the household are returned to it; trash is deleted. Acts in the take-out's last owner test (OhRefusal), all or
    // nothing per lot, then refuses that attempt so the next one reads the lot again.
    public static partial class Fixes
    {
        static bool CoOn() { return ShortcutOn("cloudedleftovers"); }
        static readonly Dictionary<ulong, bool> sCoTold = new Dictionary<ulong, bool>();   // lots whose message was shown this session

        static bool CoQueued(Household ah, Lot lot)
        {
            foreach (Sim s in ah.Sims)
            {
                if (s == null || s.InteractionQueue == null) continue;
                foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                    if (i != null && i.Target != null && i.Target.LotCurrent == lot) return true;
            }
            return false;
        }

        static bool CoHolds(Lot lot, GameObject g)
        {
            List<GameObject> inside = new List<GameObject>();
            HmContents(g, inside);
            if (inside.Count > 0) return true;
            foreach (GameObject x in lot.GetObjects<GameObject>()) if (x != null && x.Parent == g) return true;
            return false;
        }

        // null = the take-out goes on (nothing done yet); else its refusal. write = the last test before the lot is written: act now
        static string CoResolve(Lot lot, Household ah, List<GameObject> held, string reason, bool write)
        {
            if (!CloudedLeftoversCore.LotOk(ah != null, ah != null && ah.LotHome == lot, ah != null && lot.Household == ah,
                ah != null && HhDeedHolds(ah, lot.LotId), lot == LotManager.ActiveLot, HmPlayerOn(lot, null), ah != null && CoQueued(ah, lot))) return reason;
            Inventory fam = ah.SharedFamilyInventory == null ? null : ah.SharedFamilyInventory.Inventory;
            int[] acts = new int[held.Count];
            for (int n = 0; n < held.Count; n++)
            {
                GameObject g = held[n];
                Lot o = g.GetOwnerLot();
                Urnstone u = g as Urnstone;
                PreparedFood food = g as PreparedFood;
                acts[n] = CloudedLeftoversCore.Act(u != null && CloudedCore.GraveHold(true, u.mOriginalHouseholdId, ah.HouseholdId),
                    o != null && o != lot && (o.Household == ah || HhDeedHolds(ah, o.LotId)),
                    g is TrashPile || (food != null && (food.IsSpoiled || !food.HasFoodLeft())),
                    g is Vehicle || g is Plant || u != null, g.ItemComp != null && fam != null,
                    g.ItemComp != null && g.ItemComp.InventoryParent != null, CoHolds(lot, g), g.InUse || g.Parent is Sim);
                if (acts[n] == CloudedLeftoversCore.kLeave) return reason;
            }
            if (!write) return null;
            string at = " lot=0x" + lot.LotId.ToString("X16");
            List<string> names = new List<string>();
            int returned = 0, deleted = 0;
            bool ok = false;
            try
            {
                ok = CloudedLeftoversCore.Run(acts,
                delegate(int n) { return fam.CanAdd(held[n]); },
                delegate(int n) { return fam.TryToAdd(held[n]); },
                delegate(int n)
                {
                    GameObject g = held[n];
                    if (!fam.Contains(g)) return false;
                    names.Add(g.GetLocalizedName());
                    ShortcutLog("cloudedleftovers: returned " + g.GetType().Name + " " + g.ObjectId.Value.ToString("X16") + at);
                    DiagLine("cloudedleftovers: returned " + g.GetType().Name + at);
                    return true;
                },
                delegate(int n)
                {
                    GameObject g = held[n];
                    string what = g.GetType().Name + " " + g.ObjectId.Value.ToString("X16");
                    g.Destroy();
                    ShortcutLog("cloudedleftovers: deleted " + what + at);
                    DiagLine("cloudedleftovers: deleted " + what + at);
                    return true;
                }, out returned, out deleted);
            }
            catch (Exception x) { DiagLine("cloudedleftovers: threw " + x.GetType().Name + at); }   // things may have moved: FAILED below
            DiagLine("cloudedleftovers: " + (ok ? "done" : "FAILED, the lot stays") + at + " returned=" + returned + " deleted=" + deleted + " of " + held.Count);
            if (names.Count > 0 && !sCoTold.ContainsKey(lot.LotId))
            {
                sCoTold[lot.LotId] = true;
                SgNotice("Sent back to your family inventory: " + string.Join(", ", names.ToArray()));
            }
            return ok ? "the household's things were sent home (retry)" : "a household thing could not be sent home, the lot stays";
        }
    }
}
