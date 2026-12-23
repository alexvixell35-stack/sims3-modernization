using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI.Controller;

namespace Ts3Agent
{
    // Forced repros youngfamily-force, falsefarewell-force, homelesskin-force, babyfit-force (docs/12387). Each command:
    //   {op: "trigger"} builds what it needs and runs EA's own action; {op: "read"} the verdict line; {op: "undo"} test Sims gone.
    // youngfamily_save (repro youngfamily-save) plants a moved family, checks it after a save and a load, and removes it.
    // youngfamily and falsefarewell make test Sims named "Made Tfa"; run them on a save that is not kept.
    public static partial class Handlers
    {
        static void RegisterForceTownFamilies()
        {
            Dispatcher.Register("youngfamily_force", ForceYoungFamily);
            Dispatcher.Register("falsefarewell_force", ForceFalseFarewell);
            Dispatcher.Register("homelesskin_force", ForceHomelessKin);
            Dispatcher.Register("babyfit_force", ForceBabyFit);
            Dispatcher.Register("youngfamily_save", TfaSave);
        }

        static object ForceYoungFamily(Args a) { RequireLive(); return TfaRun(a, "youngfamily", 119171, 119174, TfaFamily); }
        static object ForceFalseFarewell(Args a) { RequireLive(); return TfaRun(a, "falsefarewell", 119181, 119184, TfaFarewell); }
        static object ForceHomelessKin(Args a) { RequireLive(); return TfaRun(a, "homelesskin", 119191, 119194, TfaHomeless); }
        static object ForceBabyFit(Args a) { RequireLive(); return TfaRun(a, "babyfit", 119201, 119204, TfaBaby); }

        const BindingFlags kTfaAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const int kTfaDraws = 60, kTfaBabies = 300;
        static readonly List<SimDescription> sTfaSims = new List<SimDescription>();
        static readonly Dictionary<string, string> sTfaLines = new Dictionary<string, string>();
        static double sTfaMean = double.NaN, sTfaSpread;  // babyfit: the off arm's mean score and its squared error

        // The text of a trigger: what happened, whether the control held, and the verdict.
        delegate string TfaBody(out bool control, out bool good, out bool bad);

        static object TfaRun(Args a, string name, int wouldAt, int errorsAt, TfaBody body)
        {
            string op = a.Str("op", "read"), line;
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo") { TfaUndo(); res["undone"] = true; return res; }
            if (op == "read") { res["line"] = sTfaLines.TryGetValue(name, out line) ? line : name + " force: setup: no trigger ran"; return res; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 119210) throw new McpException("setup: ts3fixes counters missing or too short");
            int w0 = c[wouldAt], f0 = c[wouldAt + 1], e0 = c[errorsAt];
            bool control, good, bad, on = (bool)TfaFix("ShortcutOn").Invoke(null, new object[] { name });
            string text;
            try { text = body(out control, out good, out bad); }
            finally { TfaUndo(); }
            int would = c[wouldAt] - w0, done = c[wouldAt + 1] - f0, errors = c[errorsAt] - e0;
            line = name + " force (switch " + (on ? "on" : "off") + "): " + text + "; control " + (control ? "ok" : "failed") + "; would " + would + ", fixed " + done + ", errors " + errors
                + "; verdict: " + (!control || errors > 0 ? "BAD" : bad && done == 0 ? "BROKEN" : good && done > 0 ? "FIXED" : "NOBUG");
            sTfaLines[name] = line;
            res["line"] = line;
            return res;
        }

        static MethodInfo TfaFix(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("Ts3Fixes.Fixes", false);
                MethodInfo m = t == null ? null : t.GetMethod(name, kTfaAll);
                if (m != null) return m;
            }
            throw new McpException("setup: Ts3Fixes.Fixes." + name + " not found (older ts3fixes package)");
        }

        static void TfaUndo()
        {
            foreach (SimDescription d in sTfaSims)
            {
                try { if (d.Household != null) d.Household.Remove(d); } catch (Exception) { }
                try { d.Dispose(); } catch (Exception) { }
            }
            sTfaSims.Clear();
        }

