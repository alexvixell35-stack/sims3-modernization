using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // Forced repros of AptMove.cs (docs/12500). SIMULATED: stand-in households of test Sims on an empty house that counts as an
    // apartment for the length of one command. No household of the town moves, changes or is dissolved.
    //   {op: "trigger"} sets up, calls and undoes in one command; {op: "read"} the verdict line; {op: "undo"} what is left is removed.
    public static partial class Handlers
    {
        static void RegisterForceAptMove()
        {
            Dispatcher.Register("aptpushedout_force", ForceAptPushedOut);
            Dispatcher.Register("aptfamilywarn_force", ForceAptFamilyWarn);
        }

        static object ForceAptPushedOut(Args a) { RequireLive(); return AptqtRun(a, "aptpushedout", 120351, AptqtPushed); }
        static object ForceAptFamilyWarn(Args a) { RequireLive(); return AptqtRun(a, "aptfamilywarn", 120361, AptqtWarn); }

        const BindingFlags kAptqtAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Dictionary<string, string> sAptqtLines = new Dictionary<string, string>();
        static readonly List<SimDescription> sAptqtSims = new List<SimDescription>();
        static readonly List<Household> sAptqtHomes = new List<Household>();
        static readonly FieldInfo sAptqtLotHh = typeof(Lot).GetField("mHousehold", kAptqtAll), sAptqtLotType = typeof(Lot).GetField("mResidentialSubType", kAptqtAll),
            sAptqtHhLot = typeof(Household).GetField("mLotHome", kAptqtAll), sAptqtPool = typeof(RoommateManager).GetField("mLastHouseholdId", kAptqtAll);

        delegate string AptqtBody(Lot lot, out bool control, out bool good, out bool bad);

        static object AptqtRun(Args a, string name, int wouldAt, AptqtBody body)
        {
            string op = a.Str("op", "read"), line;
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { AptqtUndo(); res["undone"] = true; return res; }
            if (op == "read") { res["line"] = sAptqtLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            sAptqtLines.Remove(name);  // a trigger that throws leaves no old verdict
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 120370) throw new McpException("setup: ts3fixes counters missing or too short");
            if (sAptqtLotHh == null || sAptqtLotType == null || sAptqtHhLot == null || sAptqtPool == null) throw new McpException("setup: fields of EA not found");
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots)
                if (l.LotType == LotType.Residential && l.Household == null && l.ResidentialLotSubType == ResidentialLotSubType.kResidentialUndefined && !l.IsWorldLot) { lot = l; break; }
            if (lot == null) throw new McpException("setup: no free house or lot in town");
            int w0 = c[wouldAt], f0 = c[wouldAt + 1], e0 = c[wouldAt + 2];
            Dictionary<SimDescription, Household> town = AptqtTown();
            bool control, good, bad, on = (bool)AptqtFix("ShortcutOn").Invoke(null, new object[] { name });
            object type = sAptqtLotType.GetValue(lot), pool = sAptqtPool.GetValue(null);
            string text;
            try
            {
                sAptqtLotType.SetValue(lot, ResidentialLotSubType.kEP9_Apartment);
                text = body(lot, out control, out good, out bad);
            }
            finally
            {
                sAptqtLotType.SetValue(lot, type);
                sAptqtLotHh.SetValue(lot, null);
                sAptqtPool.SetValue(null, pool);
                AptqtUndo();
            }
            string changed = AptqtChanged(town, lot);
            bool same = changed.Length == 0;
            int would = c[wouldAt] - w0, done = c[wouldAt + 1] - f0, errors = c[wouldAt + 2] - e0;
            line = name + " force (switch " + (on ? "on" : "off") + "): control " + (control ? "ok" : "failed") + ", town as before " + same + changed + "; " + text
                + "; would " + would + ", fixed " + done + ", errors " + errors
                + "; verdict: " + (!control || !same || errors > 0 ? "BAD" : bad && done == 0 ? "BROKEN" : good && done > 0 ? "FIXED" : "NOBUG");
            sAptqtLines[name] = line;
            res["line"] = line;
            return res;
        }

        // Who lives in which household before the test.
        static Dictionary<SimDescription, Household> AptqtTown()
        {
            Dictionary<SimDescription, Household> all = new Dictionary<SimDescription, Household>();
            foreach (Household h in Household.sHouseholdList) if (h != null) foreach (SimDescription d in h.AllSimDescriptions) all[d] = h;
            return all;
        }

        // What the test left changed. A Sim the game itself makes meanwhile (a service, a townie) is none of the test's doing.
        static string AptqtChanged(Dictionary<SimDescription, Household> before, Lot lot)
        {
            int moved = 0, left = 0;
            foreach (KeyValuePair<SimDescription, Household> k in before) if (k.Key.IsValidDescription && k.Key.Household != k.Value) moved++;
            foreach (KeyValuePair<SimDescription, Household> k in AptqtTown()) if (k.Key.LastName == "Aptq") left++;
            if (moved == 0 && left == 0 && lot.Household == null) return "";
            return " (Sims of the town in another household " + moved + ", test Sims left " + left + ", test lot free " + (lot.Household == null) + ")";
        }

        static MethodInfo AptqtFix(string method)
        {
            MethodInfo m = AptqtFixes().GetMethod(method, kAptqtAll);
            if (m == null) throw new McpException("setup: Ts3Fixes.Fixes." + method + " not found");
            return m;
        }

        static Type AptqtFixes()
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                if (t != null) return t;
            }
            throw new McpException("setup: Ts3Fixes.Fixes not found");
        }

        static void AptqtUndo()
        {
            foreach (Household h in sAptqtHomes) sAptqtHhLot.SetValue(h, null);  // the lot was never really theirs
            foreach (SimDescription d in sAptqtSims)
            {
                ulong id = d.SimDescriptionId;
                if (!d.IsValidDescription) continue;
                // out of the household first: EA's Remove asks the body for its lot, and a destroyed body has none. The last one takes the household along.
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { if (d.CreatedSim != null) d.CreatedSim.Destroy(); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
                try { MiniSimDescription.RemoveMSD(id); } catch (Exception) { }
            }
            sAptqtSims.Clear();
            foreach (Household h in sAptqtHomes)
                try { if (Household.sHouseholdList.Contains(h)) h.Destroy(); } catch (Exception) { }
            sAptqtHomes.Clear();
        }

        static Household AptqtFamily(int sims)
        {
            Household h = Household.Create();
            h.Name = "Aptq";
            sAptqtHomes.Add(h);
            for (int i = 0; i < sims; i++)
            {
                SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
                s.Age = CASAgeGenderFlags.Adult; s.Gender = CASAgeGenderFlags.Female;
                s.GivenName = "Made" + sAptqtSims.Count; s.FamilyName = "Aptq";
                SimDescription d = s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
                if (d == null) throw new McpException("setup: the game made no Sim");
                sAptqtSims.Add(d);
                if (!d.IsValidDescription) throw new McpException("setup: the game disposed a test Sim");
                h.Add(d);
            }
            return h;
        }

        static int AptqtHomeless(List<SimDescription> sims)
        {
            int n = 0;
            foreach (SimDescription d in sims) if (d.Household == null) n++;
            return n;
        }

        // ---- aptpushedout: six residents; one Sim moves in (7, nobody has to go), then two (9, one has to go) ----

        static string AptqtPushed(Lot lot, out bool control, out bool good, out bool bad)
        {
            Household home = AptqtFamily(6), old = AptqtFamily(3);
            List<SimDescription> residents = new List<SimDescription>(home.SimDescriptions);
            List<Sim> first = new List<Sim>(), second = new List<Sim>();
            foreach (SimDescription d in new List<SimDescription>(old.SimDescriptions))
            {
                Sim sim = d.InstantiateOffScreen(null);
                if (sim == null) throw new McpException("setup: a mover has no body");
                (first.Count == 0 ? first : second).Add(sim);
            }
            sAptqtHhLot.SetValue(home, lot);
            sAptqtLotHh.SetValue(lot, home);
            home.AddSelectableSimsToApartmentHousehold(first, old, false, false);  // EA's method, as Apply calls it
            int after1 = home.SimDescriptions.Count, homeless1 = AptqtHomeless(residents);
            residents.Add(first[0].SimDescription);  // she lives here now and can be the one who goes
            sAptqtHhLot.SetValue(old, lot);  // a family with a home whose id EA still remembers: nobody may be put there
            sAptqtPool.SetValue(null, old.HouseholdId);
            home.AddSelectableSimsToApartmentHousehold(second, old, false, false);
            int left = AptqtHomeless(residents), pooled = 0;
            bool strange = false;
            foreach (SimDescription d in residents)
            {
                if (d.Household == null || d.Household == home) continue;
                pooled++;
                if (d.Household.LotHome != null || d.Household.IsActive || d.Household.IsSpecialHousehold) strange = true;
            }
            control = after1 == 7 && homeless1 == 0 && home.SimDescriptions.Count == 8 && second[0].Household == home && second[1].Household == home && !strange;
            good = left == 0 && pooled == 1;
            bad = left == 1 && pooled == 0;
            return "residents without a household " + left + ", in the townie pool " + pooled + "; apartment holds " + home.SimDescriptions.Count
                + "; one mover before that: holds " + after1 + ", pushed out " + homeless1 + "; put into a family with a home " + strange;
        }

        // ---- aptfamilywarn: our step after EA's "yes" in the move dialog, with the answer given by the test ----

        static string AptqtWarn(Lot lot, out bool control, out bool good, out bool bad)
        {
            Household mover = Household.ActiveHousehold, home = AptqtFamily(2);
            if (mover == null) throw new McpException("setup: no played household");
            MethodInfo allow = AptqtFix("AptqAllow");
            FieldInfo answer = AptqtFixes().GetField("sAptqAnswer", kAptqtAll), playedAt = AptqtFixes().GetField("sPlayed", kAptqtAll);
            Dictionary<ulong, bool> played = playedAt == null ? null : playedAt.GetValue(null) as Dictionary<ulong, bool>;
            if (answer == null || played == null) throw new McpException("setup: fields of ts3fixes not found");
            sAptqtHhLot.SetValue(home, lot);
            sAptqtLotHh.SetValue(lot, home);
            object[] whole = { mover, true, lot }, part = { mover, false, lot };
            ulong id = home.HouseholdId;
            try
            {
                answer.SetValue(null, 0);  // every question is answered with No: a move that goes on was not asked about
                bool npc = (bool)allow.Invoke(null, whole);
                played[id] = true;  // this session's list only, not the file
                bool some = (bool)allow.Invoke(null, part);
                sAptqtLotType.SetValue(lot, ResidentialLotSubType.kResidentialUndefined);
                bool house = (bool)allow.Invoke(null, whole);
                sAptqtLotType.SetValue(lot, ResidentialLotSubType.kEP9_Apartment);
                bool no = (bool)allow.Invoke(null, whole);
                answer.SetValue(null, 1);
                bool yes = (bool)allow.Invoke(null, whole);
                control = npc && some && house && yes && lot.Household == home && home.SimDescriptions.Count == 2;
                good = !no;
                bad = no;
                return "played family in the apartment, answer No: move goes on " + no + ", answer Yes: " + yes + "; not asked: family never played " + npc
                    + ", part of the family moves " + some + ", ordinary house " + house + "; members of the family " + home.SimDescriptions.Count;
            }
            finally { answer.SetValue(null, -1); played.Remove(id); }
        }
    }
}
