using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // townstory_save (repro townstory-move-save, docs/12455): {op: "plant"} lets EA's story move a stand-in parent with a small
    // child, a dog and a cat into the partner's house, {op: "settled"} looks again a little later, {op: "check"} compares after a save and a load, {op: "undo"} removes them.
    // EA empties the old lot at once but only queues the household for removal (ScriptObject.Destroy), so "plant" reports the old
    // house without judging it; "settled" and "check" judge it.
    // What to expect travels in the save, in the played household's bio, so it only runs on a save that is not kept.
    public static partial class Handlers
    {
        const string kTssMark = "TownStoryMove";
        const int kTssIds = 5;  // parent, partner, child, dog, cat
        static SimDescription sTssPlanted;  // the parent as he was before the load: only compared, never used
        static string sTssBio;

        // mark, new house, its lot, old house, old lot, Sims in two households before, the five Sims. Null = nobody planted here.
        static ulong[] TssNote(Household home)
        {
            string[] p = (home == null ? "" : home.BioTextUnlocalized ?? "").Split(';');
            if (p.Length != 6 + kTssIds || p[0] != kTssMark) return null;
            ulong[] n = new ulong[5 + kTssIds];
            for (int i = 0; i < n.Length; i++) n[i] = ulong.Parse(p[i + 1]);
            return n;
        }

        // How often each Sim is listed in the town's households.
        static Dictionary<ulong, int> TssCount(out int doubles)
        {
            Dictionary<ulong, int> seen = new Dictionary<ulong, int>();
            doubles = 0;
            foreach (Household h in Household.sHouseholdList)
                foreach (SimDescription d in h.AllSimDescriptions)
                {
                    int k;
                    seen.TryGetValue(d.SimDescriptionId, out k);
                    seen[d.SimDescriptionId] = k + 1;
                    if (k == 1) doubles++;
                }
            return seen;
        }

        static SimDescription TssFind(ulong id)
        {
            foreach (Household h in Household.sHouseholdList)
                foreach (SimDescription d in h.AllSimDescriptions) if (d.SimDescriptionId == id) return d;
            return null;
        }

        static bool TssLikes(SimDescription a, SimDescription b)
        {
            Relationship r = Relationship.Get(a, b, false);
            return r != null && r.LTR.Liking > 30f;
        }

        static bool TssChildOf(SimDescription kid, SimDescription parent)
        {
            if (kid.Genealogy != null) foreach (Genealogy g in kid.Genealogy.Parents) if (g != null && g.SimDescription == parent) return true;
            return false;
        }

        // Two free houses, for the old and the new home.
        static List<Lot> TssLots()
        {
            List<Lot> free = new List<Lot>();
            foreach (Lot l in LotManager.AllLots)
            {
                if (l == null || l.IsWorldLot || l.LotType != LotType.Residential || l.IsApartmentLot || l.IsHouseboatLot() || l.Household != null || !l.CanSupportPopulation(2)) continue;
                free.Add(l);
                if (free.Count == 2) return free;
            }
            throw new McpException("setup: the town has no two free houses");
        }

        static string TssState(ulong[] n, bool judgeOld, out bool ok)
        {
            ok = false;
            int doubles, found = 0, twice = 0;
            Dictionary<ulong, int> seen = TssCount(out doubles);
            SimDescription[] f = new SimDescription[kTssIds];
            for (int i = 0; i < kTssIds; i++)
            {
                int k;
                if (seen.TryGetValue(n[5 + i], out k)) found++;
                if (k > 1) twice++;
                f[i] = TssFind(n[5 + i]);
            }
            if (found < kTssIds) return "test Sims found " + found + " of " + kTssIds;
            Household to = Household.Find(n[0]);
            Lot lot = to == null ? null : to.LotHome, old = LotManager.GetLot(n[3]);
            bool together = to != null && to.AllSimDescriptions.Count == kTssIds, home = lot != null && lot.LotId == n[1] && lot.Household == to;
            foreach (SimDescription d in f) { together &= d.Household == to; home &= d.LotHome == lot; }
            Household left = Household.Find(n[2]);
            bool free = old != null && old.Household == null, closed = left == null && free;
            bool couple = f[0].Partner == f[1] && f[1].Partner == f[0], child = TssChildOf(f[2], f[0]) && TssChildOf(f[2], f[1]);
            bool ties = TssLikes(f[0], f[2]) && TssLikes(f[0], f[3]) && TssLikes(f[2], f[4]);
            ok = together && home && (closed || !judgeOld) && couple && child && ties && twice == 0 && (ulong)doubles <= n[4];
            return "all five together " + together + ", in the new home " + home + ", old house empty " + closed + " (lot free " + free + ", old household " + (left == null ? "gone" : "listed with " + left.AllSimDescriptions.Count) + "), still a couple " + couple + ", child of both " + child
                + ", still like each other " + ties + ", test Sims in two households " + twice + ", in town " + doubles + " (before " + n[4] + ")";
        }

        static string TssPlant(Household played, out bool ok)
        {
            if (!TsfOn("petsmovealong") || !TsfOn("childrenmovealong")) throw new McpException("setup: petsmovealong or childrenmovealong is off");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120120) throw new McpException("setup: ts3fixes counters missing or too short");
            bool planted = false;
            try
            {
                int before;
                TssCount(out before);
                List<Lot> lots = TssLots();
                Household old = TsfHouse(), to = TsfHouse();
                SimDescription mom = TsfMake(old, CASAgeGenderFlags.Adult, false, null, null), dad = TsfMake(to, CASAgeGenderFlags.Adult, true, null, null);
                SimDescription kid = TsfMake(old, CASAgeGenderFlags.Child, true, dad, mom), dog = TsfPet(old, CASAgeGenderFlags.Dog), cat = TsfPet(old, CASAgeGenderFlags.Cat);
                SimDescription[] f = { mom, dad, kid, dog, cat };
                TsfTie(mom, dad, LongTermRelationshipTypes.Partner);
                Relationship.Get(mom, kid, true).LTR.SetLiking(80f);
                Relationship.Get(mom, dog, true).LTR.SetLiking(80f);
                Relationship.Get(kid, cat, true).LTR.SetLiking(80f);
                lots[0].MoveIn(old);
                lots[1].MoveIn(to);
                string note = kTssMark + ";" + to.HouseholdId + ";" + lots[1].LotId + ";" + old.HouseholdId + ";" + lots[0].LotId + ";" + before;
                foreach (SimDescription d in f) note += ";" + d.SimDescriptionId;
                int pets = c[120102], kids = c[120105], bad = c[120103] + c[120106] + c[120116];
                bool ran = TsfMove(mom);
                pets = c[120102] - pets; kids = c[120105] - kids; bad = c[120103] + c[120106] + c[120116] - bad;
                string bio = played.BioTextUnlocalized;
                played.BioText = note;
                sTssBio = bio; sTssPlanted = mom;
                string text = TssState(TssNote(played), false, out ok);
                ok &= ran && pets == 1 && kids == 1 && bad == 0;
                sTsfSims.Clear();  // they stay for the save; undo finds them by the note
                planted = true;
                return "moved " + ran + ", with pets " + pets + ", with children " + kids + ", errors " + bad + "; " + text;
            }
            finally { if (!planted) TsfUndo(); }
        }

        static object TownStorySave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check"), text;
            Household home = Household.ActiveHousehold;
            ulong[] n = TssNote(home);
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo")
            {
                if (n != null)
                {
                    for (int i = 0; i < kTssIds; i++) { SimDescription d = TssFind(n[5 + i]); if (d != null && !sTsfSims.Contains(d)) sTsfSims.Add(d); }
                    home.BioText = sTssBio ?? "";
                }
                TsfUndo();
                sTssPlanted = null; sTssBio = null;
                res["undone"] = true;
                return res;
            }
            if (home == null) throw new McpException("setup: no family is played");
            bool ok;
            if (op == "plant")
            {
                if (n != null) throw new McpException("setup: a family is already planted, op undo first");
                text = TssPlant(home, out ok);
            }
            else if (op == "check")
            {
                if (n == null) throw new McpException("setup: no planted family in this save");
                if (sTssPlanted != null && TssFind(n[5]) == sTssPlanted) throw new McpException("setup: the save was not loaded");  // a load makes new objects
                text = TssState(n, true, out ok);
            }
            else if (op == "settled")
            {
                if (n == null) throw new McpException("setup: no planted family in this town");
                text = TssState(n, true, out ok);
            }
            else throw new McpException("townstory_save op plant|settled|check|undo");
            res["line"] = "townstory save (" + op + "): " + text + "; verdict: " + (ok ? "OK" : "WRONG");
            return res;
        }
    }
}