        static SimDescription TfaMake(Household h, CASAgeGenderFlags age, bool male, SimDescription dad, SimDescription mom)
        {
            SimUtils.SimCreationSpec s = new SimUtils.SimCreationSpec();
            s.Age = age; s.Gender = male ? CASAgeGenderFlags.Male : CASAgeGenderFlags.Female;
            s.GivenName = "Made" + sTfaSims.Count; s.FamilyName = "Tfa";
            SimDescription d = dad != null ? s.Instantiate(dad, mom) : s.Instantiate(GameUtils.GetCurrentWorld(), (uint)OutfitCategories.Everyday);
            if (d == null) throw new McpException("setup: the game made no Sim");
            sTfaSims.Add(d);
            h.Add(d);
            return d;
        }

        static Household TfaHouse() { Household h = Household.Create(); h.Name = "Tfa"; return h; }

        static StoryAction TfaAction(string key)
        {
            StoryAction a = StoryProgressionService.CreateAction(new StoryProgressionService.StoryActionCreationParams(key));
            if (a == null) throw new McpException("setup: this world has no story action " + key);
            return a;
        }

        // A split of this house with this leaver, tested and run the way StoryProgressionService does. False = not valid.
        static bool TfaSplit(Household house, SimDescription leaver)
        {
            StoryAction a = TfaAction("Split Household");
            SimUtils.HouseholdCreationSpec to = new SimUtils.HouseholdCreationSpec();
            to.HouseholdName = house.Name;
            Type t = a.GetType();
            t.GetField("mHouseholdId", kTfaAll).SetValue(a, house.HouseholdId);
            t.GetField("mSimToLeaveId", kTfaAll).SetValue(a, leaver.SimDescriptionId);
            t.GetField("mPrimaryHousehold", kTfaAll).SetValue(a, SimUtils.HouseholdCreationSpec.MakeFromHousehold(house));
            t.GetField("mSecondaryHousehold", kTfaAll).SetValue(a, to);
            if (!a.IsValid()) return false;
            a.Execute();
            return true;
        }

        static void TfaMarry(SimDescription a, SimDescription b)
        {
            a.SetPartner(b);
            Relationship.Get(a, b, true).LTR.ForceChangeState(LongTermRelationshipTypes.Spouse);
        }

        static bool TfaMarried(SimDescription a, SimDescription b)
        {
            Relationship r = Relationship.Get(a, b, false);
            return a.Partner == b && b.Partner == a && r != null && r.CurrentLTR == LongTermRelationshipTypes.Spouse;
        }

        // Setup of a real move: story progression runs here and the town has houses to spare.
        static void TfaTown()
        {
            // the numbers of free houses are those of the service's last count
            object service = typeof(StoryProgressionService).GetField("sService", kTfaAll).GetValue(null);
            Demographics demographics = service == null ? null : service.GetType().GetField("mDemographics", kTfaAll).GetValue(service) as Demographics;
            if (demographics == null) throw new McpException("setup: story progression does not run in this world");
            demographics.Collect();  // called directly: MethodInfo.Invoke on a method ts3fixes swapped throws TargetException
            if (!StoryProgressionService.AllowMoreStoryProgressionMoveIns()) throw new McpException("setup: the town has too few free houses for a story move");
        }

        // Parents, their teen, their grown-up child with a spouse and a child: {son, wife, kid, mom, dad, teen}.
        static SimDescription[] TfaBigHouse(Household h)
        {
            SimDescription mom = TfaMake(h, CASAgeGenderFlags.Adult, false, null, null), dad = TfaMake(h, CASAgeGenderFlags.Adult, true, null, null);
            TfaMarry(mom, dad);
            SimDescription son = TfaMake(h, CASAgeGenderFlags.YoungAdult, true, dad, mom), teen = TfaMake(h, CASAgeGenderFlags.Teen, false, dad, mom);
            SimDescription wife = TfaMake(h, CASAgeGenderFlags.YoungAdult, false, null, null);
            TfaMarry(son, wife);
            SimDescription kid = TfaMake(h, CASAgeGenderFlags.Child, false, son, wife);
            return new SimDescription[] { son, wife, kid, mom, dad, teen };
        }

        static string TfaFamily(out bool control, out bool good, out bool bad)
        {
            TfaTown();
            Household h = TfaHouse();
            SimDescription[] f = TfaBigHouse(h);
            SimDescription son = f[0], wife = f[1], kid = f[2], mom = f[3], dad = f[4], teen = f[5];
            // control: a single grown-up leaves alone, as in EA, in both arms
            Household h2 = TfaHouse();
            SimDescription owner = TfaMake(h2, CASAgeGenderFlags.Adult, false, null, null), single = TfaMake(h2, CASAgeGenderFlags.YoungAdult, true, null, null);
            bool ran2 = TfaSplit(h2, single);
            control = ran2 && owner.Household == h2 && single.Household != null && single.Household != h2;
            // a house that is only the couple: nobody may be left behind alone
            Household h3 = TfaHouse();
            SimDescription he = TfaMake(h3, CASAgeGenderFlags.YoungAdult, true, null, null), she = TfaMake(h3, CASAgeGenderFlags.YoungAdult, false, null, null);
            TfaMarry(he, she);
            bool ran3 = TfaSplit(h3, he), couple = he.Household == h3 && she.Household == h3 && TfaMarried(he, she);

            bool ran = TfaSplit(h, son);
            control &= mom.Household == h && dad.Household == h && teen.Household == h && TfaMarried(mom, dad) && wife.Household != null && kid.Household != null;
            bool together = son.Household != h && wife.Household == son.Household && kid.Household == son.Household, housed = son.LotHome != null;
            good = ran && together && housed && TfaMarried(son, wife) && !ran3 && couple;
            bad = ran && !together && son.Partner != wife && ran3 && !couple;
            return "split ran " + ran + ", family together " + together + ", still married " + TfaMarried(son, wife) + ", has a house " + housed + "; couple alone: split ran " + ran3 + ", still married at home " + couple
                + "; single moved out alone " + (ran2 && single.Household != h2);
        }

        // ---- youngfamily_save: {op: "plant"} moves a family, {op: "check"} after the load, {op: "undo"} the family is gone ----

        const string kTfaMark = "YoungFamily";
        static SimDescription sTfaPlanted;  // the son as he was before the load: only compared, never used
        static string sTfaBio;

        // The note in the played household's bio (the save is only for this test): mark, new house, its lot, old house, Sims
        // that were in two households before, then the six test Sims. Null = no family planted in this world.
        static ulong[] TfaNote(Household home)
        {
            string[] p = (home == null ? "" : home.BioTextUnlocalized ?? "").Split(';');
            if (p.Length != 11 || p[0] != kTfaMark) return null;
            ulong[] n = new ulong[10];
            for (int i = 0; i < 10; i++) n[i] = ulong.Parse(p[i + 1]);
            return n;
        }

        // The Sims that are listed in more than one household, or twice in one.
        static List<ulong> TfaDoubles()
        {
            Dictionary<ulong, int> seen = new Dictionary<ulong, int>();
            List<ulong> twice = new List<ulong>();
            foreach (Household h in Household.sHouseholdList)
                foreach (SimDescription d in h.AllSimDescriptions)
                {
                    int k;
                    seen.TryGetValue(d.SimDescriptionId, out k);
                    seen[d.SimDescriptionId] = k + 1;
                    if (k == 1) twice.Add(d.SimDescriptionId);
                }
            return twice;
        }

        static SimDescription TfaFind(ulong id)
        {
            foreach (Household h in Household.sHouseholdList)
                foreach (SimDescription d in h.AllSimDescriptions) if (d.SimDescriptionId == id) return d;
            return null;
        }

        static bool TfaChildOf(SimDescription kid, SimDescription parent)
        {
            if (kid.Genealogy != null) foreach (Genealogy g in kid.Genealogy.Parents) if (g.SimDescription == parent) return true;
            return false;
        }

        // The family against the note: the same households, home, marriages and child, and nobody in two households.
        static string TfaState(ulong[] n, out bool ok)
        {
            SimDescription[] f = new SimDescription[6];
            int found = 0, twice = 0;
            for (int i = 0; i < 6; i++) if ((f[i] = TfaFind(n[4 + i])) != null) found++;
            ok = false;
            if (found < 6) return "test Sims found " + found + " of 6";
            Household to = Household.Find(n[0]), old = Household.Find(n[2]);
            bool together = to != null && to != old, stayed = old != null;
            for (int i = 0; i < 3; i++) together &= f[i].Household == to && to.Contains(f[i]);
            for (int i = 3; i < 6; i++) stayed &= f[i].Household == old && old.Contains(f[i]);
            bool sizes = to != null && old != null && to.AllSimDescriptions.Count == 3 && old.AllSimDescriptions.Count == 3;
            Lot lot = to == null ? null : to.LotHome;
            bool home = lot != null && lot.LotId == n[1] && lot.Household == to && f[0].LotHome == lot && f[1].LotHome == lot && f[2].LotHome == lot;
            bool married = TfaMarried(f[0], f[1]), parents = TfaMarried(f[3], f[4]), child = TfaChildOf(f[2], f[0]) && TfaChildOf(f[2], f[1]);
            List<ulong> doubles = TfaDoubles();
            for (int i = 0; i < 6; i++) if (doubles.Contains(n[4 + i])) twice++;
            ok = together && stayed && sizes && home && married && parents && child && twice == 0 && (ulong)doubles.Count <= n[3];
            return "family together " + together + ", others in the old house " + stayed + ", three each " + sizes + ", same home " + home + ", still married " + married + ", parents married " + parents
                + ", child of both " + child + ", test Sims in two households " + twice + ", in town " + doubles.Count + " (before " + n[3] + ")";
        }

        static object TfaSave(Args a)
        {
            RequireLive();
            string op = a.Str("op", "check"), text;
            Household home = Household.ActiveHousehold;
            Dictionary<string, object> res = Util.Obj();
            if (op == "undo")
            {
                ulong[] u = TfaNote(home);
                if (u != null)
                {
                    for (int i = 4; i < 10; i++) { SimDescription d = TfaFind(u[i]); if (d != null && !sTfaSims.Contains(d)) sTfaSims.Add(d); }
                    home.BioText = sTfaBio ?? "";
                }
                TfaUndo();
                sTfaPlanted = null; sTfaBio = null;
                res["undone"] = true;
                return res;
            }
            if (home == null) throw new McpException("setup: no family is played");
            bool ok;
            if (op == "plant")
            {
                if (TfaNote(home) != null) throw new McpException("setup: a family is already planted, op undo first");
                if (!(bool)TfaFix("ShortcutOn").Invoke(null, new object[] { "youngfamily" })) throw new McpException("setup: youngfamily is off");
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 119210) throw new McpException("setup: ts3fixes counters missing or too short");
                bool planted = false;
                try
                {
                    TfaTown();
                    int before = TfaDoubles().Count, moved = c[119172], errors = c[119174];
                    Household old = TfaHouse();
                    SimDescription[] f = TfaBigHouse(old);
                    bool ran = TfaSplit(old, f[0]);
                    Household to = f[0].Household;
                    string note = kTfaMark + ";" + (to == null ? 0UL : to.HouseholdId) + ";" + (to == null || to.LotHome == null ? 0UL : to.LotHome.LotId) + ";" + old.HouseholdId + ";" + before;
                    foreach (SimDescription d in f) note += ";" + d.SimDescriptionId;
                    string bio = home.BioTextUnlocalized;
                    home.BioText = note;
                    sTfaBio = bio; sTfaPlanted = f[0];
                    text = TfaState(TfaNote(home), out ok);
                    moved = c[119172] - moved; errors = c[119174] - errors;
                    ok &= ran && moved == 1 && errors == 0;
                    text = "split ran " + ran + ", moved " + moved + ", errors " + errors + "; " + text;
                    sTfaSims.Clear();  // they stay for the save; undo finds them by the note
                    planted = true;
                }
                finally { if (!planted) TfaUndo(); }
            }
            else
            {
                ulong[] n = TfaNote(home);
                if (n == null) throw new McpException("setup: no planted family in this save");
                bool loaded = sTfaPlanted == null || TfaFind(n[4]) != sTfaPlanted;  // a load makes new objects
                if (!loaded) throw new McpException("setup: the save was not loaded");
                text = TfaState(n, out ok);
            }
            res["line"] = "youngfamily save (" + op + "): " + text + "; verdict: " + (ok ? "OK" : "WRONG");
            return res;
        }

        static uint TfaCalls() { return (uint)typeof(PhoneCall).GetField("sNextCallId", kTfaAll).GetValue(null); }

        static string TfaFarewell(out bool control, out bool good, out bool bad)
        {
            Sim player = Sim.ActiveActor;
            if (player == null) throw new McpException("setup: no active Sim");
            Household h = TfaHouse();
            SimDescription friend = TfaMake(h, CASAgeGenderFlags.Adult, false, null, null);
            Relationship.Get(player.SimDescription, friend, true).LTR.ForceChangeState(LongTermRelationshipTypes.Friend);
            Type notes = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.Notifications");
            if (!(bool)notes.GetMethod("HasSignificantRelationship", kTfaAll, null, new Type[] { typeof(Household), typeof(Household) }, null).Invoke(null, new object[] { Household.ActiveHousehold, h }))
                throw new McpException("setup: the test family does not count as friends");
            uint n0 = TfaCalls();
            EventTracker.SendEvent(new HouseholdUpdateEvent(EventTypeId.kFamilyMovedOutOfHouse, h));
            uint n1 = TfaCalls();
            EventTracker.SendEvent(new HouseholdUpdateEvent(EventTypeId.kFamilyMovedAwayFromTown, h));
            uint n2 = TfaCalls();
            control = n2 == n1 + 1;
            good = n1 == n0; bad = n1 == n0 + 1;
            return "calls after losing the house " + (n1 - n0) + ", after really leaving town " + (n2 - n1);
        }

        static string TfaHomeless(out bool control, out bool good, out bool bad)
        {
            MethodInfo ties = TfaFix("HmkTies");
            Dictionary<ulong, bool> homeless = new Dictionary<ulong, bool>();
            int with = 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsSpecialHousehold || h.IsActive || h == GameStates.TravelHousehold || h.LotHome != null) continue;
                bool t = (bool)ties.Invoke(null, new object[] { h });
                homeless[h.HouseholdId] = t;
                if (t) with++;
            }
            if (with == 0 || with == homeless.Count) throw new McpException("setup: homeless families " + homeless.Count + ", with ties " + with + "; both kinds are needed");
            int picks = 0, tied = 0, wrong = 0;
            for (int i = 0; i < kTfaDraws; i++)
            {
                ulong id = ((MoveInHousehold)TfaAction("Move In Household")).HouseholdId;
                if (id == 0) continue;  // no free house for a family of this size
                picks++;
                bool t;
                if (!homeless.TryGetValue(id, out t)) wrong++;
                else if (t) tied++;
            }
            if (picks == 0) throw new McpException("setup: no free house for any homeless family");
            control = wrong == 0;
            good = tied == picks; bad = tied < picks;
            return "homeless families " + homeless.Count + ", with ties " + with + "; houses offered " + picks + ", to families with ties " + tied + ", to others not homeless " + wrong;
        }

        static string TfaBaby(out bool control, out bool good, out bool bad)
        {
            MethodInfo score = TfaFix("BftScore");
            bool on = (bool)TfaFix("ShortcutOn").Invoke(null, new object[] { "babyfit" });
            int n = 0, wrong = 0; double sum = 0, sq = 0;
            for (int i = 0; i < kTfaBabies; i++)
            {
                StoryAction a = TfaAction("Have Baby");
                if (!a.IsValid()) continue;
                Household h = Household.Find((ulong)a.GetType().GetField("mHouseholdId", kTfaAll).GetValue(a));
                if (h == null || h.IsActive || h.IsSpecialHousehold) wrong++;
                double s = (int)score.Invoke(null, new object[] { a });
                n++; sum += s; sq += s * s;
            }
            if (n < 20) throw new McpException("setup: only " + n + " of " + kTfaBabies + " baby actions valid (EA's body needs PR #1597)");
            double mean = sum / n, err = Math.Max(0, sq / n - mean * mean) / n, z = 0;
            if (!on) { sTfaMean = mean; sTfaSpread = err; }
            else if (!double.IsNaN(sTfaMean) && err + sTfaSpread > 0) z = (mean - sTfaMean) / Math.Sqrt(err + sTfaSpread);
            control = wrong == 0;
            good = z > 4; bad = !on;
            return "valid baby actions " + n + " of " + kTfaBabies + ", mean score " + mean.ToString("0.00") + ", off arm " + sTfaMean.ToString("0.00") + ", z " + z.ToString("0.0") + ", played or special houses " + wrong;
        }
    }
}
